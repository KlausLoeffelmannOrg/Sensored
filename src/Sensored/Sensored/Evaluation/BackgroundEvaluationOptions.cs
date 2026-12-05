namespace Sensored;

/// <summary>
///  Stores evaluation scheduling, process resources and application of learned evidence.
/// </summary>
internal sealed record BackgroundEvaluationOptions
{
    internal bool Automatic { get; init; }
    internal bool RequireAcPower { get; init; } = true;
    internal int IdleMinutes { get; init; } = 5;
    internal int ThrottlePercent { get; init; } = 25;
    internal EvaluationPriority Priority { get; init; } = EvaluationPriority.Idle;
    internal bool ApplyLearnedModel { get; init; } = true;
}
