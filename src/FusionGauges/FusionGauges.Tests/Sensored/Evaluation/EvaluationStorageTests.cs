using System.Text;
using WarpToolkit.Sensors;

namespace Sensored.Tests;

/// <summary>
///  Verifies that evaluation can recover from incomplete writes and removed recordings.
/// </summary>
public sealed class EvaluationStorageTests : IDisposable
{
    private readonly string _root = Path.Combine(AppContext.BaseDirectory, "EvaluationTests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void AtomicReplaceIgnoresUnpublishedStagingFile()
    {
        string path = Path.Combine(_root, "snapshot.json");
        AtomicFile.WriteAllBytes(path, """{"Count":1}"""u8);
        AtomicFile.WriteAllBytes(path, """{"Count":2}"""u8);
        File.WriteAllText(path + ".writing", "{\"Count\":");

        Assert.Equal(2, AtomicFile.TryRead(path)!.Value.GetProperty("Count").GetInt32());
        Assert.Equal("""{"Count":1}""", File.ReadAllText(path + ".bak"));
        new EvaluationPaths(_root).DeleteStagingFiles();
        Assert.False(File.Exists(path + ".writing"));
    }

    [Fact]
    public async Task LedgerFallsBackToBackupAndRebuildsFromResults()
    {
        EvaluationPaths paths = new(Path.Combine(_root, "learning"));
        string sources = Path.Combine(_root, "recordings");
        await SyntheticRecording.WriteAsync(Path.Combine(sources, "drive"), Array.Empty<SensorEnvelope>());
        IReadOnlyList<EvaluationRecording> catalog = EvaluationRecordingCatalog.Scan(sources);
        EvaluationLedger ledger = EvaluationLedger.Load(paths);
        ledger.Reconcile(catalog, chunkParts: 1);
        ledger.Save();
        EvaluationLedgerEntry entry = Assert.Single(ledger.Entries);
        ledger.Update(entry with { State = EvaluationRecordingState.InProgress });
        ledger.Save();
        File.WriteAllText(paths.Ledger, "{\"Version\":");
        Assert.Equal(EvaluationRecordingState.Pending, Assert.Single(EvaluationLedger.Load(paths).ToInfos()).State);

        EvaluationResultIdentity identity = new(
            entry.Name, entry.FolderPath, entry.Fingerprint!, entry.EvaluatorVersion, entry.ChunkParts,
            entry.PartCount, entry.Bytes);
        AtomicFile.Write(paths.Result(entry.Name), new RecordingEvaluationResult(identity, 0, [], 0, []));
        File.WriteAllText(paths.Ledger + ".bak", "{\"Version\":");
        ledger = EvaluationLedger.Load(paths);
        ledger.Reconcile(catalog, chunkParts: 1);
        Assert.Equal(EvaluationRecordingState.Completed, Assert.Single(ledger.ToInfos()).State);

        Directory.Delete(entry.FolderPath, recursive: true);
        ledger.Reconcile(EvaluationRecordingCatalog.Scan(sources), chunkParts: 1);
        EvaluationRecordingInfo missing = Assert.Single(ledger.ToInfos());
        Assert.Equal(EvaluationRecordingState.Completed, missing.State);
        Assert.True(missing.SourceMissing);
    }

    [Fact]
    public async Task ChangedFingerprintDiscardsCheckpointAndIncompleteFoldersAreNotQueued()
    {
        EvaluationPaths paths = new(Path.Combine(_root, "learning"));
        string sources = Path.Combine(_root, "recordings");
        string drive = Path.Combine(sources, "drive");
        await SyntheticRecording.WriteAsync(drive, Array.Empty<SensorEnvelope>());
        Directory.CreateDirectory(Path.Combine(sources, "unfinished"));
        Directory.CreateDirectory(Path.Combine(sources, "RawObd"));
        string stillWriting = Path.Combine(sources, "still-writing");
        await SyntheticRecording.WriteAsync(stillWriting, Array.Empty<SensorEnvelope>());
        File.WriteAllText(Path.Combine(stillWriting, "part-0002--writing.csv"), "");
        EvaluationLedger ledger = EvaluationLedger.Load(paths);
        ledger.Reconcile(EvaluationRecordingCatalog.Scan(sources), chunkParts: 1);
        Assert.Equal(2, ledger.Entries.Count(static entry => entry.State == EvaluationRecordingState.Incomplete));
        EvaluationLedgerEntry before = Assert.Single(ledger.Entries, static entry => entry.Name == "drive");
        ledger.Update(before with { State = EvaluationRecordingState.InProgress, ChunksDone = 1 });
        AtomicFile.Write(paths.Checkpoint(before.Name), new { NextChunk = 1 });

        File.AppendAllText(Path.Combine(drive, "part-0001.csv"), "\n");
        ledger.Reconcile(EvaluationRecordingCatalog.Scan(sources), chunkParts: 1);
        EvaluationLedgerEntry after = Assert.Single(ledger.Entries, static entry => entry.Name == "drive");
        Assert.Equal(EvaluationRecordingState.Pending, after.State);
        Assert.NotEqual(before.Fingerprint, after.Fingerprint);
        Assert.Equal(0, after.ChunksDone);
        Assert.False(File.Exists(paths.Checkpoint(before.Name)));
    }

    [Fact]
    public async Task CatalogPrefersCsvPerPartAndUsesNumericOrder()
    {
        string folder = Path.Combine(_root, "drive");
        await SyntheticRecording.WriteAsync(folder, SyntheticRecording.Drive(movingSeconds: 1));
        File.WriteAllText(Path.Combine(folder, "part-1.compact.json"), "");
        File.WriteAllText(Path.Combine(folder, "part-12.csv"), "");
        File.WriteAllText(Path.Combine(folder, "part-2.jsonl"), "");
        File.WriteAllText(Path.Combine(folder, "part-2.compact.json"), "");
        EvaluationRecording recording = Assert.Single(EvaluationRecordingCatalog.Scan(_root));
        Assert.Equal(new[] { "part-0001.csv", "part-2.compact.json", "part-12.csv" },
            recording.Parts.Select(Path.GetFileName));

        int imuCount = 0;
        await foreach (SensorEnvelopeRow row in SensorRecordingReader.ReadPartAsync(
            recording.Parts[0], TestContext.Current.CancellationToken))
        {
            imuCount += row.Envelope.Kind == SensorDataKind.Imu ? 1 : 0;
        }

        Assert.Equal(650, imuCount);
    }

    [Fact]
    public void JournalIgnoresAndRepairsATornLastLine()
    {
        string path = Path.Combine(_root, "journal.jsonl");
        using (EvaluationJournal journal = new(path))
        {
            journal.Append("worker-started");
        }

        File.AppendAllText(path, "{\"Event\":", Encoding.UTF8);
        Assert.Equal("worker-started", Assert.Single(EvaluationJournal.Read(path)).Event);
        using (EvaluationJournal journal = new(path))
        {
            journal.Append("recovered", recording: "drive", chunk: 2);
            Assert.Equal(2, EvaluationJournal.Read(path).Count);
        }

        Assert.Equal(2, EvaluationJournal.Read(path)[1].Chunk);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
