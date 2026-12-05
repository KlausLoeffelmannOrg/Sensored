namespace Sensored;

/// <summary>
///  Defines the JSON-RPC method names and payload shape shared by both processes.
/// </summary>
internal static class EvaluationRpc
{
    internal const string GetStatus = "getStatus";
    internal const string Start = "start";
    internal const string Pause = "pause";
    internal const string Resume = "resume";
    internal const string Cancel = "cancel";
    internal const string SetThrottle = "setThrottle";
    internal const string Shutdown = "shutdown";
    internal const string Progress = "progress";
    internal const string ModelPublished = "modelPublished";

    internal sealed record StartRequest(bool rescan);
    internal sealed record PauseRequest(EvaluationPauseReason reason);
    internal sealed record ThrottleRequest(int dutyCyclePercent, EvaluationPriority priority);
    internal sealed record ModelNotification(int generation);
}
