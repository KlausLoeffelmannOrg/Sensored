using System.Text.Json;

namespace Sensored;

internal sealed record EvaluationJournalEvent(
    DateTimeOffset Time, string Event, string? Recording = null, int? Chunk = null, string? Detail = null);

/// <summary>
///  Appends durable lifecycle events and repairs an unterminated tail on restart.
/// </summary>
internal sealed class EvaluationJournal : IDisposable
{
    private readonly FileStream _stream;

    internal EvaluationJournal(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        _stream = new(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read, 4096, FileOptions.WriteThrough);
        try
        {
            long end = _stream.Length;
            while (end > 0)
            {
                _stream.Position = end - 1;
                if (_stream.ReadByte() == '\n')
                {
                    break;
                }

                end--;
            }

            _stream.SetLength(end);
            _stream.Position = end;
        }
        catch
        {
            _stream.Dispose();
            throw;
        }
    }

    internal void Append(string name, string? recording = null, int? chunk = null, string? detail = null)
    {
        EvaluationJournalEvent entry = new(DateTimeOffset.UtcNow, name, recording, chunk, detail);
        _stream.Write(JsonSerializer.SerializeToUtf8Bytes(entry, AtomicFile.JsonOptions));
        _stream.WriteByte((byte)'\n');
        _stream.Flush(flushToDisk: true);
    }

    internal static IReadOnlyList<EvaluationJournalEvent> Read(string path)
    {
        if (!File.Exists(path))
        {
            return [];
        }

        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using StreamReader reader = new(stream);
        List<EvaluationJournalEvent> events = [];
        while (reader.ReadLine() is { } line)
        {
            try
            {
                EvaluationJournalEvent? entry = JsonSerializer.Deserialize<EvaluationJournalEvent>(
                    line, AtomicFile.JsonOptions);
                if (entry is not null)
                {
                    events.Add(entry);
                }
            }
            catch (JsonException) when (reader.EndOfStream)
            {
                // A worker killed during append may leave a torn final line.
            }
        }

        return events;
    }

    /// <inheritdoc/>
    public void Dispose()
        => _stream.Dispose();
}
