using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Sensored;

/// <summary>
///  Owns evaluation state and durable storage in the dedicated worker process.
/// </summary>
internal sealed class EvaluationWorkerHost : IDisposable
{
    private readonly EvaluationWorkerOptions _options;
    private readonly EvaluationLedger _ledger;
    private readonly EvaluationJournal _journal;
    private readonly EvaluationThrottle _throttle;
    private readonly object _gate = new();
    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly CancellationTokenSource _lifetime = new();
    private JsonLineRpcConnection? _connection;
    private CancellationTokenSource? _activeWork;
    private TaskCompletionSource? _pause;
    private EvaluationPauseReason _pauseReason;
    private EvaluationStatus _status;
    private EvaluationState _phase = EvaluationState.Idle;
    private bool _startRequested;
    private bool _scanRequested = true;
    private long _currentBytes;

    private EvaluationWorkerHost(EvaluationWorkerOptions options, EvaluationJournal journal)
    {
        _options = options;
        _journal = journal;
        _ledger = EvaluationLedger.Load(options.Paths);
        _status = EvaluationSnapshots.ReadStopped(options.Paths, options.DutyCyclePercent, options.Priority) with
        {
            State = EvaluationState.Idle,
            DutyCyclePercent = options.DutyCyclePercent,
            Priority = options.Priority
        };
        _throttle = new(options.DutyCyclePercent, waitForPermit: WaitForPermitAsync);
        foreach (EvaluationLedgerEntry entry in _ledger.Entries)
        {
            if (entry.State == EvaluationRecordingState.InProgress
                || (entry.State == EvaluationRecordingState.Pending && File.Exists(options.Paths.Checkpoint(entry.Name))))
            {
                _journal.Append("recovered", entry.Name, entry.ChunksDone);
                _status = _status with { RecoveredInterruptions = _status.RecoveredInterruptions + 1 };
            }
            else if (entry.State == EvaluationRecordingState.Completed)
            {
                options.Paths.DeleteCheckpoint(entry.Name);
            }
        }
    }

    /// <summary>
    ///  Acquires and releases the named mutex on the calling thread, even while the worker awaits I/O.
    /// </summary>
    internal static int Run(EvaluationWorkerOptions options)
    {
        string normalized = options.Paths.DataRoot.ToUpperInvariant();
        string suffix = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)))[..16];
        using Mutex mutex = new(initiallyOwned: false, name: $"Local\\WARP.Sensored.Evaluation.{suffix}");
        try
        {
            try
            {
                if (!mutex.WaitOne(TimeSpan.Zero))
                {
                    return 3;
                }
            }
            catch (AbandonedMutexException)
            {
                // This worker owns the abandoned mutex and can recover the dead writer's snapshots.
            }

            try
            {
                SetProcessPriority(options.Priority);
                options.Paths.DeleteStagingFiles();
                using EvaluationJournal journal = new(options.Paths.Journal);
                journal.Append("worker-started");
                using EvaluationWorkerHost host = new(options, journal);

                return host.RunAsync().GetAwaiter().GetResult();
            }
            finally
            {
                mutex.ReleaseMutex();
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or Win32Exception
            or InvalidOperationException or JsonException or ArgumentException)
        {
            WriteLog(options.Paths, exception);
            return 4;
        }
    }

    private async Task<int> RunAsync()
    {
        Task pipe = Task.CompletedTask;
        Task parent = WatchParentAsync(_lifetime.Token);
        int exitCode = 0;
        try
        {
            lock (_gate)
            {
                PublishStatus();
                if (_options.Autostart)
                {
                    RequestStart(rescan: true);
                }
                else if (_options.ExitWhenIdle)
                {
                    return 0;
                }
            }

            pipe = ListenAsync(_lifetime.Token);
            while (!_lifetime.IsCancellationRequested)
            {
                await _wake.WaitAsync(_lifetime.Token).ConfigureAwait(false);
                using CancellationTokenSource work = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
                bool scan;
                lock (_gate)
                {
                    if (!_startRequested)
                    {
                        continue;
                    }

                    _activeWork = work;
                    _startRequested = false;
                    scan = _scanRequested;
                    _scanRequested = false;
                }

                try
                {
                    await EvaluateQueueAsync(scan, work.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (work.IsCancellationRequested)
                {
                    // Cancellation discards only the uncommitted chunk.
                }
                finally
                {
                    lock (_gate)
                    {
                        _activeWork = null;
                        if (_phase != EvaluationState.Stopping)
                        {
                            SetIdle();
                        }
                    }
                }

                lock (_gate)
                {
                    if (_options.ExitWhenIdle && !_startRequested)
                    {
                        break;
                    }
                }
            }
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or Win32Exception
            or InvalidOperationException or JsonException or ArgumentException)
        {
            exitCode = 4;
            lock (_gate)
            {
                _phase = EvaluationState.Faulted;
                _status = _status with { LastError = exception.Message };
                PublishStatus();
            }

            WriteLog(_options.Paths, exception);
        }
        finally
        {
            _lifetime.Cancel();
            await Task.WhenAll(pipe, parent).ConfigureAwait(false);
            _journal.Append("worker-stopped");
        }

        return exitCode;
    }

    private async Task EvaluateQueueAsync(bool scan, CancellationToken cancellationToken)
    {
        await WaitForPermitAsync(cancellationToken).ConfigureAwait(false);
        if (scan)
        {
            lock (_gate)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _phase = EvaluationState.Scanning;
                PublishStatus();
            }

            IReadOnlyList<EvaluationRecording> catalog = EvaluationRecordingCatalog.Scan(_options.RecordingsRoot);
            lock (_gate)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _ledger.Reconcile(catalog, _options.ChunkParts);
                _ledger.Save();
                _journal.Append("scan", detail: FormattableString.Invariant($"{catalog.Count} recording folders"));
                PublishStatus();
            }
        }

        EvaluationLedgerEntry[] queue;
        lock (_gate)
        {
            queue =
            [
                .. _ledger.Entries
                    .Where(static entry => entry.State is EvaluationRecordingState.Pending or EvaluationRecordingState.InProgress)
                    .OrderBy(static entry => Directory.GetCreationTimeUtc(entry.FolderPath))
                    .ThenBy(static entry => entry.Name, StringComparer.Ordinal)
            ];
        }

        foreach (EvaluationLedgerEntry pending in queue)
        {
            await WaitForPermitAsync(cancellationToken).ConfigureAwait(false);
            EvaluationLedgerEntry entry = pending with { State = EvaluationRecordingState.InProgress, LastError = null };
            lock (_gate)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _phase = EvaluationState.Evaluating;
                _status = _status with
                {
                    CurrentRecording = entry.Name,
                    CurrentChunk = entry.ChunksDone,
                    CurrentChunkCount = entry.ChunkCount,
                    CurrentPart = null
                };
                _currentBytes = entry.ChunkCount == 0 ? 0
                    : (long)(entry.Bytes * ((double)entry.ChunksDone / entry.ChunkCount));
                _ledger.Update(entry);
                _ledger.Save();
                _journal.Append("recording-started", entry.Name, entry.ChunksDone);
                PublishStatus();
            }

            RecordingEvaluationOutcome outcome = await RecordingEvaluator.RunAsync(
                entry,
                new(_options.Paths, TimeSpan.FromMilliseconds(_options.ChunkDelayMilliseconds)),
                _throttle,
                ReportProgressAsync,
                cancellationToken).ConfigureAwait(false);
            lock (_gate)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (outcome.Result is not null)
                {
                    entry = entry with
                    {
                        State = EvaluationRecordingState.Completed,
                        CompletedAt = DateTimeOffset.UtcNow,
                        ChunksDone = entry.ChunkCount
                    };
                    _ledger.Update(entry);
                    _ledger.Save();
                    _options.Paths.DeleteCheckpoint(entry.Name);
                    _journal.Append("recording-done", entry.Name);
                }
                else
                {
                    entry = entry with
                    {
                        State = EvaluationRecordingState.Failed,
                        Attempts = entry.Attempts + 1,
                        LastError = outcome.Error
                    };
                    _ledger.Update(entry);
                    _ledger.Save();
                    _journal.Append("recording-failed", entry.Name, detail: outcome.Error);
                    _status = _status with { LastError = outcome.Error };
                }

                PublishStatus();
            }

            PublishModel();

            Task ReportProgressAsync(EvaluationChunkProgress progress)
            {
                lock (_gate)
                {
                    _currentBytes = progress.BytesProcessed;
                    if (progress.CheckpointAt is { } checkpoint)
                    {
                        entry = entry with { ChunksDone = progress.ChunksDone };
                        _ledger.Update(entry);
                        _ledger.Save();
                        _journal.Append("chunk-done", entry.Name, progress.ChunksDone);
                        _status = _status with { LastCheckpointAt = checkpoint };
                    }

                    cancellationToken.ThrowIfCancellationRequested();
                    if (progress.CheckpointAt is not null || progress.Part != _status.CurrentPart
                        || DateTimeOffset.UtcNow - _status.UpdatedAt >= TimeSpan.FromSeconds(2))
                    {
                        _status = _status with
                        {
                            CurrentChunk = progress.Part is null ? progress.ChunksDone : progress.ChunksDone + 1,
                            CurrentPart = progress.Part
                        };
                        PublishStatus();
                    }
                }

                return Task.CompletedTask;
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        PublishModel();
    }

    private void PublishModel()
    {
        if (LearnedModelPublisher.PublishIfChanged(_options.Paths, _options.LabelsRoot) is not { } model)
        {
            return;
        }

        lock (_gate)
        {
            _status = EvaluationSnapshots.WithModel(_status, model);
            _journal.Append("model-published", detail: model.ContentHash);
            PublishStatus();
            _connection?.PostNotification(EvaluationRpc.ModelPublished, new EvaluationRpc.ModelNotification(model.Generation));
        }
    }

    private async Task ListenAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await using NamedPipeServerStream pipe = new(
                    _options.PipeName, PipeDirection.InOut, maxNumberOfServerInstances: 1,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
                await using JsonLineRpcConnection connection = new(pipe, ProcessRequest, AfterResponse);
                lock (_gate)
                {
                    _connection = connection;
                }

                try
                {
                    connection.StartListening();
                    await connection.Completion.WaitAsync(cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    lock (_gate)
                    {
                        _connection = null;
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (IOException exception)
            {
                WriteLog(_options.Paths, exception);
                if (!cancellationToken.IsCancellationRequested)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(100), CancellationToken.None).ConfigureAwait(false);
                }
            }
        }
    }

    private async Task WatchParentAsync(CancellationToken cancellationToken)
    {
        try
        {
            using Process parent = Process.GetProcessById(_options.ParentPid);
            await parent.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            _lifetime.Cancel();
        }
        catch (ArgumentException)
        {
            _lifetime.Cancel();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    private object ProcessRequest(string method, JsonElement parameters)
    {
        lock (_gate)
        {
            switch (method)
            {
                case EvaluationRpc.GetStatus:
                    break;

                case EvaluationRpc.Start:
                    EvaluationRpc.StartRequest start = ParseParams<EvaluationRpc.StartRequest>(parameters, "rescan");
                    RequestStart(start.rescan);
                    break;

                case EvaluationRpc.Pause:
                    EvaluationRpc.PauseRequest pause = ParseParams<EvaluationRpc.PauseRequest>(parameters, "reason");
                    if (pause.reason == EvaluationPauseReason.None)
                    {
                        throw new EvaluationRpcException(-32602, "A pause reason is required.");
                    }

                    _pause ??= new(TaskCreationOptions.RunContinuationsAsynchronously);
                    _pauseReason = pause.reason;
                    _journal.Append("paused", detail: pause.reason.ToString());
                    PublishStatus();
                    break;

                case EvaluationRpc.Resume:
                    ClearPause();
                    _journal.Append("resumed");
                    PublishStatus();
                    break;

                case EvaluationRpc.Cancel:
                    _startRequested = false;
                    _activeWork?.Cancel();
                    ClearPause();
                    _journal.Append("cancelled");
                    SetIdle();
                    break;

                case EvaluationRpc.SetThrottle:
                    EvaluationRpc.ThrottleRequest throttle = ParseParams<EvaluationRpc.ThrottleRequest>(
                        parameters, "dutyCyclePercent", "priority");
                    if (throttle.dutyCyclePercent is < 5 or > 100)
                    {
                        throw new EvaluationRpcException(-32602, "Throttle must be between 5 and 100 percent.");
                    }

                    SetProcessPriority(throttle.priority);
                    _throttle.DutyCyclePercent = throttle.dutyCyclePercent;
                    _status = _status with { DutyCyclePercent = throttle.dutyCyclePercent, Priority = throttle.priority };
                    PublishStatus();
                    break;

                case EvaluationRpc.Shutdown:
                    _phase = EvaluationState.Stopping;
                    PublishStatus();
                    return true;

                default:
                    throw new EvaluationRpcException(-32601, $"Unknown evaluation method: {method}.");
            }

            return _status;
        }
    }

    private void AfterResponse(string method)
    {
        if (method == EvaluationRpc.Shutdown)
        {
            _lifetime.Cancel();
        }
    }

    private void RequestStart(bool rescan)
    {
        _startRequested = true;
        _scanRequested |= rescan;
        if (_phase == EvaluationState.Idle)
        {
            _phase = EvaluationState.Scanning;
            PublishStatus();
        }

        if (_wake.CurrentCount == 0)
        {
            _wake.Release();
        }
    }

    private Task WaitForPermitAsync(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            cancellationToken.ThrowIfCancellationRequested();

            return _pause?.Task.WaitAsync(cancellationToken) ?? Task.CompletedTask;
        }
    }

    private void ClearPause()
    {
        _pause?.TrySetResult();
        _pause = null;
        _pauseReason = EvaluationPauseReason.None;
    }

    private void SetIdle()
    {
        _phase = EvaluationState.Idle;
        _currentBytes = 0;
        _status = _status with { CurrentRecording = null, CurrentChunk = 0, CurrentChunkCount = 0, CurrentPart = null };
        PublishStatus();
    }

    private void PublishStatus()
    {
        bool paused = _pause is not null && _phase is not (EvaluationState.Stopping or EvaluationState.Faulted);
        _status = _status with
        {
            State = paused ? EvaluationState.Paused : _phase,
            PauseReason = paused ? _pauseReason : EvaluationPauseReason.None,
            UpdatedAt = DateTimeOffset.UtcNow
        };
        _status = EvaluationSnapshots.WithLedger(_status, _ledger.Entries, _currentBytes);
        AtomicFile.Write(_options.Paths.Status, _status);
        _connection?.PostNotification(EvaluationRpc.Progress, _status);
    }

    private static T ParseParams<T>(JsonElement parameters, params string[] required)
    {
        try
        {
            if (parameters.ValueKind == JsonValueKind.Object
                && required.All(name => parameters.TryGetProperty(name, out _))
                && parameters.Deserialize<T>(AtomicFile.JsonOptions) is { } result)
            {
                return result;
            }
        }
        catch (JsonException)
        {
        }

        throw new EvaluationRpcException(-32602, "Invalid evaluation method parameters.");
    }

    private static void SetProcessPriority(EvaluationPriority priority)
    {
        using Process process = Process.GetCurrentProcess();
        process.PriorityClass = priority == EvaluationPriority.Idle ? ProcessPriorityClass.Idle : ProcessPriorityClass.BelowNormal;
    }

    private static void WriteLog(EvaluationPaths paths, Exception exception)
    {
        try
        {
            Directory.CreateDirectory(paths.DataRoot);
            if (File.Exists(paths.WorkerLog) && new FileInfo(paths.WorkerLog).Length > 64 * 1024)
            {
                File.Move(paths.WorkerLog, paths.WorkerLog + ".old", overwrite: true);
            }

            File.AppendAllText(paths.WorkerLog, FormattableString.Invariant($"{DateTimeOffset.UtcNow:O} {exception}\n"));
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(exception);
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _lifetime.Dispose();
        _wake.Dispose();
    }
}
