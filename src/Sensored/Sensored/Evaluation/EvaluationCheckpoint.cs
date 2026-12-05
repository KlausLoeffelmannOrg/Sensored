using WarpToolkit.Sensors.Fusion.Internal;

namespace Sensored;

/// <summary>
///  Stores only the evidence and carry from fully committed chunks.
/// </summary>
internal sealed record EvaluationCheckpoint(
    int Version, string Fingerprint, string EvaluatorVersion, int ChunkParts, int NextChunk,
    GravityHoldCarry? Carry, RecordingEvaluationResult Partial)
{
    internal const int CurrentVersion = 1;

    internal bool Matches(EvaluationResultIdentity identity, int chunkCount)
        => Version == CurrentVersion
            && Fingerprint == identity.Fingerprint
            && EvaluatorVersion == identity.EvaluatorVersion
            && ChunkParts == identity.ChunkParts
            && NextChunk > 0
            && NextChunk <= chunkCount
            && Partial?.IsValid() == true
            && Partial.Identity == identity
            && (Carry is null
                || (Carry.Gravity.IsFinite() && Carry.Gravity.Magnitude > 0
                    && Carry.Bias.IsFinite() && double.IsFinite(Carry.ErrorDegrees) && Carry.ErrorDegrees >= 1
                    && double.IsFinite(Carry.RotationRadians) && Carry.RotationRadians >= 0
                    && Carry.LastTick >= Carry.LastAnchorTick && Carry.LastAnchorTick == Carry.AnchoredAt));
}
