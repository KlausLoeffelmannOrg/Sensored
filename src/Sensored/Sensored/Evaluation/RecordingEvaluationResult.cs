namespace Sensored;

/// <summary>
///  Deterministic evidence from one recording, without processing timestamps.
/// </summary>
internal sealed record RecordingEvaluationResult(
    EvaluationResultIdentity Identity, double DataSeconds, GravityClosure[] Closures,
    int RoadEvaluatedSeconds, RoadReplayDetection[] RoadDetections)
{
    internal static RecordingEvaluationResult? TryLoad(string path)
        => AtomicFile.TryRead<RecordingEvaluationResult>(path, static result => result.IsValid());

    internal bool IsValid()
        => Identity?.IsValid() == true
            && double.IsFinite(DataSeconds)
            && DataSeconds >= 0
            && Closures is not null
            && Closures.All(static closure => closure is not null
                && closure.DurationSeconds is >= GravityDriftModel.MinimumLegSeconds and <= GravityDriftModel.MaximumLegSeconds
                && closure.AngleDegrees is >= 0 and <= 180
                && double.IsFinite(closure.RotationRadians)
                && closure.RotationRadians >= 0)
            && RoadEvaluatedSeconds >= 0
            && RoadDetections is not null
            && RoadDetections.All(static evidence => evidence is not null
                && Enum.IsDefined(evidence.Condition)
                && evidence.StableDetections >= 0
                && evidence.StableDetections <= evidence.Detections);
}
