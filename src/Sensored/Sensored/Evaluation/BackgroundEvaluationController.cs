using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using System.Text.Json;

namespace Sensored;

internal interface IEvaluationWorkerConnection
{
    event Action<string, JsonElement>? Notification;
    Task Completion { get; }
    Task<JsonElement> CallAsync(string method, object? parameters, CancellationToken cancellationToken);
    Task CloseAsync(CancellationToken cancellationToken);
}

/// <summary>
///  Starts and controls the worker and exposes its last status to the application.
///  Notifications run on the thread pool; UI subscribers must marshal to their control.
/// </summary>
internal sealed class BackgroundEvaluationController : IAsyncDisposable
{
    private readonly EvaluationPaths _paths;
    private string _recordingsRoot;
    private readonly string _labelsRoot;
    private readonly string _executable;
    private readonly Func<CancellationToken, Task<IEvaluationWorkerConnection>> _connect;
    private readonly SemaphoreSlim _operations = new(1);
    private readonly object _statusGate = new();
    private EvaluationStatus _status;
    private IEvaluationWorkerConnection? _worker;
    private EvaluationHostConditions? _conditions;
    private EvaluationHostConditions? _pendingConditions;
    private DateTimeOffset? _lastAutomaticIdleSince;
    private int _lastAutomaticCompletionCount = -1;
    private int _dutyCyclePercent;
    private EvaluationPriority _priority;
    private int _policyScheduled;
    private int _disposed;
    private bool _manual;
    private bool _userPaused;

    internal BackgroundEvaluationController(
        EvaluationPaths paths, string recordingsRoot, string labelsRoot, int dutyCyclePercent = 25,
        EvaluationPriority priority = EvaluationPriority.Idle, string? executablePath = null,
        Func<CancellationToken, Task<IEvaluationWorkerConnection>>? connect = null)
    {
        _paths = paths;
        _recordingsRoot = recordingsRoot;
        _labelsRoot = labelsRoot;
        _dutyCyclePercent = dutyCyclePercent;
        _priority = priority;
        _executable = executablePath ?? Environment.ProcessPath
            ?? throw new InvalidOperationException("The application executable was not found.");
        _connect = connect ?? StartProcessAsync;
        _status = EvaluationSnapshots.ReadStopped(paths, dutyCyclePercent, priority);
    }

    internal EvaluationStatus Status
        => Volatile.Read(ref _status);

    internal event EventHandler? StatusChanged;
    internal event EventHandler<int>? ModelPublished;

    internal IReadOnlyList<EvaluationRecordingInfo> ReadRecordings()
        => EvaluationLedger.Load(_paths).ToInfos();

    internal Task SetRecordingsRootAsync(string root)
        => PerformAsync(async () =>
        {
            string fullPath = Path.GetFullPath(root);
            if (!string.Equals(fullPath, _recordingsRoot, StringComparison.OrdinalIgnoreCase))
            {
                await StopWorkerAsync().ConfigureAwait(false);
                _recordingsRoot = fullPath;
                _lastAutomaticIdleSince = null;
            }
        });

    internal Task StartAsync(bool manual)
        => PerformAsync(() => StartCoreAsync(manual));

    internal Task PauseAsync(EvaluationPauseReason reason)
        => PerformAsync(async () =>
        {
            ArgumentOutOfRangeException.ThrowIfEqual(reason, EvaluationPauseReason.None);
            _userPaused |= reason == EvaluationPauseReason.User;
            if (_worker is not null)
            {
                await CallStatusAsync(EvaluationRpc.Pause, new EvaluationRpc.PauseRequest(reason)).ConfigureAwait(false);
            }
        });

    internal Task ResumeAsync()
        => PerformAsync(async () =>
        {
            _userPaused = false;
            EvaluationPauseReason reason = RequiredPause(Volatile.Read(ref _conditions));
            if (_worker is not null && reason == EvaluationPauseReason.None)
            {
                await CallStatusAsync(EvaluationRpc.Resume).ConfigureAwait(false);
            }
        });

    internal Task CancelAsync()
        => PerformAsync(async () =>
        {
            _userPaused = false;
            _lastAutomaticIdleSince = Volatile.Read(ref _conditions)?.IdleSince;
            _lastAutomaticCompletionCount = Status.RecordingsCompleted;
            if (_worker is not null)
            {
                await CallStatusAsync(EvaluationRpc.Cancel).ConfigureAwait(false);
            }
        });

    internal Task SetThrottleAsync(int dutyCyclePercent, EvaluationPriority priority)
        => PerformAsync(async () =>
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(dutyCyclePercent, 5);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(dutyCyclePercent, 100);
            if (!Enum.IsDefined(priority))
            {
                throw new ArgumentOutOfRangeException(nameof(priority));
            }

            _dutyCyclePercent = dutyCyclePercent;
            _priority = priority;
            if (_worker is not null)
            {
                await CallStatusAsync(EvaluationRpc.SetThrottle,
                    new EvaluationRpc.ThrottleRequest(dutyCyclePercent, priority)).ConfigureAwait(false);
            }
            else
            {
                SetStatus(Status with { DutyCyclePercent = dutyCyclePercent, Priority = priority }, fromWorker: false);
            }
        });

    internal void UpdateConditions(EvaluationHostConditions conditions)
    {
        Volatile.Write(ref _conditions, conditions);
        SchedulePolicy(conditions);
    }

    private void SchedulePolicy(EvaluationHostConditions conditions)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        Interlocked.Exchange(ref _pendingConditions, conditions);
        if (Interlocked.Exchange(ref _policyScheduled, 1) == 0)
        {
            _ = Task.Run(RunPolicyAsync);
        }
    }

    private async Task RunPolicyAsync()
    {
        try
        {
            while (Interlocked.Exchange(ref _pendingConditions, null) is { } conditions
                && Volatile.Read(ref _disposed) == 0)
            {
                await PerformAsync(() => ApplyConditionsAsync(conditions)).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or InvalidOperationException or OperationCanceledException or System.ComponentModel.Win32Exception)
        {
            if (Volatile.Read(ref _disposed) == 0)
            {
                SetStatus(Status with { State = EvaluationState.Faulted, LastError = exception.Message }, fromWorker: false);
            }
        }
        finally
        {
            Interlocked.Exchange(ref _policyScheduled, 0);
            if (Volatile.Read(ref _pendingConditions) is not null && Volatile.Read(ref _disposed) == 0
                && Interlocked.Exchange(ref _policyScheduled, 1) == 0)
            {
                _ = Task.Run(RunPolicyAsync);
            }
        }
    }

    private async Task ApplyConditionsAsync(EvaluationHostConditions conditions)
    {
        if (_worker is not null)
        {
            if (Status.State == EvaluationState.Idle)
            {
                await StopWorkerAsync().ConfigureAwait(false);
            }
            else
            {
                EvaluationPauseReason required = RequiredPause(conditions);
                if (required != EvaluationPauseReason.None && Status.PauseReason != required)
                {
                    await CallStatusAsync(EvaluationRpc.Pause, new EvaluationRpc.PauseRequest(required)).ConfigureAwait(false);
                }
                else if (required == EvaluationPauseReason.None && Status.State == EvaluationState.Paused)
                {
                    await CallStatusAsync(EvaluationRpc.Resume).ConfigureAwait(false);
                }

                return;
            }
        }

        if (!conditions.Automatic || conditions.DrivingOrReplay || (conditions.RequireAcPower && !conditions.OnAcPower)
            || conditions.Now - conditions.IdleSince < TimeSpan.FromMinutes(conditions.IdleMinutes))
        {
            return;
        }

        if (_lastAutomaticIdleSince != conditions.IdleSince || _lastAutomaticCompletionCount < Status.RecordingsCompleted)
        {
            _lastAutomaticIdleSince = conditions.IdleSince;
            _lastAutomaticCompletionCount = Status.RecordingsCompleted;
            if (MayHaveWork())
            {
                await StartCoreAsync(manual: false).ConfigureAwait(false);
            }
        }
    }

    private bool MayHaveWork()
    {
        Dictionary<string, EvaluationLedgerEntry> entries = EvaluationLedger.Load(_paths).Entries
            .ToDictionary(static entry => entry.Name, StringComparer.OrdinalIgnoreCase);
        DateTimeOffset? publishedAt = LearnedModelStore.TryLoad(_paths.Model)?.CreatedAt;
        if (entries.Values.Any(entry => entry.State == EvaluationRecordingState.Completed
            && entry.CompletedAt is { } finished && (publishedAt is null || finished > publishedAt)))
        {
            return true;
        }

        return EvaluationRecordingCatalog.Scan(_recordingsRoot).Any(recording =>
            recording.Finalized && (!entries.TryGetValue(recording.Name, out EvaluationLedgerEntry? entry)
                || entry.Fingerprint != recording.Fingerprint || entry.EvaluatorVersion != EvaluationLedger.EvaluatorVersion
                || entry.State is EvaluationRecordingState.Pending or EvaluationRecordingState.InProgress or EvaluationRecordingState.Incomplete
                || entry.State == EvaluationRecordingState.Failed && entry.Attempts < 3));
    }

    private EvaluationPauseReason RequiredPause(EvaluationHostConditions? conditions)
    {
        if (conditions is { DrivingOrReplay: true })
        {
            return EvaluationPauseReason.Driving;
        }

        if (!_manual && conditions is { RequireAcPower: true, OnAcPower: false })
        {
            return EvaluationPauseReason.OnBattery;
        }

        return _userPaused ? EvaluationPauseReason.User : EvaluationPauseReason.None;
    }

    private async Task StartCoreAsync(bool manual)
    {
        _manual = manual;
        if (_worker is null)
        {
            SetStatus(Status with { State = EvaluationState.Starting, LastError = null }, fromWorker: false);
            using CancellationTokenSource startup = new(TimeSpan.FromSeconds(10));
            try
            {
                _worker = await _connect(startup.Token).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is IOException or OperationCanceledException
                or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                SetStatus(Status with { State = EvaluationState.Faulted, LastError = exception.Message }, fromWorker: false);
                throw;
            }

            _worker.Notification += OnNotification;
            _ = ObserveDisconnectAsync(_worker);
        }

        EvaluationPauseReason pause = RequiredPause(Volatile.Read(ref _conditions));
        if (pause != EvaluationPauseReason.None)
        {
            await CallStatusAsync(EvaluationRpc.Pause, new EvaluationRpc.PauseRequest(pause)).ConfigureAwait(false);
        }
        else if (Status.State == EvaluationState.Paused)
        {
            await CallStatusAsync(EvaluationRpc.Resume).ConfigureAwait(false);
        }

        await CallStatusAsync(EvaluationRpc.Start, new EvaluationRpc.StartRequest(rescan: true)).ConfigureAwait(false);
    }

    private async Task CallStatusAsync(string method, object? parameters = null)
    {
        if (_worker is not { } worker)
        {
            return;
        }

        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(10));
        JsonElement result = await worker.CallAsync(method, parameters, timeout.Token).ConfigureAwait(false);
        if (result.Deserialize<EvaluationStatus>(AtomicFile.JsonOptions) is { } snapshot)
        {
            SetStatus(snapshot, fromWorker: true);
        }
    }

    private void OnNotification(string method, JsonElement parameters)
    {
        if (method == EvaluationRpc.Progress
            && parameters.Deserialize<EvaluationStatus>(AtomicFile.JsonOptions) is { } status)
        {
            SetStatus(status, fromWorker: true);
            if (status.State == EvaluationState.Idle)
            {
                SchedulePolicy(Volatile.Read(ref _conditions)
                    ?? new(false, true, 5, false, true, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
            }
        }
        else if (method == EvaluationRpc.ModelPublished
            && parameters.Deserialize<EvaluationRpc.ModelNotification>(AtomicFile.JsonOptions) is { } model)
        {
            ThreadPool.QueueUserWorkItem(_ => ModelPublished?.Invoke(this, model.generation));
        }
    }

    private async Task ObserveDisconnectAsync(IEvaluationWorkerConnection worker)
    {
        await worker.Completion.ConfigureAwait(false);
        await PerformAsync(async () =>
        {
            if (ReferenceEquals(_worker, worker))
            {
                await StopWorkerAsync(requestShutdown: false).ConfigureAwait(false);
            }
        }).ConfigureAwait(false);
    }

    private async Task StopWorkerAsync(bool requestShutdown = true)
    {
        if (_worker is not { } worker)
        {
            return;
        }

        _worker = null;
        worker.Notification -= OnNotification;
        using CancellationTokenSource deadline = new(TimeSpan.FromSeconds(2));
        try
        {
            if (requestShutdown && !worker.Completion.IsCompleted)
            {
                await worker.CallAsync(EvaluationRpc.Shutdown, null, deadline.Token).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException)
        {
            // The same shutdown deadline applies to a disconnected or unresponsive worker.
        }
        finally
        {
            await worker.CloseAsync(deadline.Token).ConfigureAwait(false);
            SetStatus(EvaluationSnapshots.ReadStopped(_paths, _dutyCyclePercent, _priority), fromWorker: false);
        }
    }

    private async Task PerformAsync(Func<Task> action)
    {
        await _operations.WaitAsync().ConfigureAwait(false);
        try
        {
            if (Volatile.Read(ref _disposed) == 0)
            {
                await action().ConfigureAwait(false);
            }
        }
        finally
        {
            _operations.Release();
        }
    }

    private void SetStatus(EvaluationStatus status, bool fromWorker)
    {
        lock (_statusGate)
        {
            if (fromWorker && status.UpdatedAt < _status.UpdatedAt && _status.State != EvaluationState.Starting)
            {
                return;
            }

            if (status == _status)
            {
                return;
            }

            Volatile.Write(ref _status, status);
        }

        ThreadPool.QueueUserWorkItem(_ => StatusChanged?.Invoke(this, EventArgs.Empty));
    }

    private Task<IEvaluationWorkerConnection> StartProcessAsync(CancellationToken cancellationToken)
        => ProcessConnection.StartAsync(
            _executable, _paths, _recordingsRoot, _labelsRoot, _dutyCyclePercent, _priority, cancellationToken);

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        await _operations.WaitAsync().ConfigureAwait(false);
        try
        {
            await StopWorkerAsync().ConfigureAwait(false);
        }
        finally
        {
            _operations.Release();
        }
    }

    private sealed class ProcessConnection(Process process, JsonLineRpcConnection rpc) : IEvaluationWorkerConnection
    {
        public event Action<string, JsonElement>? Notification
        {
            add => rpc.Notification += value;
            remove => rpc.Notification -= value;
        }

        public Task Completion => rpc.Completion;

        public Task<JsonElement> CallAsync(string method, object? parameters, CancellationToken cancellationToken)
            => rpc.CallAsync(method, parameters, cancellationToken);

        public async Task CloseAsync(CancellationToken cancellationToken)
        {
            using (process)
            {
                await rpc.DisposeAsync().ConfigureAwait(false);
                try
                {
                    await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    KillIfRunning(process);
                    await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
                }
            }
        }

        internal static async Task<IEvaluationWorkerConnection> StartAsync(
            string executable, EvaluationPaths paths, string recordingsRoot, string labelsRoot, int dutyCyclePercent,
            EvaluationPriority priority, CancellationToken cancellationToken)
        {
            string pipeName = $"WARP.Sensored.Evaluation.{Guid.NewGuid():N}";
            ProcessStartInfo start = new(executable) { UseShellExecute = false, CreateNoWindow = true };
            foreach (string argument in new[]
            {
                EvaluationWorkerOptions.Switch,
                "--data-root", paths.DataRoot,
                "--recordings-root", recordingsRoot,
                "--labels-root", labelsRoot,
                "--pipe", pipeName,
                "--parent-pid", Environment.ProcessId.ToString(CultureInfo.InvariantCulture),
                "--throttle", dutyCyclePercent.ToString(CultureInfo.InvariantCulture),
                "--priority", priority == EvaluationPriority.Idle ? "idle" : "belownormal"
            })
            {
                start.ArgumentList.Add(argument);
            }

            Process process = Process.Start(start) ?? throw new IOException("Unable to start the evaluation worker.");
            NamedPipeClientStream pipe = new(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            try
            {
                Task connected = pipe.ConnectAsync(cancellationToken);
                Task exited = process.WaitForExitAsync(cancellationToken);
                if (await Task.WhenAny(connected, exited).ConfigureAwait(false) == exited && process.HasExited)
                {
                    throw new IOException(FormattableString.Invariant($"The evaluation worker exited with code {process.ExitCode}."));
                }

                await connected.ConfigureAwait(false);
                JsonLineRpcConnection rpc = new(pipe);
                rpc.StartListening();

                return new ProcessConnection(process, rpc);
            }
            catch
            {
                await pipe.DisposeAsync().ConfigureAwait(false);
                KillIfRunning(process);
                process.Dispose();
                throw;
            }
        }

        private static void KillIfRunning(Process process)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch (InvalidOperationException) when (process.HasExited)
            {
            }
        }
    }
}
