using System.Text.Json;
using WarpToolkit.Sensors;

namespace Sensored;

internal sealed record RecordingEvaluationOptions(EvaluationPaths Paths, TimeSpan ChunkDelay = default);

internal sealed record EvaluationChunkProgress(
    int ChunksDone, int ChunkCount, string? Part, long BytesProcessed, DateTimeOffset? CheckpointAt = null);

internal sealed record RecordingEvaluationOutcome(RecordingEvaluationResult? Result, string? Error);

/// <summary>
///  Evaluates raw parts in checkpointed chunks. Even uninterrupted runs reload each checkpoint.
/// </summary>
internal static class RecordingEvaluator
{
    internal static async Task<RecordingEvaluationOutcome> RunAsync(
        EvaluationLedgerEntry entry,
        RecordingEvaluationOptions options,
        EvaluationThrottle throttle,
        Func<EvaluationChunkProgress, Task> progress,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        EvaluationRecording recording = EvaluationRecordingCatalog.ScanFolder(entry.FolderPath);
        if (recording.Fingerprint is not { } fingerprint || fingerprint != entry.Fingerprint)
        {
            return new(null, "Recording changed or is no longer finalized.");
        }

        EvaluationResultIdentity identity = new(
            entry.Name, entry.FolderPath, fingerprint, entry.EvaluatorVersion, entry.ChunkParts,
            entry.PartCount, entry.Bytes);
        string checkpointPath = options.Paths.Checkpoint(entry.Name);
        EvaluationCheckpoint? checkpoint = AtomicFile.TryRead<EvaluationCheckpoint>(
            checkpointPath, candidate => candidate.Matches(identity, entry.ChunkCount));
        if (checkpoint is null)
        {
            options.Paths.DeleteCheckpoint(entry.Name);
        }

        RecordingEvaluationResult result = checkpoint?.Partial ?? new(identity, 0, [], 0, []);
        int firstChunk = checkpoint?.NextChunk ?? 0;
        long finishedBytes = firstChunk == entry.ChunkCount ? entry.Bytes
            : recording.Parts.Take(firstChunk * entry.ChunkParts).Sum(static path => new FileInfo(path).Length);

        for (int chunk = firstChunk; chunk < entry.ChunkCount; chunk++)
        {
            int start = chunk * entry.ChunkParts;
            int count = Math.Min(entry.ChunkParts, recording.Parts.Length - start);
            GravityHoldTracker gravity = new(
                rateErrorRadiansPerSecond: 0, maximumTiltErrorDegrees: double.PositiveInfinity, recordedSources: true);
            gravity.ImportCarry(checkpoint?.Carry);
            RoadReplayEvaluator road = new();
            List<GravityClosure> closures = [.. result.Closures];
            DateTimeOffset? firstTime = null;
            DateTimeOffset? lastTime = null;
            for (int index = start; index < start + count; index++)
            {
                string path = recording.Parts[index];
                string part = Path.GetFileName(path);
                try
                {
                    await throttle.StartSliceAsync(cancellationToken).ConfigureAwait(false);
                    await progress(new(chunk, entry.ChunkCount, part, finishedBytes)).ConfigureAwait(false);
                    int rows = 0;
                    await foreach (SensorEnvelopeRow row in SensorRecordingReader
                        .ReadPartAsync(path, cancellationToken).ConfigureAwait(false))
                    {
                        SensorEnvelope input = row.Envelope;
                        if (!Enum.IsDefined(input.Kind) || input.ArrivalTimestamp == default)
                        {
                            throw new InvalidDataException("A recording row is missing its kind or arrival time.");
                        }

                        firstTime ??= input.ArrivalTimestamp;
                        lastTime = lastTime is { } time && time > input.ArrivalTimestamp ? time : input.ArrivalTimestamp;
                        gravity.Observe(input);
                        if (gravity.Closure is { } closure)
                        {
                            closures.Add(closure);
                        }

                        road.Observe(input);
                        if (++rows % 2048 == 0)
                        {
                            await throttle.YieldAsync(cancellationToken).ConfigureAwait(false);
                            await progress(new(chunk, entry.ChunkCount, part, finishedBytes)).ConfigureAwait(false);
                        }
                    }

                    if (rows == 0)
                    {
                        throw new InvalidDataException("Recording part contains no rows.");
                    }

                    await throttle.YieldAsync(cancellationToken).ConfigureAwait(false);
                    finishedBytes += new FileInfo(path).Length;
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                    or InvalidDataException or FormatException or JsonException or ArgumentException or IndexOutOfRangeException)
                {
                    return new(null, $"{part}: {exception.Message}");
                }
            }

            double seconds = (lastTime - firstTime)?.TotalSeconds ?? 0;
            result = new(
                identity, result.DataSeconds + seconds, [.. closures],
                result.RoadEvaluatedSeconds + road.EvaluatedSeconds,
                MergeDetections(result.RoadDetections, road.GetDetections()));
            EvaluationCheckpoint written = new(
                EvaluationCheckpoint.CurrentVersion, fingerprint, entry.EvaluatorVersion, entry.ChunkParts,
                chunk + 1, gravity.ExportCarry(), result);
            cancellationToken.ThrowIfCancellationRequested();
            AtomicFile.Write(checkpointPath, written);
            checkpoint = AtomicFile.TryRead<EvaluationCheckpoint>(
                checkpointPath, candidate => candidate.NextChunk == written.NextChunk && candidate.Matches(identity, entry.ChunkCount))
                ?? throw new InvalidDataException($"Unable to reload evaluation checkpoint for {entry.Name}.");
            result = checkpoint.Partial;
            await progress(new(chunk + 1, entry.ChunkCount, null, finishedBytes, DateTimeOffset.UtcNow)).ConfigureAwait(false);
            if (options.ChunkDelay > TimeSpan.Zero)
            {
                await Task.Delay(options.ChunkDelay, cancellationToken).ConfigureAwait(false);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (EvaluationRecordingCatalog.ScanFolder(entry.FolderPath).Fingerprint != fingerprint)
        {
            return new(null, "Recording changed while evaluating.");
        }

        AtomicFile.Write(options.Paths.Result(entry.Name), result);

        return new(result, null);
    }

    private static RoadReplayDetection[] MergeDetections(
        RoadReplayDetection[] previous, RoadReplayDetection[] current)
        =>
        [
            .. previous.Concat(current)
                .GroupBy(static evidence => evidence.Condition)
                .OrderBy(static group => group.Key)
                .Select(static group => new RoadReplayDetection(
                    group.Key, group.Sum(static evidence => evidence.Detections),
                    group.Sum(static evidence => evidence.StableDetections)))
        ];
}
