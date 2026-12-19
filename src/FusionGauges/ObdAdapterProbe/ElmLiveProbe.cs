using System.Diagnostics;
using WarpToolkit.Windows.Bluetooth;

namespace ObdAdapterProbe;

internal sealed record ElmLiveAssessment(
    string Device,
    bool VehicleTelemetryVerified,
    ObdLinkConnectionSnapshot Snapshot);

internal static class ElmLiveProbe
{
    internal static async Task<ElmLiveAssessment> RunAsync(
        BluetoothDeviceInfo? device,
        bool speedOnly,
        TimeSpan duration,
        TextWriter log,
        CancellationToken cancellationToken)
    {
        await using ObdLinkConnection connection = new(
            speedOnly: speedOnly,
            searchDuration: TimeSpan.FromSeconds(30));
        connection.RawTrafficReceived += entry => log.WriteLine($"{entry.Direction}: {entry.Message}");
        string? lastStatus = null;
        connection.Changed += snapshot =>
        {
            if (snapshot.Status != Interlocked.Exchange(ref lastStatus, snapshot.Status))
            {
                log.WriteLine($"Status: {snapshot.Status}");
            }
        };
        connection.Start(ObdAdapterKind.Elm327, device);
        long started = Stopwatch.GetTimestamp();
        TimeSpan deadline = duration + TimeSpan.FromSeconds(30);

        while (Stopwatch.GetElapsedTime(started) < deadline)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (connection.Fault is { } fault)
            {
                throw new BluetoothException("ELM327 assessment failed.", fault);
            }

            ObdLinkConnectionSnapshot snapshot = connection.Latest;
            if (snapshot.Connected
                && snapshot.Readings.Speed.Status == ObdReadingStatus.Valid
                && snapshot.Statistics is { Samples: >= 5 } statistics
                && statistics.Elapsed >= duration
                && (speedOnly || HasCompleteTelemetry(snapshot.Readings)))
            {
                return new(device?.Name ?? connection.Latest.DeviceName ?? "OBDII", true, snapshot);
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
        }

        throw new TimeoutException(
            $"ELM327 telemetry was not verified within {deadline.TotalSeconds:F0} seconds. {connection.Latest.Status}");
    }

    internal static bool HasCompleteTelemetry(ObdReadings readings)
    {
        ObdMetric[] metrics =
        [
            readings.Speed,
            readings.Rpm,
            readings.CommandedThrottle,
            readings.CoolantTemperature,
            readings.FuelLevel,
            readings.Voltage,
            readings.AmbientTemperature,
            readings.ActualThrottle,
            readings.EngineLoad,
            readings.Battery
        ];

        return metrics.All(metric => metric.Status != ObdReadingStatus.Pending);
    }
}
