namespace Sensored;

/// <summary>
///  Builds status from the durable files without contacting a worker.
/// </summary>
internal static class EvaluationSnapshots
{
    internal static EvaluationStatus ReadStopped(
        EvaluationPaths paths, int dutyCyclePercent = 25, EvaluationPriority priority = EvaluationPriority.Idle)
    {
        EvaluationStatus status = AtomicFile.TryRead<EvaluationStatus>(paths.Status)
            ?? new(
                EvaluationState.NotRunning, EvaluationPauseReason.None, null, 0, 0, null,
                0, 0, 0, 0, 0, 0, 0, dutyCyclePercent, priority, 0, null, null, null, 0,
                0, 0, null, 0, null, DateTimeOffset.UtcNow);
        status = status with
        {
            State = EvaluationState.NotRunning,
            PauseReason = EvaluationPauseReason.None,
            CurrentRecording = null,
            CurrentChunk = 0,
            CurrentChunkCount = 0,
            CurrentPart = null
        };
        status = WithLedger(status, EvaluationLedger.Load(paths).Entries);

        return WithModel(status, LearnedModelStore.TryLoad(paths.Model));
    }

    internal static EvaluationStatus WithLedger(
        EvaluationStatus status, IReadOnlyCollection<EvaluationLedgerEntry> entries, long? currentBytes = null)
    {
        long processed = 0;
        long total = 0;
        int completed = 0;
        int pending = 0;
        int failed = 0;
        int incomplete = 0;
        foreach (EvaluationLedgerEntry entry in entries)
        {
            switch (entry.State)
            {
                case EvaluationRecordingState.Completed:
                    completed++;
                    break;

                case EvaluationRecordingState.Failed:
                    failed++;
                    break;

                case EvaluationRecordingState.Incomplete:
                    incomplete++;
                    break;

                default:
                    pending++;
                    break;
            }

            if (entry.State != EvaluationRecordingState.Incomplete)
            {
                total += entry.Bytes;
                processed += entry.State == EvaluationRecordingState.Completed ? entry.Bytes
                    : entry.Name == status.CurrentRecording && currentBytes is { } bytes ? Math.Min(entry.Bytes, bytes)
                    : entry.ChunkCount == 0 ? 0
                    : (long)(entry.Bytes * ((double)entry.ChunksDone / entry.ChunkCount));
            }
        }

        return status with
        {
            RecordingsTotal = entries.Count,
            RecordingsCompleted = completed,
            RecordingsPending = pending,
            RecordingsFailed = failed,
            RecordingsIncomplete = incomplete,
            BytesProcessed = processed,
            BytesTotal = total
        };
    }

    internal static EvaluationStatus WithModel(EvaluationStatus status, LearnedModel? model)
        => status with
        {
            ModelGeneration = model?.Generation ?? 0,
            ModelPublishedAt = model?.CreatedAt,
            GravityHoldSecondsBaseline = GravityDriftModel.HoldSeconds(GravityDriftModel.BaselineRateError),
            GravityHoldSecondsLearned = model?.Gravity.LearnedHoldSeconds,
            GravityClosureLegs = model?.Gravity.ClosureLegs ?? 0,
            RoadDetections = model?.Road.Conditions.Sum(static item => item.Detections) ?? 0,
            RoadLabeledAnswers = model?.Road.Conditions.Sum(static item => item.Confirmed + item.Rejected) ?? 0
        };
}
