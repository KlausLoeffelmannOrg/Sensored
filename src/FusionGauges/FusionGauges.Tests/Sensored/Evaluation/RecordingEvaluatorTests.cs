using System.Text.Json.Nodes;
using WarpToolkit.Sensors;

namespace Sensored.Tests;

/// <summary>
///  Exercises real recording bytes, chunk restoration and model validation.
/// </summary>
public sealed class RecordingEvaluatorTests : IDisposable
{
    private readonly string _root = Path.Combine(AppContext.BaseDirectory, "EvaluationTests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task ResumingAfterEveryPossibleCheckpointProducesIdenticalBytes()
    {
        EvaluationLedgerEntry entry = await WriteSplitDriveAsync();
        EvaluationPaths continuous = Paths("continuous");
        Assert.NotNull((await RunAsync(entry, continuous)).Result);
        byte[] expected = await File.ReadAllBytesAsync(continuous.Result(entry.Name), TestContext.Current.CancellationToken);

        for (int stop = 1; stop <= entry.ChunkCount; stop++)
        {
            EvaluationPaths resumed = Paths($"resume-{stop}");
            using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(
                TestContext.Current.CancellationToken);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RecordingEvaluator.RunAsync(
                entry, new(resumed), new(100), progress =>
                {
                    if (progress.CheckpointAt is not null && progress.ChunksDone == stop)
                    {
                        cancellation.Cancel();
                    }

                    return Task.CompletedTask;
                }, cancellation.Token));
            Assert.False(File.Exists(resumed.Result(entry.Name)));
            Assert.Equal(stop, AtomicFile.TryRead<EvaluationCheckpoint>(resumed.Checkpoint(entry.Name))!.NextChunk);

            RecordingEvaluationOutcome restored = await RunAsync(entry, resumed);
            Assert.NotNull(restored.Result);
            Assert.Single(restored.Result.Closures);
            Assert.Equal(expected, await File.ReadAllBytesAsync(
                resumed.Result(entry.Name), TestContext.Current.CancellationToken));
        }
    }

    [Theory]
    [InlineData("fingerprint")]
    [InlineData("chunk")]
    [InlineData("evaluator")]
    public async Task IncompatibleCheckpointIsNotUsed(string setting)
    {
        EvaluationLedgerEntry entry = await WriteSplitDriveAsync();
        EvaluationPaths paths = Paths("learning");
        RecordingEvaluationResult original = (await RunAsync(entry, paths)).Result!;
        EvaluationCheckpoint checkpoint = AtomicFile.TryRead<EvaluationCheckpoint>(paths.Checkpoint(entry.Name))!;
        checkpoint = setting switch
        {
            "fingerprint" => checkpoint with { Fingerprint = new('0', 64) },
            "chunk" => checkpoint with { ChunkParts = 2 },
            _ => checkpoint with { EvaluatorVersion = "another-version" }
        };
        File.Delete(paths.Checkpoint(entry.Name) + ".bak");
        AtomicFile.Write(paths.Checkpoint(entry.Name), checkpoint with
        {
            Partial = checkpoint.Partial with { DataSeconds = 456_789 }
        });
        File.Delete(paths.Checkpoint(entry.Name) + ".bak");
        int firstProgress = -1;
        RecordingEvaluationOutcome rerun = await RecordingEvaluator.RunAsync(
            entry, new(paths), new(100), progress =>
            {
                if (firstProgress < 0)
                {
                    firstProgress = progress.ChunksDone;
                }

                return Task.CompletedTask;
            }, TestContext.Current.CancellationToken);

        Assert.Equal(0, firstProgress);
        Assert.Equal(original.DataSeconds, rerun.Result!.DataSeconds);
        Assert.Equal(original.Closures, rerun.Result.Closures);
    }

    [Fact]
    public async Task CorruptPartFailsThatRecordingButDoesNotPreventTheNextEvaluation()
    {
        string sources = Path.Combine(_root, "recordings");
        string broken = Path.Combine(sources, "broken");
        await SyntheticRecording.WriteAsync(broken, SyntheticRecording.Drive(1));
        await File.WriteAllTextAsync(Path.Combine(broken, "part-0001.csv"), "broken\nno timestamp",
            TestContext.Current.CancellationToken);
        await SyntheticRecording.WriteAsync(Path.Combine(sources, "valid"), SyntheticRecording.Drive(1));
        EvaluationPaths paths = Paths("learning");
        EvaluationLedger ledger = EvaluationLedger.Load(paths);
        ledger.Reconcile(EvaluationRecordingCatalog.Scan(sources), chunkParts: 1);
        foreach (EvaluationLedgerEntry entry in ledger.Entries.ToArray())
        {
            RecordingEvaluationOutcome outcome = await RunAsync(entry, paths);
            ledger.Update(entry with
            {
                State = outcome.Result is null ? EvaluationRecordingState.Failed : EvaluationRecordingState.Completed,
                LastError = outcome.Error
            });
        }

        Assert.Contains("part-0001.csv", Assert.Single(ledger.ToInfos(),
            static item => item.State == EvaluationRecordingState.Failed).Error);
        Assert.Equal("valid", Assert.Single(ledger.ToInfos(),
            static item => item.State == EvaluationRecordingState.Completed).Name);
        Assert.False(File.Exists(paths.Result("broken")));
        Assert.NotNull(RecordingEvaluationResult.TryLoad(paths.Result("valid")));
    }

    [Fact]
    public async Task ThrottleAtTwentyFivePercentSleepsThreeTimesTheWorkSlice()
    {
        ManualClock clock = new();
        List<TimeSpan> sleeps = [];
        EvaluationThrottle throttle = new(
            dutyCyclePercent: 25,
            clock: clock,
            delay: (sleep, _) =>
            {
                sleeps.Add(sleep);
                clock.Advance(sleep);
                return Task.CompletedTask;
            });
        clock.Advance(TimeSpan.FromMilliseconds(20));
        await throttle.YieldAsync(TestContext.Current.CancellationToken);
        throttle.DutyCyclePercent = 100;
        clock.Advance(TimeSpan.FromMilliseconds(20));
        await throttle.YieldAsync(TestContext.Current.CancellationToken);

        Assert.Equal(TimeSpan.FromMilliseconds(60), Assert.Single(sleeps));
    }

    [Theory]
    [InlineData("hash")]
    [InlineData("version")]
    [InlineData("nonfinite")]
    public void ModelLoaderRejectsTamperedOrIncompatibleModels(string change)
    {
        EvaluationPaths paths = Paths("learning");
        LearnedGravityModel gravity = EvaluationGravityHoldTests.Model();
        RoadLearnedModel road = new(RoadLearningSession.ModelVersion, 0, []);
        LearnedModelEvidence evidence = new(2, 100);
        LearnedModel model = new(
            LearnedModel.SchemaName, LearnedModel.CurrentVersion, 1, SyntheticRecording.Origin,
            EvaluationLedger.EvaluatorVersion, LearnedModelStore.ComputeHash(gravity, road, evidence), evidence, gravity, road);
        AtomicFile.Write(paths.Model, model);
        Assert.Equal(1, LearnedModelStore.TryLoad(paths.Model)!.Road.Generation);
        JsonNode node = JsonNode.Parse(File.ReadAllText(paths.Model))!;
        switch (change)
        {
            case "hash":
                node["Evidence"]!["DataSeconds"] = 200;
                break;

            case "version":
                node["Version"] = 2;
                break;

            default:
                node["Gravity"]!["RateErrorRadiansPerSecond"] = "NaN";
                break;
        }

        File.WriteAllText(paths.Model, node.ToJsonString());
        Assert.Null(LearnedModelStore.TryLoad(paths.Model));
    }

    [Fact]
    public async Task TwoRealSyntheticRecordingsPublishAnApplicableStableGeneration()
    {
        string sources = Path.Combine(_root, "recordings");
        await WriteEvidenceDriveAsync(Path.Combine(sources, "first"));
        await WriteEvidenceDriveAsync(Path.Combine(sources, "second"));
        EvaluationPaths paths = Paths("learning");
        EvaluationLedger ledger = EvaluationLedger.Load(paths);
        ledger.Reconcile(EvaluationRecordingCatalog.Scan(sources), chunkParts: 2);
        foreach (EvaluationLedgerEntry entry in ledger.Entries)
        {
            RecordingEvaluationOutcome outcome = await RunAsync(entry, paths);
            Assert.Null(outcome.Error);
            Assert.True(outcome.Result?.Closures.Length >= 10);
        }

        string labels = Path.Combine(_root, "labels");
        LearnedModel? published = LearnedModelPublisher.PublishIfChanged(paths, labels);
        Assert.NotNull(published);
        Assert.True(published.Gravity.Applicable);
        Assert.True(published.Gravity.LearnedHoldSeconds > published.Gravity.BaselineHoldSeconds);
        Assert.Equal(2, published.Gravity.Recordings);
        Assert.NotNull((await RunAsync(ledger.Entries.First(), paths)).Result);
        Assert.Null(LearnedModelPublisher.PublishIfChanged(paths, labels));
        LearnedModel loaded = LearnedModelStore.TryLoad(paths.Model)!;
        Assert.Equal(published.Generation, loaded.Generation);
        Assert.Equal(published.ContentHash, loaded.ContentHash);
    }

    internal static Task WriteEvidenceDriveAsync(string folder)
    {
        IEnumerable<SensorEnvelope>[] parts =
        [
            .. Enumerable.Range(0, 10).Select(static index => SyntheticRecording.Drive(
                movingSeconds: 14, stoppedSeconds: 5, firstSecond: index * 24)
                    .Select(static input => input with { SourceId = null }))
        ];

        return SyntheticRecording.WriteAsync(folder, parts);
    }

    private async Task<EvaluationLedgerEntry> WriteSplitDriveAsync()
    {
        string sources = Path.Combine(_root, "recordings");
        IEnumerable<SensorEnvelope>[] parts =
        [
            .. SyntheticRecording.Drive(movingSeconds: 25)
                .GroupBy(static input => (int)(input.SourceTimestamp - SyntheticRecording.Origin).TotalSeconds / 10)
        ];
        await SyntheticRecording.WriteAsync(Path.Combine(sources, "drive"), parts);
        EvaluationLedger ledger = EvaluationLedger.Load(Paths("learning"));
        ledger.Reconcile(EvaluationRecordingCatalog.Scan(sources), chunkParts: 1);

        return Assert.Single(ledger.Entries);
    }

    private EvaluationPaths Paths(string name)
        => new(Path.Combine(_root, name));

    private static Task<RecordingEvaluationOutcome> RunAsync(EvaluationLedgerEntry entry, EvaluationPaths paths)
        => RecordingEvaluator.RunAsync(
            entry, new(paths), new(100), static _ => Task.CompletedTask, TestContext.Current.CancellationToken);

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private sealed class ManualClock : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _ticks;

        internal void Advance(TimeSpan duration)
            => _ticks += duration.Ticks;
    }
}
