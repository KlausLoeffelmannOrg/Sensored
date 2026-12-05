namespace Sensored;

internal sealed record LearnedModelEvidence(int Recordings, double DataSeconds);

/// <summary>
///  Versioned, immutable published evidence for the next live session.
/// </summary>
internal sealed record LearnedModel(
    string Schema, int Version, int Generation, DateTimeOffset CreatedAt, string EvaluatorVersion,
    string ContentHash, LearnedModelEvidence Evidence, LearnedGravityModel Gravity, RoadLearnedModel Road)
{
    internal const string SchemaName = "sensored-learned-model";
    internal const int CurrentVersion = 1;
}
