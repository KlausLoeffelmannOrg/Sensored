using System.Globalization;

namespace Sensored;

/// <summary>
///  Parses the dedicated headless worker invocation independently of the WinForms host.
/// </summary>
internal sealed record EvaluationWorkerOptions(
    EvaluationPaths Paths, string RecordingsRoot, string LabelsRoot, string PipeName, int ParentPid,
    int DutyCyclePercent = 25, EvaluationPriority Priority = EvaluationPriority.Idle,
    bool Autostart = false, bool ExitWhenIdle = false, int ChunkParts = 5, int ChunkDelayMilliseconds = 0)
{
    internal const string Switch = "--evaluation-worker";

    internal static bool TryParse(string[] args, out EvaluationWorkerOptions? options)
    {
        options = null;
        if (!args.Contains(Switch, StringComparer.Ordinal))
        {
            return false;
        }

        try
        {
            options = Parse(args);
        }
        catch (ArgumentException)
        {
            // A malformed worker invocation must never fall through to the WinForms host.
        }

        return true;
    }

    internal static EvaluationWorkerOptions Parse(string[] args)
    {
        if (args.Length == 0 || args[0] != Switch)
        {
            throw new ArgumentException("Expected --evaluation-worker as the first argument.", nameof(args));
        }

        Dictionary<string, string> values = new(StringComparer.Ordinal);
        for (int index = 1; index < args.Length; index++)
        {
            string key = args[index];
            string value = key switch
            {
                "--autostart" or "--exit-when-idle" => "true",
                "--data-root" or "--recordings-root" or "--labels-root" or "--pipe"
                    or "--parent-pid" or "--throttle" or "--priority" or "--chunk-parts" or "--chunk-delay-ms"
                    when index + 1 < args.Length => args[++index],
                _ => throw new ArgumentException($"Unknown or incomplete worker option: {key}.", nameof(args))
            };
            if (string.IsNullOrWhiteSpace(value) || value.StartsWith("--", StringComparison.Ordinal)
                || !values.TryAdd(key, value))
            {
                throw new ArgumentException($"Invalid or repeated worker option: {key}.", nameof(args));
            }
        }

        string priority = values.GetValueOrDefault("--priority", "idle");
        string pipe = Required("--pipe");
        if (pipe.Contains('\\') || pipe.Contains('/') || pipe.Contains('\0'))
        {
            throw new ArgumentException("The pipe argument must be a local pipe name.", nameof(args));
        }

        return new(
            Paths: new(Required("--data-root")),
            RecordingsRoot: Path.GetFullPath(Required("--recordings-root")),
            LabelsRoot: Path.GetFullPath(Required("--labels-root")),
            PipeName: pipe,
            ParentPid: ReadNumber("--parent-pid", 1, int.MaxValue),
            DutyCyclePercent: ReadNumber("--throttle", 5, 100, fallback: 25),
            Priority: priority switch
            {
                "idle" => EvaluationPriority.Idle,
                "belownormal" => EvaluationPriority.BelowNormal,
                _ => throw new ArgumentException("Invalid worker priority.", nameof(args))
            },
            Autostart: values.ContainsKey("--autostart"),
            ExitWhenIdle: values.ContainsKey("--exit-when-idle"),
            ChunkParts: ReadNumber("--chunk-parts", 1, int.MaxValue, fallback: 5),
            ChunkDelayMilliseconds: ReadNumber("--chunk-delay-ms", 0, int.MaxValue, fallback: 0));

        string Required(string key)
            => values.GetValueOrDefault(key) ?? throw new ArgumentException($"Missing worker option: {key}.", nameof(args));

        int ReadNumber(string key, int minimum, int maximum, int? fallback = null)
        {
            if (fallback is { } defaultValue && !values.ContainsKey(key))
            {
                return defaultValue;
            }

            if (!int.TryParse(Required(key), NumberStyles.None, CultureInfo.InvariantCulture, out int value)
                || value < minimum || value > maximum)
            {
                throw new ArgumentException($"Worker option out of range: {key}.", nameof(args));
            }

            return value;
        }
    }
}
