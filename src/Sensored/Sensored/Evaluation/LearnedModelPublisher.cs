using System.Text.Json;

namespace Sensored;

/// <summary>
///  Publishes a new generation only when evaluation evidence or labels change.
/// </summary>
internal static class LearnedModelPublisher
{
    internal static LearnedModel? PublishIfChanged(EvaluationPaths paths, string labelsRoot)
    {
        RecordingEvaluationResult[] results = Directory.Exists(paths.Results)
            ?
            [
                .. Directory.EnumerateFiles(paths.Results, "*.json")
                    .Order(StringComparer.Ordinal)
                    .Select(RecordingEvaluationResult.TryLoad)
                    .OfType<RecordingEvaluationResult>()
                    .Where(static result => result.Identity.EvaluatorVersion == EvaluationLedger.EvaluatorVersion)
            ]
            : [];
        Dictionary<RoadCondition, RoadConditionEvidence> conditions = ReadLabels(labelsRoot);
        LearnedModel? previous = LearnedModelStore.TryLoad(paths.Model);
        if (results.Length == 0 && conditions.Count == 0 && previous is null)
        {
            return null;
        }

        LearnedGravityModel gravity = GravityDriftModel.Aggregate(
            results.SelectMany(static result => result.Closures),
            results.Count(static result => result.Closures.Length > 0));
        foreach (RecordingEvaluationResult result in results)
        {
            foreach (RoadReplayDetection detection in result.RoadDetections)
            {
                RoadConditionEvidence evidence = GetCondition(conditions, detection.Condition);
                conditions[detection.Condition] = evidence with
                {
                    Detections = evidence.Detections + detection.Detections,
                    StableDetections = evidence.StableDetections + detection.StableDetections,
                    Recordings = evidence.Recordings + 1
                };
            }
        }

        RoadLearnedModel road = new(
            RoadLearningSession.ModelVersion,
            results.Sum(static result => (double)result.RoadEvaluatedSeconds),
            [.. conditions.Values.OrderBy(static evidence => evidence.Condition)]);
        LearnedModelEvidence evidenceSummary = new(results.Length, results.Sum(static result => result.DataSeconds));
        string hash = LearnedModelStore.ComputeHash(gravity, road, evidenceSummary);
        if (string.Equals(previous?.ContentHash, hash, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        int generation = checked((previous?.Generation ?? 0) + 1);
        LearnedModel model = new(
            LearnedModel.SchemaName, LearnedModel.CurrentVersion, generation, DateTimeOffset.UtcNow,
            EvaluationLedger.EvaluatorVersion, hash, evidenceSummary, gravity, road with { Generation = generation });
        AtomicFile.Write(paths.Model, model);

        return model;
    }

    private static Dictionary<RoadCondition, RoadConditionEvidence> ReadLabels(string root)
    {
        Dictionary<RoadCondition, RoadConditionEvidence> labels = [];
        if (!Directory.Exists(root))
        {
            return labels;
        }

        foreach (string path in Directory.EnumerateFiles(root, "*.json", SearchOption.AllDirectories))
        {
            if (string.Equals(Path.GetFileName(path), "readiness-state.json", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                using JsonDocument document = JsonDocument.Parse(stream);
                JsonElement answer = document.RootElement;
                JsonElement question = answer.GetProperty("Question");
                if (answer.GetProperty("Version").GetInt32() != 1
                    || (answer.TryGetProperty("Retracted", out JsonElement retracted) && retracted.GetBoolean())
                    || question.GetProperty("ModelVersion").GetString() != RoadLearningSession.ModelVersion
                    || !Enum.TryParse(question.GetProperty("Condition").GetString(), out RoadCondition condition)
                    || !Enum.IsDefined(condition))
                {
                    continue;
                }

                int level = answer.GetProperty("SelectedLevel").GetInt32();
                RoadConditionEvidence evidence = GetCondition(labels, condition);
                if (level is >= 0 and <= 5)
                {
                    labels[condition] = level == 0
                        ? evidence with { Rejected = evidence.Rejected + 1 }
                        : evidence with { Confirmed = evidence.Confirmed + 1 };
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                or JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
            {
                // Individual unreadable or concurrently replaced quiz answers cannot block publication.
            }
        }

        return labels;
    }

    private static RoadConditionEvidence GetCondition(
        Dictionary<RoadCondition, RoadConditionEvidence> conditions, RoadCondition condition)
        => conditions.GetValueOrDefault(condition) ?? new(condition, 0, 0, 0, 0, 0);
}
