using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using System.Text.Json;
using WarpToolkit.Sensors;

namespace Sensored.Tests;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class EvaluationWorkerProcessCollection
{
    public const string Name = "Sensored evaluation worker process";
}

/// <summary>
///  Runs the actual packaged entry point, including process death, restart and pipe controls.
/// </summary>
[Collection(EvaluationWorkerProcessCollection.Name)]
public sealed class EvaluationWorkerProcessTests : IDisposable
{
    private readonly string _root = Path.Combine(AppContext.BaseDirectory, "EvaluationTests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task KilledTwiceAndResumedWorkerMatchesUninterruptedResultBytes()
    {
        using CancellationTokenSource deadline = CreateDeadline();
        CancellationToken token = deadline.Token;
        string sources = Path.Combine(_root, "recordings");
        await WriteSourcesAsync(sources);
        EvaluationPaths resumed = new(Path.Combine(_root, "resumed"));

        await using (EvaluationWorkerProcess first = Start(resumed, sources, autostart: true, chunkDelayMilliseconds: 300))
        {
            JsonLineRpcConnection rpc = await first.ConnectAsync(token);
            EvaluationStatus progress = await WaitForStatusAsync(rpc, status => status.CurrentRecording is not null
                && status.CurrentPart is null && status.CurrentChunk >= 2, token);
            await first.KillAsync(token);
            string name = progress.CurrentRecording!;
            EvaluationCheckpoint checkpoint = AtomicFile.TryRead<EvaluationCheckpoint>(resumed.Checkpoint(name))!;
            Assert.True(checkpoint.NextChunk >= 2);
            Assert.Equal(EvaluationRecordingState.InProgress,
                Assert.Single(EvaluationLedger.Load(resumed).ToInfos(), item => item.Name == name).State);
            Assert.False(File.Exists(resumed.Result(name)));
        }

        await using (EvaluationWorkerProcess second = Start(resumed, sources, autostart: true, chunkDelayMilliseconds: 300))
        {
            JsonLineRpcConnection rpc = await second.ConnectAsync(token);
            Assert.True((await CallStatusAsync(rpc, EvaluationRpc.GetStatus, null, token)).RecoveredInterruptions >= 1);
            await second.KillAsync(token);
        }

        await using (EvaluationWorkerProcess final = Start(resumed, sources, autostart: true, exitWhenIdle: true))
        {
            Assert.Equal(0, await final.WaitForExitAsync(token));
        }

        EvaluationJournalEvent[] recovery = [.. EvaluationJournal.Read(resumed.Journal)
            .Where(static entry => entry.Event == "recovered")];
        Assert.True(recovery.Length >= 2);
        Assert.True(AtomicFile.TryRead<EvaluationStatus>(resumed.Status)!.RecoveredInterruptions >= 2);
        Assert.Equal(2, EvaluationLedger.Load(resumed).ToInfos().Count(
            static item => item.State == EvaluationRecordingState.Completed));
        Assert.Empty(Directory.GetFiles(resumed.Checkpoints, "*.json*"));
        LearnedModel restored = Assert.IsType<LearnedModel>(LearnedModelStore.TryLoad(resumed.Model));

        EvaluationPaths uninterrupted = new(Path.Combine(_root, "uninterrupted"));
        await using (EvaluationWorkerProcess baseline = Start(uninterrupted, sources, autostart: true, exitWhenIdle: true))
        {
            Assert.Equal(0, await baseline.WaitForExitAsync(token));
        }

        foreach (string name in new[] { "first", "second" })
        {
            Assert.Equal(await File.ReadAllBytesAsync(uninterrupted.Result(name), token),
                await File.ReadAllBytesAsync(resumed.Result(name), token));
        }

        Assert.Equal(LearnedModelStore.TryLoad(uninterrupted.Model)!.ContentHash, restored.ContentHash);
    }

    [Fact]
    public async Task PipeControlsPauseWithoutCompletingChunksThenResumeCancelAndShutdown()
    {
        using CancellationTokenSource deadline = CreateDeadline();
        CancellationToken token = deadline.Token;
        string sources = Path.Combine(_root, "recordings");
        await WriteSourcesAsync(sources);
        EvaluationPaths paths = new(Path.Combine(_root, "learning"));
        await using EvaluationWorkerProcess worker = Start(paths, sources, chunkDelayMilliseconds: 300);
        JsonLineRpcConnection rpc = await worker.ConnectAsync(token);
        Assert.Equal(EvaluationState.Idle, (await CallStatusAsync(rpc, EvaluationRpc.GetStatus, null, token)).State);
        EvaluationRpcException invalid = await Assert.ThrowsAsync<EvaluationRpcException>(
            () => rpc.CallAsync(EvaluationRpc.Pause, new EvaluationRpc.PauseRequest(EvaluationPauseReason.None), token));
        Assert.Equal(-32602, invalid.Code);
        EvaluationRpcException unknown = await Assert.ThrowsAsync<EvaluationRpcException>(
            () => rpc.CallAsync("unknown", null, token));
        Assert.Equal(-32601, unknown.Code);
        await CallStatusAsync(rpc, EvaluationRpc.Start, new EvaluationRpc.StartRequest(rescan: true), token);
        await WaitForStatusAsync(rpc, static status => status.LastCheckpointAt is not null, token);
        EvaluationStatus paused = await CallStatusAsync(
            rpc, EvaluationRpc.Pause, new EvaluationRpc.PauseRequest(EvaluationPauseReason.User), token);
        Assert.Equal(EvaluationState.Paused, paused.State);
        int chunks = EvaluationJournal.Read(paths.Journal).Count(static entry => entry.Event == "chunk-done");
        await Task.Delay(TimeSpan.FromSeconds(1), token);
        Assert.Equal(chunks, EvaluationJournal.Read(paths.Journal).Count(static entry => entry.Event == "chunk-done"));

        EvaluationStatus throttle = await CallStatusAsync(rpc, EvaluationRpc.SetThrottle,
            new EvaluationRpc.ThrottleRequest(40, EvaluationPriority.BelowNormal), token);
        Assert.Equal(40, throttle.DutyCyclePercent);
        Assert.Equal(EvaluationPriority.BelowNormal, throttle.Priority);
        EvaluationStatus resumed = await CallStatusAsync(rpc, EvaluationRpc.Resume, null, token);
        Assert.Equal(EvaluationState.Evaluating, resumed.State);
        await WaitForStatusAsync(rpc, status => status.LastCheckpointAt > paused.LastCheckpointAt, token);
        Assert.Equal(EvaluationState.Idle, (await CallStatusAsync(rpc, EvaluationRpc.Cancel, null, token)).State);
        Assert.True((await rpc.CallAsync(EvaluationRpc.Shutdown, null, token)).GetBoolean());
        Assert.Equal(0, await worker.WaitForExitAsync(token));
        Assert.Contains(EvaluationLedger.Load(paths).ToInfos(),
            static item => item.State is EvaluationRecordingState.Pending or EvaluationRecordingState.InProgress);
    }

    [Fact]
    public async Task SecondWorkerForTheSameDataRootExitsWithAlreadyRunningStatus()
    {
        using CancellationTokenSource deadline = CreateDeadline();
        CancellationToken token = deadline.Token;
        EvaluationPaths paths = new(Path.Combine(_root, "learning"));
        string sources = Path.Combine(_root, "recordings");
        await using EvaluationWorkerProcess first = Start(paths, sources);
        JsonLineRpcConnection rpc = await first.ConnectAsync(token);
        Assert.Equal(EvaluationState.Idle, (await CallStatusAsync(rpc, EvaluationRpc.GetStatus, null, token)).State);
        await using EvaluationWorkerProcess second = Start(paths, sources);
        Assert.Equal(3, await second.WaitForExitAsync(token));
        Assert.True((await rpc.CallAsync(EvaluationRpc.Shutdown, null, token)).GetBoolean());
        Assert.Equal(0, await first.WaitForExitAsync(token));
    }

    [Fact]
    public async Task WorkerExitsWhenItsParentDies()
    {
        using CancellationTokenSource deadline = CreateDeadline();
        CancellationToken token = deadline.Token;
        ProcessStartInfo helper = new("powershell.exe", "-NoProfile -NonInteractive -Command \"Start-Sleep -Seconds 30\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true
        };
        using Process parent = Process.Start(helper)!;
        try
        {
            await using EvaluationWorkerProcess worker = Start(
                new(Path.Combine(_root, "learning")), Path.Combine(_root, "recordings"), parentPid: parent.Id);
            JsonLineRpcConnection rpc = await worker.ConnectAsync(token);
            Assert.Equal(EvaluationState.Idle, (await CallStatusAsync(rpc, EvaluationRpc.GetStatus, null, token)).State);
            parent.Kill(entireProcessTree: true);
            using CancellationTokenSource exitDeadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            exitDeadline.CancelAfter(TimeSpan.FromSeconds(5));
            Assert.Equal(0, await worker.WaitForExitAsync(exitDeadline.Token));
        }
        finally
        {
            if (!parent.HasExited)
            {
                parent.Kill(entireProcessTree: true);
            }

            await parent.WaitForExitAsync(CancellationToken.None);
        }
    }

    private EvaluationWorkerProcess Start(
        EvaluationPaths paths, string sources, bool autostart = false, bool exitWhenIdle = false,
        int chunkDelayMilliseconds = 0, int? parentPid = null)
        => EvaluationWorkerProcess.Start(paths, sources, Path.Combine(_root, "labels"),
            autostart, exitWhenIdle, chunkDelayMilliseconds, chunkParts: 1, parentPid: parentPid);

    private static async Task<EvaluationStatus> WaitForStatusAsync(
        JsonLineRpcConnection rpc, Func<EvaluationStatus, bool> predicate, CancellationToken token)
    {
        TaskCompletionSource<EvaluationStatus> matching = new(TaskCreationOptions.RunContinuationsAsynchronously);

        void Observe(string method, JsonElement message)
        {
            if (method == EvaluationRpc.Progress && message.Deserialize<EvaluationStatus>(AtomicFile.JsonOptions) is { } status
                && predicate(status))
            {
                matching.TrySetResult(status);
            }
        }

        rpc.Notification += Observe;
        try
        {
            EvaluationStatus current = await CallStatusAsync(rpc, EvaluationRpc.GetStatus, null, token);

            return predicate(current) ? current : await matching.Task.WaitAsync(token);
        }
        finally
        {
            rpc.Notification -= Observe;
        }
    }

    private static async Task<EvaluationStatus> CallStatusAsync(
        JsonLineRpcConnection rpc, string method, object? parameters, CancellationToken token)
    {
        JsonElement result = await rpc.CallAsync(method, parameters, token);

        return result.Deserialize<EvaluationStatus>(AtomicFile.JsonOptions)!;
    }

    private static async Task WriteSourcesAsync(string sources)
    {
        IEnumerable<SensorEnvelope>[] parts =
        [
            .. Enumerable.Range(0, 6).Select(static part =>
                SyntheticRecording.Drive(movingSeconds: 12, stoppedSeconds: 3, firstSecond: part * 18))
        ];
        await SyntheticRecording.WriteAsync(Path.Combine(sources, "first"), parts);
        await SyntheticRecording.WriteAsync(Path.Combine(sources, "second"), parts);
    }

    internal static CancellationTokenSource CreateDeadline()
    {
        CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(60));

        return deadline;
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

/// <summary>
///  Owns a real worker executable and always kills it during failed-test cleanup.
/// </summary>
internal sealed class EvaluationWorkerProcess(Process process, string pipeName) : IAsyncDisposable
{
    private JsonLineRpcConnection? _rpc;

    internal static EvaluationWorkerProcess Start(
        EvaluationPaths paths, string recordingsRoot, string labelsRoot, bool autostart = false,
        bool exitWhenIdle = false, int chunkDelayMilliseconds = 0, int chunkParts = 1, int? parentPid = null)
    {
        string executable = Path.Combine(AppContext.BaseDirectory, "Sensored.exe");
        Assert.True(File.Exists(executable), $"Worker executable missing: {executable}");
        string pipe = $"Sensored.Tests.Evaluation.{Guid.NewGuid():N}";
        ProcessStartInfo start = new(executable) { UseShellExecute = false, CreateNoWindow = true };
        foreach (string argument in new[]
        {
            EvaluationWorkerOptions.Switch,
            "--data-root", paths.DataRoot,
            "--recordings-root", recordingsRoot,
            "--labels-root", labelsRoot,
            "--pipe", pipe,
            "--parent-pid", (parentPid ?? Environment.ProcessId).ToString(CultureInfo.InvariantCulture),
            "--throttle", "100",
            "--priority", "belownormal",
            "--chunk-parts", chunkParts.ToString(CultureInfo.InvariantCulture),
            "--chunk-delay-ms", chunkDelayMilliseconds.ToString(CultureInfo.InvariantCulture)
        })
        {
            start.ArgumentList.Add(argument);
        }

        if (autostart)
        {
            start.ArgumentList.Add("--autostart");
        }

        if (exitWhenIdle)
        {
            start.ArgumentList.Add("--exit-when-idle");
        }

        return new(Process.Start(start)!, pipe);
    }

    internal async Task<JsonLineRpcConnection> ConnectAsync(CancellationToken token)
    {
        NamedPipeClientStream pipe = new(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        try
        {
            Task connected = pipe.ConnectAsync(token);
            Task exited = process.WaitForExitAsync(token);
            if (await Task.WhenAny(connected, exited) == exited && process.HasExited)
            {
                throw new IOException($"Worker exited with code {process.ExitCode} before connecting.");
            }

            await connected;
            _rpc = new(pipe);
            _rpc.StartListening();

            return _rpc;
        }
        catch
        {
            await pipe.DisposeAsync();
            throw;
        }
    }

    internal async Task<int> WaitForExitAsync(CancellationToken token)
    {
        await process.WaitForExitAsync(token);

        return process.ExitCode;
    }

    internal async Task KillAsync(CancellationToken token)
    {
        if (!process.HasExited)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException) when (process.HasExited)
            {
            }
        }

        await process.WaitForExitAsync(token);
    }

    public async ValueTask DisposeAsync()
    {
        using CancellationTokenSource cleanup = new(TimeSpan.FromSeconds(10));
        try
        {
            await KillAsync(cleanup.Token);
        }
        finally
        {
            process.Dispose();
            if (_rpc is not null)
            {
                await _rpc.DisposeAsync();
            }
        }
    }
}
