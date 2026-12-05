using System.Security.Cryptography;
using System.Text.Json;

namespace Sensored;

/// <summary>
///  Loads only well-formed models with recognized semantics and intact content.
/// </summary>
internal static class LearnedModelStore
{
    internal static LearnedModel? TryLoad(string path)
    {
        LearnedModel? model = AtomicFile.TryRead<LearnedModel>(path, IsValid);

        return model is null
            ? null
            : model with
            {
                Road = model.Road with { Generation = model.Generation, EvaluatedRecordings = model.Evidence.Recordings }
            };
    }

    internal static string ComputeHash(LearnedGravityModel gravity, RoadLearnedModel road, LearnedModelEvidence evidence)
        => Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new { Gravity = gravity, Road = road, Evidence = evidence }, AtomicFile.JsonOptions)));

    private static bool IsValid(LearnedModel model)
    {
        if (model.Schema != LearnedModel.SchemaName || model.Version != LearnedModel.CurrentVersion
            || model.Generation <= 0 || model.CreatedAt == default
            || model.EvaluatorVersion != EvaluationLedger.EvaluatorVersion
            || model.ContentHash is not { Length: 64 }
            || model.Evidence is not { Recordings: >= 0 } evidence
            || !NonNegative(evidence.DataSeconds)
            || model.Gravity is not { } gravity
            || gravity.Recordings < 0 || gravity.Recordings > evidence.Recordings
            || gravity.ClosureLegs < 0 || string.IsNullOrWhiteSpace(gravity.Reason)
            || !NonNegative(gravity.Quantile95RadiansPerSecond)
            || gravity.BaselineRateErrorRadiansPerSecond != GravityDriftModel.BaselineRateError
            || gravity.RateErrorRadiansPerSecond is < GravityDriftModel.MinimumRateError or > GravityDriftModel.BaselineRateError
            || !double.IsFinite(gravity.RateErrorRadiansPerSecond)
            || gravity.BaselineHoldSeconds != GravityDriftModel.HoldSeconds(GravityDriftModel.BaselineRateError)
            || gravity.LearnedHoldSeconds != GravityDriftModel.HoldSeconds(gravity.RateErrorRadiansPerSecond)
            || gravity.Applicable != (gravity.RateErrorRadiansPerSecond < GravityDriftModel.BaselineRateError)
            || (gravity.Applicable && (gravity.Recordings < 2 || gravity.ClosureLegs < 20))
            || model.Road is not { } road || road.ModelVersion != RoadLearningSession.ModelVersion
            || !NonNegative(road.EvaluatedSeconds) || road.Conditions is null
            || road.Conditions.Length > Enum.GetValues<RoadCondition>().Length
            || road.Conditions.Any(item => item is null || !Enum.IsDefined(item.Condition)
                || item.Recordings < 0 || item.Recordings > evidence.Recordings
                || item.StableDetections < 0 || item.StableDetections > item.Detections
                || item.Confirmed < 0 || item.Rejected < 0)
            || road.Conditions.Select(static item => item.Condition).Distinct().Count() != road.Conditions.Length)
        {
            return false;
        }

        return string.Equals(model.ContentHash, ComputeHash(gravity, road, evidence), StringComparison.OrdinalIgnoreCase);
    }

    private static bool NonNegative(double value)
        => double.IsFinite(value) && value >= 0;
}
