using System.Diagnostics;
using WarpToolkit.Windows.Bluetooth;

namespace ObdAdapterProbe;

internal sealed record BlueDriverSessionAssessment(
    string Device,
    TimeSpan Duration,
    int Connects,
    int Disconnects,
    long ValidSpeedSamples,
    string[] Faults,
    ObdLinkConnectionSnapshot Snapshot);

/// <summary>
///  Runs the production <see cref="ObdLinkConnection"/> against a BlueDriver for a fixed time and
///  records connection transitions, faults and raw traffic with timestamps relative to the start.
/// </summary>
internal static class BlueDriverSessionProbe
{
    internal static async Task<BlueDriverSessionAssessment> RunAsync(
        BluetoothDeviceInfo device,
        TimeSpan duration,
        TextWriter log,
        bool allowMultiPid,
        CancellationToken cancellationToken)
    {
        long started = Stopwatch.GetTimestamp();
        Lock gate = new();
        int connects = 0;
        int disconnects = 0;
        long validSpeed = 0;
        bool connected = false;
        string? lastStatus = null;
        List<string> faults = [];

        string Stamp()
            => $"{Stopwatch.GetElapsedTime(started).TotalSeconds,8:0.000}s";

        TextWriterTraceListener listener = new(log) { Name = "BlueDriverSessionProbe" };
        Trace.Listeners.Add(listener);
        Trace.AutoFlush = true;

        try
        {
            await using ObdLinkConnection connection = new(searchDuration: TimeSpan.FromMinutes(2))
            {
                AllowBlueDriverMultiPid = allowMultiPid
            };
            connection.RawTrafficReceived += entry =>
                log.WriteLine($"{Stamp()} {entry.Direction}: {entry.Message}");
            connection.SpeedReceived += metric =>
            {
                if (metric.Status == ObdReadingStatus.Valid)
                {
                    Interlocked.Increment(ref validSpeed);
                }
            };
            connection.Changed += snapshot =>
            {
                lock (gate)
                {
                    if (snapshot.Connected != connected)
                    {
                        connected = snapshot.Connected;
                        connects += connected ? 1 : 0;
                        disconnects += connected ? 0 : 1;
                        log.WriteLine($"{Stamp()} STATE: {(connected ? "CONNECTED" : "DISCONNECTED")}");
                    }

                    if (snapshot.Status != lastStatus)
                    {
                        lastStatus = snapshot.Status;
                        log.WriteLine($"{Stamp()} STATUS: {snapshot.Status}");
                        if (snapshot.Status.Contains("unavailable", StringComparison.OrdinalIgnoreCase))
                        {
                            faults.Add($"{Stamp()} {snapshot.Status}");
                        }
                    }
                }
            };

            connection.Start(ObdAdapterKind.BlueDriver, device);

            try
            {
                await Task.Delay(duration, cancellationToken);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
            }

            lock (gate)
            {
                return new(
                    Device: device.Name,
                    Duration: Stopwatch.GetElapsedTime(started),
                    Connects: connects,
                    Disconnects: disconnects,
                    ValidSpeedSamples: Interlocked.Read(ref validSpeed),
                    Faults: [.. faults],
                    Snapshot: connection.Latest);
            }
        }
        finally
        {
            Trace.Listeners.Remove(listener);
            listener.Flush();
        }
    }
}
