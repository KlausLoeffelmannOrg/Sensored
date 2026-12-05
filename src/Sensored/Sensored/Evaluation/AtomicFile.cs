using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sensored;

/// <summary>
///  Persists evaluation snapshots without exposing partially written files.
/// </summary>
internal static class AtomicFile
{
    internal static JsonSerializerOptions JsonOptions { get; } = new()
    {
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    internal static void WriteAllBytes(string path, ReadOnlySpan<byte> bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temporary = path + ".writing";
        using (FileStream stream = new(
            temporary,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 4096,
            FileOptions.WriteThrough))
        {
            stream.Write(bytes);
            stream.Flush(flushToDisk: true);
        }

        if (File.Exists(path))
        {
            File.Replace(temporary, path, path + ".bak");
        }
        else
        {
            File.Move(temporary, path);
        }
    }

    internal static void Write<T>(string path, T value)
        => WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(value, JsonOptions));

    /// <summary>
    ///  Reads the primary snapshot, falling back to the last valid backup.
    /// </summary>
    internal static JsonElement? TryRead(string path)
        => TryRead<JsonElement?>(path, static value => value is { ValueKind: not JsonValueKind.Null });

    internal static T? TryRead<T>(string path, Func<T, bool>? validate = null)
    {
        foreach (string candidate in new[] { path, path + ".bak" })
        {
            try
            {
                using FileStream stream = new(candidate, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                T? value = JsonSerializer.Deserialize<T>(stream, JsonOptions);
                if (value is not null && (validate is null || validate(value)))
                {
                    return value;
                }
            }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException or JsonException)
            {
                // A missing or torn snapshot does not invalidate its predecessor.
            }
        }

        return default;
    }
}
