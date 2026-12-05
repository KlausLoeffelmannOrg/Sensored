using WarpToolkit.Sensors;

namespace Sensored;

internal sealed record RoadReplayDetection(RoadCondition Condition, int Detections, int StableDetections);

/// <summary>
///  Counts condition runs on recorded inputs without asking questions or inferring truth labels.
/// </summary>
internal sealed class RoadReplayEvaluator
{
    private readonly RoadLearningSession _session = new("recorded");
    private readonly Dictionary<RoadCondition, RoadReplayDetection> _detections = [];
    private DateTimeOffset? _lastReview;
    private DateTimeOffset _runStart;
    private RoadCondition? _condition;
    private bool _detected;
    private bool _stable;

    internal int EvaluatedSeconds { get; private set; }

    internal RoadReplayDetection[] GetDetections()
        => [.. _detections.Values.OrderBy(static evidence => evidence.Condition)];

    internal void Observe(SensorEnvelope input)
    {
        if (input.Kind == SensorDataKind.Gap)
        {
            _session.BreakContinuity("Recorded data gap.");
            _condition = null;
        }
        else if (input.Kind == SensorDataKind.SourceTransition)
        {
            string? sourceId = input.SourceTransition?.SourceId ?? input.SourceId;
            if (sourceId is null)
            {
                _session.BreakContinuity("Recorded source transition.");
                _condition = null;
            }
            else if (_session.BreakSourceContinuity(sourceId, "Recorded source transition."))
            {
                _condition = null;
            }
        }
        else if (RoadLearningSampleFactory.FromInput(input, epoch: 0, estimate: null) is { } sample)
        {
            _session.Observe(sample);
        }

        DateTimeOffset now = input.ArrivalTimestamp;
        if (now == default || now - _lastReview < TimeSpan.FromSeconds(1))
        {
            return;
        }

        if (now - _lastReview > TimeSpan.FromSeconds(2))
        {
            _condition = null;
        }

        _lastReview = now;
        EvaluatedSeconds++;
        RoadCondition? condition = _session.Peek(now)?.Condition;
        if (condition is null || condition != _condition)
        {
            _condition = condition;
            _runStart = now;
            _detected = false;
            _stable = false;
            return;
        }

        double seconds = (now - _runStart).TotalSeconds;
        bool newDetection = !_detected && seconds >= 2;
        bool newStableDetection = !_stable && seconds >= 5;
        if (newDetection || newStableDetection)
        {
            RoadReplayDetection evidence = _detections.GetValueOrDefault(condition.Value)
                ?? new(condition.Value, Detections: 0, StableDetections: 0);
            _detections[condition.Value] = evidence with
            {
                Detections = evidence.Detections + (newDetection ? 1 : 0),
                StableDetections = evidence.StableDetections + (newStableDetection ? 1 : 0)
            };
            _detected |= newDetection;
            _stable |= newStableDetection;
        }
    }
}
