using System.Collections.Concurrent;
using System.Text.Json;
using WarpToolkit.Sensors;

namespace Sensored.Tests;

/// <summary>
///  Drives automatic policy with fixed condition times and observable worker requests.
/// </summary>
public sealed class BackgroundEvaluationControllerTests : IDisposable
{
    private readonly string _root = Path.Combine(AppContext.BaseDirectory, "EvaluationTests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task AutomaticRequiresIdleDelayAndAcThenPausesAndShutsDownAtIdle()
    {
        string sources = Path.Combine(_root, "recordings");
        await SyntheticRecording.WriteAsync(Path.Combine(sources, "drive"), Array.Empty<SensorEnvelope>());
        EvaluationPaths paths = new(Path.Combine(_root, "learning"));
        FakeWorker worker = new(paths);
        await using BackgroundEvaluationController controller = new(
            paths, sources, Path.Combine(_root, "labels"), connect: _ => Task.FromResult<IEvaluationWorkerConnection>(worker));
        DateTimeOffset idleSince = SyntheticRecording.Origin;
        EvaluationHostConditions conditions = new(
            Automatic: false, RequireAcPower: true, IdleMinutes: 5, DrivingOrReplay: false,
            OnAcPower: true, IdleSince: idleSince, Now: idleSince.AddMinutes(6));

        controller.UpdateConditions(conditions);
        await Task.Delay(TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken);
        controller.UpdateConditions(conditions with { Automatic = true, Now = idleSince.AddMinutes(4) });
        await Task.Delay(TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken);
        controller.UpdateConditions(conditions with { Automatic = true, OnAcPower = false });
        await Task.Delay(TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken);
        Assert.Empty(worker.Methods);

        conditions = conditions with { Automatic = true };
        controller.UpdateConditions(conditions);
        await WaitForAsync(() => controller.Status.State == EvaluationState.Evaluating);
        Assert.Equal(EvaluationRpc.Start, Assert.Single(worker.Methods));

        controller.UpdateConditions(conditions with { DrivingOrReplay = true });
        await WaitForAsync(() => controller.Status.PauseReason == EvaluationPauseReason.Driving);
        controller.UpdateConditions(conditions with { OnAcPower = false });
        await WaitForAsync(() => controller.Status.PauseReason == EvaluationPauseReason.OnBattery);
        controller.UpdateConditions(conditions);
        await WaitForAsync(() => controller.Status.State == EvaluationState.Evaluating);
        worker.ReportIdle();
        await WaitForAsync(() => controller.Status.State == EvaluationState.NotRunning);
        Assert.Equal(new[]
        {
            EvaluationRpc.Start, EvaluationRpc.Pause, EvaluationRpc.Pause, EvaluationRpc.Resume, EvaluationRpc.Shutdown
        }, worker.Methods);
    }

    [Fact]
    public async Task AutomaticRestartsToPublishAResultAlreadyCommittedBeforeInterruption()
    {
        EvaluationPaths paths = new(Path.Combine(_root, "learning"));
        string sources = Path.Combine(_root, "recordings");
        string drive = Path.Combine(sources, "drive");
        await SyntheticRecording.WriteAsync(drive, Array.Empty<SensorEnvelope>());
        EvaluationRecording recording = Assert.Single(EvaluationRecordingCatalog.Scan(sources));
        EvaluationResultIdentity identity = new(
            recording.Name, recording.FolderPath, recording.Fingerprint!, EvaluationLedger.EvaluatorVersion,
            ChunkParts: 5, PartCount: 1, Bytes: recording.Bytes);
        AtomicFile.Write(paths.Result(recording.Name), new RecordingEvaluationResult(identity, 0, [], 0, []));
        FakeWorker worker = new(paths);
        await using BackgroundEvaluationController controller = new(
            paths, sources, Path.Combine(_root, "labels"), connect: _ => Task.FromResult<IEvaluationWorkerConnection>(worker));
        Assert.Equal(0, controller.Status.RecordingsPending);
        Assert.Equal(1, controller.Status.RecordingsCompleted);
        DateTimeOffset now = SyntheticRecording.Origin;
        controller.UpdateConditions(new(
            Automatic: true, RequireAcPower: true, IdleMinutes: 5, DrivingOrReplay: false,
            OnAcPower: true, IdleSince: now.AddMinutes(-6), Now: now));
        await WaitForAsync(() => controller.Status.State == EvaluationState.Evaluating);
        Assert.Equal(EvaluationRpc.Start, Assert.Single(worker.Methods));
    }

    [Fact]
    public async Task ManualRunIgnoresBatteryButNeverStartsUnpausedDuringDriving()
    {
        EvaluationPaths paths = new(_root);
        FakeWorker worker = new(paths);
        await using BackgroundEvaluationController controller = new(
            paths, _root, _root, connect: _ => Task.FromResult<IEvaluationWorkerConnection>(worker));
        DateTimeOffset now = SyntheticRecording.Origin;
        EvaluationHostConditions conditions = new(false, true, 5, true, false, now, now);
        controller.UpdateConditions(conditions);
        await controller.StartAsync(manual: true);
        Assert.Equal(EvaluationPauseReason.Driving, controller.Status.PauseReason);
        Assert.Equal(new[] { EvaluationRpc.Pause, EvaluationRpc.Start }, worker.Methods);

        controller.UpdateConditions(conditions with { DrivingOrReplay = false });
        await WaitForAsync(() => controller.Status.State == EvaluationState.Evaluating);
        await controller.PauseAsync(EvaluationPauseReason.User);
        controller.UpdateConditions(conditions with { DrivingOrReplay = false });
        Assert.Equal(EvaluationPauseReason.User, controller.Status.PauseReason);
        await controller.CancelAsync();
        await WaitForAsync(() => controller.Status.State == EvaluationState.NotRunning);
    }

    [Fact]
    public void TextSummarizesPercentHoldAndFailureFromIndependentFields()
    {
        EvaluationStatus status = EvaluationSnapshots.ReadStopped(new(_root));
        Assert.Equal("Learning off", EvaluationStatusText.Short(status));
        EvaluationStatus evaluating = status with
        {
            State = EvaluationState.Evaluating,
            BytesTotal = 100,
            BytesProcessed = 42,
            RecordingsCompleted = 3,
            RecordingsTotal = 12,
            CurrentRecording = "Monday",
            CurrentChunk = 2,
            CurrentChunkCount = 4,
            LastCheckpointAt = SyntheticRecording.Origin,
            GravityHoldSecondsLearned = 134
        };
        Assert.Equal("Learning 42% · 3/12", EvaluationStatusText.Short(evaluating));
        Assert.Contains("Monday · chunk 2/4", EvaluationStatusText.Tooltip(evaluating));
        Assert.Contains("23 s → 134 s", EvaluationStatusText.Tooltip(evaluating));
        Assert.Contains("Last checkpoint:", EvaluationStatusText.Summary(evaluating));
        Assert.Equal("Learning paused (driving)", EvaluationStatusText.Short(
            status with { State = EvaluationState.Paused, PauseReason = EvaluationPauseReason.Driving }));
        Assert.Equal("Learning up to date · gen 7", EvaluationStatusText.Short(status with { ModelGeneration = 7 }));
        Assert.Equal("Learning failed", EvaluationStatusText.Short(status with { State = EvaluationState.Faulted }));
        Assert.Contains("read failed", EvaluationStatusText.Tooltip(status with { LastError = "read failed" }));
    }

    private static async Task WaitForAsync(Func<bool> ready)
    {
        using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(
            TestContext.Current.CancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(5));
        while (!ready())
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), deadline.Token);
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private sealed class FakeWorker(EvaluationPaths paths) : IEvaluationWorkerConnection
    {
        private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private EvaluationStatus _status = EvaluationSnapshots.ReadStopped(paths) with { State = EvaluationState.Idle };
        private bool _started;

        public event Action<string, JsonElement>? Notification;
        internal ConcurrentQueue<string> Methods { get; } = new();
        public Task Completion => _completion.Task;

        public Task<JsonElement> CallAsync(string method, object? parameters, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Methods.Enqueue(method);
            switch (method)
            {
                case EvaluationRpc.Start:
                    _started = true;
                    if (_status.PauseReason == EvaluationPauseReason.None)
                    {
                        _status = _status with { State = EvaluationState.Evaluating };
                    }

                    break;

                case EvaluationRpc.Pause:
                    _status = _status with
                    {
                        State = EvaluationState.Paused,
                        PauseReason = ((EvaluationRpc.PauseRequest)parameters!).reason
                    };
                    break;

                case EvaluationRpc.Resume:
                    _status = _status with
                    {
                        State = _started ? EvaluationState.Evaluating : EvaluationState.Idle,
                        PauseReason = EvaluationPauseReason.None
                    };
                    break;

                case EvaluationRpc.Cancel:
                    ReportIdle();
                    break;

                case EvaluationRpc.Shutdown:
                    return Task.FromResult(JsonSerializer.SerializeToElement(true));
            }

            _status = _status with { UpdatedAt = DateTimeOffset.UtcNow };
            return Task.FromResult(JsonSerializer.SerializeToElement(_status, AtomicFile.JsonOptions));
        }

        public Task CloseAsync(CancellationToken cancellationToken)
        {
            _completion.TrySetResult();

            return Task.CompletedTask;
        }

        internal void ReportIdle()
        {
            _status = _status with
            {
                State = EvaluationState.Idle,
                PauseReason = EvaluationPauseReason.None,
                UpdatedAt = DateTimeOffset.UtcNow
            };
            Notification?.Invoke(EvaluationRpc.Progress, JsonSerializer.SerializeToElement(_status, AtomicFile.JsonOptions));
        }
    }
}
