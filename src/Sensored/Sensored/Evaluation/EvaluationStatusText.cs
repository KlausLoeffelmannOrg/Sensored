using System.Globalization;
using System.Text;

namespace Sensored;

/// <summary>
///  Formats evaluation snapshots for the status strip and status dialog.
/// </summary>
internal static class EvaluationStatusText
{
    internal static string Short(EvaluationStatus status)
        => status.State switch
        {
            EvaluationState.Starting => "Learning starting",
            EvaluationState.Scanning => "Learning scanning",
            EvaluationState.Paused => $"Learning paused ({PauseReason(status.PauseReason)})",
            EvaluationState.Evaluating => Format($"Learning {Percent(status):0}% · {status.RecordingsCompleted}/{status.RecordingsTotal}"),
            EvaluationState.Stopping => "Learning stopping",
            EvaluationState.Faulted => "Learning failed",
            EvaluationState.Idle or EvaluationState.NotRunning when status.ModelGeneration > 0
                && status.RecordingsPending == 0 && status.RecordingsFailed == 0
                => Format($"Learning up to date · gen {status.ModelGeneration}"),
            EvaluationState.Idle or EvaluationState.NotRunning when status.LastError is not null => "Learning failed",
            _ => "Learning off"
        };

    internal static string Tooltip(EvaluationStatus status)
    {
        StringBuilder text = new(Short(status));
        if (status.CurrentRecording is { } recording)
        {
            text.AppendLine().Append(Format($"{recording} · chunk {status.CurrentChunk}/{status.CurrentChunkCount}"));
            if (status.CurrentPart is { } part)
            {
                text.AppendLine().Append(part);
            }
        }

        text.AppendLine().Append(Format($"Throttle: {status.DutyCyclePercent}% · {Priority(status.Priority)} priority"));
        if (status.GravityHoldSecondsBaseline is { } baseline && status.GravityHoldSecondsLearned is { } learned)
        {
            text.AppendLine().Append(Format($"Gravity hold: {baseline:0} s → {learned:0} s (vehicle mount required)"));
        }

        if (status.LastCheckpointAt is { } checkpoint)
        {
            text.AppendLine().Append(Format($"Last checkpoint: {checkpoint.ToLocalTime():g}"));
        }

        if (status.LastError is { Length: > 0 } error)
        {
            text.AppendLine().Append(error);
        }

        return text.ToString();
    }

    internal static string Summary(EvaluationStatus status)
        => string.Join(Environment.NewLine,
            Tooltip(status),
            Format($"{status.RecordingsCompleted} processed · {status.RecordingsPending} to do · {status.RecordingsFailed} failed · {status.RecordingsIncomplete} incomplete"),
            Format($"{status.GravityClosureLegs} stop closures · {status.RoadDetections} road detections · {status.RoadLabeledAnswers} labeled answers"),
            Format($"{status.RecoveredInterruptions} recovered interruptions"));

    private static double Percent(EvaluationStatus status)
        => status.BytesTotal <= 0 ? 0 : Math.Clamp(100d * status.BytesProcessed / status.BytesTotal, 0, 100);

    private static string PauseReason(EvaluationPauseReason reason)
        => reason switch
        {
            EvaluationPauseReason.Driving => "driving",
            EvaluationPauseReason.OnBattery => "on battery",
            _ => "user"
        };

    private static string Priority(EvaluationPriority priority)
        => priority == EvaluationPriority.Idle ? "Idle" : "Below normal";

    private static string Format(FormattableString text)
        => text.ToString(CultureInfo.CurrentCulture);
}
