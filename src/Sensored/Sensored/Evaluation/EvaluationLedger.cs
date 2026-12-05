namespace Sensored;

internal sealed record EvaluationLedgerEntry(
    string Name, string FolderPath, string? Fingerprint, string EvaluatorVersion, int ChunkParts,
    EvaluationRecordingState State, int PartCount, long Bytes, int ChunksDone, int ChunkCount,
    int Attempts, string? LastError, DateTimeOffset? CompletedAt, bool SourceMissing);

/// <summary>
///  The source identity recorded in a result, allowing recovery without its ledger.
/// </summary>
internal sealed record EvaluationResultIdentity(
    string Name, string FolderPath, string Fingerprint, string EvaluatorVersion,
    int ChunkParts, int PartCount, long Bytes)
{
    internal bool IsValid()
        => !string.IsNullOrWhiteSpace(Name)
            && !string.IsNullOrWhiteSpace(FolderPath)
            && Fingerprint is { Length: 64 }
            && !string.IsNullOrWhiteSpace(EvaluatorVersion)
            && ChunkParts > 0
            && PartCount >= 0
            && Bytes >= 0;
}

/// <summary>
///  Reconciles durable work with finalized recordings without discarding completed results.
/// </summary>
internal sealed class EvaluationLedger
{
    private const int Version = 1;
    internal const string EvaluatorVersion = "bg-eval-1";
    private readonly EvaluationPaths _paths;
    private readonly Dictionary<string, EvaluationLedgerEntry> _entries;

    private EvaluationLedger(EvaluationPaths paths, IEnumerable<EvaluationLedgerEntry> entries)
    {
        _paths = paths;
        _entries = entries.ToDictionary(static entry => entry.Name, StringComparer.OrdinalIgnoreCase);
    }

    internal IReadOnlyCollection<EvaluationLedgerEntry> Entries
        => _entries.Values;

    internal static EvaluationLedger Load(EvaluationPaths paths)
    {
        Snapshot? snapshot = AtomicFile.TryRead<Snapshot>(paths.Ledger, IsValid);
        EvaluationLedger ledger = new(paths, snapshot?.Entries ?? []);
        ledger.RecoverCompletedResults();

        return ledger;
    }

    internal void Reconcile(
        IEnumerable<EvaluationRecording> recordings,
        int chunkParts,
        string evaluatorVersion = EvaluatorVersion)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(chunkParts);
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        foreach (EvaluationRecording recording in recordings)
        {
            seen.Add(recording.Name);
            if (_entries.TryGetValue(recording.Name, out EvaluationLedgerEntry? entry)
                && recording.Finalized
                && entry.State != EvaluationRecordingState.Incomplete
                && entry.Fingerprint == recording.Fingerprint
                && entry.EvaluatorVersion == evaluatorVersion
                && entry.ChunkParts == chunkParts)
            {
                EvaluationRecordingState state = entry.State == EvaluationRecordingState.Failed && entry.Attempts < 3
                    ? EvaluationRecordingState.Pending
                    : entry.State;
                Update(entry with { FolderPath = recording.FolderPath, State = state, SourceMissing = false });
                continue;
            }

            if (entry is not null)
            {
                _paths.DeleteCheckpoint(recording.Name);
            }

            Update(new(
                recording.Name, recording.FolderPath, recording.Fingerprint, evaluatorVersion, chunkParts,
                recording.Finalized ? EvaluationRecordingState.Pending : EvaluationRecordingState.Incomplete,
                recording.Parts.Length, recording.Bytes, 0, GetChunkCount(recording.Parts.Length, chunkParts),
                0, null, null, false));
        }

        foreach (EvaluationLedgerEntry entry in _entries.Values.Where(entry => !seen.Contains(entry.Name)).ToArray())
        {
            if (entry.State == EvaluationRecordingState.Completed)
            {
                Update(entry with { SourceMissing = true });
                continue;
            }

            _paths.DeleteCheckpoint(entry.Name);
            _entries.Remove(entry.Name);
        }
    }

    internal void Update(EvaluationLedgerEntry entry)
        => _entries[entry.Name] = entry;

    internal void Save()
        => AtomicFile.Write(_paths.Ledger, new Snapshot(Version, OrderedEntries()));

    internal IReadOnlyList<EvaluationRecordingInfo> ToInfos()
        =>
        [
            .. OrderedEntries().Select(static entry => new EvaluationRecordingInfo(
                entry.Name, entry.State, entry.Bytes, entry.ChunksDone, entry.ChunkCount,
                entry.CompletedAt, entry.LastError, entry.SourceMissing))
        ];

    private void RecoverCompletedResults()
    {
        if (!Directory.Exists(_paths.Results))
        {
            return;
        }

        foreach (string path in Directory.EnumerateFiles(_paths.Results, "*.json"))
        {
            ResultHeader? header = AtomicFile.TryRead<ResultHeader>(
                path, static result => result.Identity?.IsValid() == true);
            if (header?.Identity is not { } identity)
            {
                continue;
            }

            if (_entries.TryGetValue(identity.Name, out EvaluationLedgerEntry? entry)
                && (entry.State == EvaluationRecordingState.Completed
                    || entry.Fingerprint != identity.Fingerprint
                    || entry.EvaluatorVersion != identity.EvaluatorVersion
                    || entry.ChunkParts != identity.ChunkParts))
            {
                continue;
            }

            int chunks = GetChunkCount(identity.PartCount, identity.ChunkParts);
            Update(new(
                identity.Name, identity.FolderPath, identity.Fingerprint, identity.EvaluatorVersion, identity.ChunkParts,
                EvaluationRecordingState.Completed, identity.PartCount, identity.Bytes, chunks, chunks,
                entry?.Attempts ?? 0, null, File.GetLastWriteTimeUtc(path), !Directory.Exists(identity.FolderPath)));
        }
    }

    private EvaluationLedgerEntry[] OrderedEntries()
        => [.. _entries.Values.OrderBy(static entry => entry.Name, StringComparer.OrdinalIgnoreCase)];

    private static int GetChunkCount(int parts, int chunkParts)
        => parts == 0 ? 0 : (parts - 1) / chunkParts + 1;

    private static bool IsValid(Snapshot snapshot)
        => snapshot.Version == Version
            && snapshot.Entries is not null
            && snapshot.Entries.All(static entry => entry is not null
                && !string.IsNullOrWhiteSpace(entry.Name)
                && !string.IsNullOrWhiteSpace(entry.FolderPath)
                && !string.IsNullOrWhiteSpace(entry.EvaluatorVersion)
                && entry.ChunkParts > 0
                && entry.Bytes >= 0
                && entry.PartCount >= 0
                && entry.Attempts >= 0
                && entry.ChunksDone >= 0
                && entry.ChunksDone <= entry.ChunkCount)
            && snapshot.Entries.Select(static entry => entry.Name)
                .Distinct(StringComparer.OrdinalIgnoreCase).Count() == snapshot.Entries.Length;

    private sealed record Snapshot(int Version, EvaluationLedgerEntry[] Entries);
    private sealed record ResultHeader(EvaluationResultIdentity Identity);
}
