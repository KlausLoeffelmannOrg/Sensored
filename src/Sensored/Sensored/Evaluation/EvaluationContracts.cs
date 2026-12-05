namespace Sensored;

internal enum EvaluationState { NotRunning, Starting, Scanning, Evaluating, Paused, Idle, Stopping, Faulted }
internal enum EvaluationPauseReason { None, User, Driving, OnBattery }
internal enum EvaluationPriority { Idle, BelowNormal }
internal enum EvaluationRecordingState { Pending, InProgress, Completed, Failed, Incomplete }

/// <summary>
///  Describes worker progress and the last published learned model.
/// </summary>
internal sealed record EvaluationStatus(
    EvaluationState State, EvaluationPauseReason PauseReason,
    string? CurrentRecording, int CurrentChunk, int CurrentChunkCount, string? CurrentPart,
    int RecordingsTotal, int RecordingsCompleted, int RecordingsPending, int RecordingsFailed, int RecordingsIncomplete,
    long BytesProcessed, long BytesTotal,
    int DutyCyclePercent, EvaluationPriority Priority,
    int ModelGeneration, DateTimeOffset? ModelPublishedAt,
    double? GravityHoldSecondsBaseline, double? GravityHoldSecondsLearned, int GravityClosureLegs,
    int RoadDetections, int RoadLabeledAnswers,
    DateTimeOffset? LastCheckpointAt, int RecoveredInterruptions,
    string? LastError, DateTimeOffset UpdatedAt);

/// <summary>
///  A durable ledger row suitable for display even when the worker is stopped.
/// </summary>
internal sealed record EvaluationRecordingInfo(
    string Name, EvaluationRecordingState State, long Bytes, int ChunksDone, int ChunkCount,
    DateTimeOffset? CompletedAt, string? Error, bool SourceMissing);

/// <summary>
///  A snapshot of the application's automatic evaluation inputs.
/// </summary>
internal sealed record EvaluationHostConditions(
    bool Automatic, bool RequireAcPower, int IdleMinutes,
    bool DrivingOrReplay, bool OnAcPower, DateTimeOffset IdleSince, DateTimeOffset Now);
