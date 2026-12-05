using System.Text.Json.Serialization;

namespace Sensored;

internal sealed record RoadConditionEvidence(
    RoadCondition Condition, int Detections, int StableDetections, int Recordings, int Confirmed, int Rejected);

/// <summary>
///  Calibrates road rule scores with weak replay evidence and stronger quiz labels.
/// </summary>
internal sealed record RoadLearnedModel(
    string ModelVersion, double EvaluatedSeconds, RoadConditionEvidence[] Conditions)
{
    [JsonIgnore]
    internal int Generation { get; init; }

    [JsonIgnore]
    internal int EvaluatedRecordings { get; init; }

    internal int Calibrate(RoadCondition condition, int ruleConfidence)
    {
        RoadConditionEvidence? evidence = Find(condition);
        if (evidence is null)
        {
            return ruleConfidence;
        }

        double labels = (double)evidence.Confirmed + evidence.Rejected;
        double replay = Math.Min(evidence.Detections, 200) * 0.1;
        double reliability = (evidence.Confirmed + 0.1 * Math.Min(evidence.StableDetections, 200) + 1)
            / (labels + replay + 2);
        double weight = (labels + replay) / (labels + replay + 10);
        double confidence = (1 - weight) * ruleConfidence + weight * reliability * 100;

        return Math.Clamp((int)Math.Round(confidence), 1, 99);
    }

    internal TimeSpan CandidateHold(RoadCondition condition)
    {
        RoadConditionEvidence? evidence = Find(condition);
        double labels = evidence is null ? 0 : (double)evidence.Confirmed + evidence.Rejected;

        return TimeSpan.FromSeconds(labels >= 10 && evidence!.Rejected / labels >= 0.5 ? 4 : 2);
    }

    private RoadConditionEvidence? Find(RoadCondition condition)
        => Array.Find(Conditions, item => item.Condition == condition);
}
