using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

using WarpToolkit.Sensors;
using WarpToolkit.Windows.System;

namespace ObdAdapterProbe;

/// <summary>
///  Runs serial inventory and bounded receiver diagnostics without logging position or device instance IDs.
/// </summary>
internal static class SerialProbe
{
    internal static async Task<int> RunAsync(string[] args, JsonSerializerOptions jsonOptions)
    {
        if (args is ["list"])
        {
            Console.WriteLine(JsonSerializer.Serialize(SerialPortInventory.GetPresentPorts().Select(port => new
            {
                port.PortName,
                port.BusDescription,
                port.FriendlyName,
                port.Manufacturer,
                port.DriverService,
                port.UsbVendorId,
                port.UsbProductId
            }), jsonOptions));

            return 0;
        }

        if (!TryParse(args, out SerialNmeaGpsSourceOptions? options, out int seconds) || options is null)
        {
            Console.Error.WriteLine("Invalid serial command. See --help.");
            return 2;
        }

        using CancellationTokenSource stop = new(TimeSpan.FromSeconds(seconds + 45));
        ConsoleCancelEventHandler cancel = (_, e) =>
        {
            e.Cancel = true;
            stop.Cancel();
        };
        Console.CancelKeyPress += cancel;
        try
        {
            return await MeasureAsync(options, seconds, jsonOptions, stop.Token);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            Console.Error.WriteLine("Serial GPS probe cancelled or timed out.");
            return 1;
        }
        finally
        {
            Console.CancelKeyPress -= cancel;
        }
    }

    internal static bool TryParse(string[] args, out SerialNmeaGpsSourceOptions? options, out int seconds)
    {
        options = null;
        seconds = 15;
        if (args is not ["gps", string port, ..]
            || !port.StartsWith("COM", StringComparison.OrdinalIgnoreCase)
            || !int.TryParse(port.AsSpan(3), NumberStyles.None, CultureInfo.InvariantCulture, out int number)
            || number < 1)
        {
            return false;
        }

        SerialGnssProfile profile = SerialGnssProfile.Passive;
        int? interval = null;
        ReadOnlySpan<string> rest = args.AsSpan(2);
        if (rest is ["--temporary", string mode, string rate, ..])
        {
            profile = mode switch
            {
                "gps" => SerialGnssProfile.Gps,
                "glonass" => SerialGnssProfile.Glonass,
                "current" => SerialGnssProfile.Current,
                _ => SerialGnssProfile.Passive
            };
            if (profile == SerialGnssProfile.Passive)
                return false;

            if (rate != "auto")
            {
                if (!int.TryParse(rate, NumberStyles.None, CultureInfo.InvariantCulture, out int value)
                    || value is < 100 or > 1000)
                {
                    return false;
                }

                interval = value;
            }

            rest = rest[3..];
        }

        if (rest.Length != 0
            && (rest is not ["--seconds", string duration]
                || !int.TryParse(duration, NumberStyles.None, CultureInfo.InvariantCulture, out seconds)
                || seconds is < 5 or > 120))
        {
            return false;
        }

        options = new()
        {
            PortName = port,
            GnssProfile = profile,
            TargetFixIntervalMilliseconds = interval,
            AllowReceiverCommandsThisSession = profile != SerialGnssProfile.Passive
        };

        return true;
    }

    private static async Task<int> MeasureAsync(
        SerialNmeaGpsSourceOptions options,
        int seconds,
        JsonSerializerOptions jsonOptions,
        CancellationToken cancellationToken)
    {
        await using SerialNmeaGpsSource source = new(options);
        await source.StartAsync(cancellationToken);
        try
        {
            if (source.ActivePort is not { } port)
            {
                Console.Error.WriteLine($"No valid NMEA detected on {options.PortName}. "
                    + (source.Statistics.LastSourceFault?.Message ?? "The port may be missing, busy or silent."));
                return 1;
            }

            GpsReceiverCapabilities capabilities;
            using (CancellationTokenSource poll = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                poll.CancelAfter(TimeSpan.FromSeconds(25));
                if (options.AllowReceiverCommandsThisSession)
                {
                    while (source.FixDiagnostics.ReceiverConfiguration == GpsReceiverConfigurationStatus.Negotiating)
                    {
                        try
                        {
                            await Task.Delay(100, poll.Token);
                        }
                        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                        {
                            Console.Error.WriteLine("Receiver configuration did not complete before the deadline.");
                            return 1;
                        }
                    }

                    if (source.FixDiagnostics.ReceiverConfiguration != GpsReceiverConfigurationStatus.Applied)
                    {
                        Console.Error.WriteLine(source.ReceiverStatus);
                        return 1;
                    }

                    await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken);
                }

                try
                {
                    capabilities = await source.ReadReceiverCapabilitiesAsync(poll.Token);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    capabilities = GpsReceiverCapabilities.Unknown("Capability poll deadline expired.");
                }
            }

            Lock sampleGate = new();
            HashSet<DateTimeOffset> navigation = [];
            HashSet<DateTimeOffset> fixes = [];
            Stopwatch elapsed = Stopwatch.StartNew();
            GpsStreamStatistics before = source.Statistics;
            void OnNavigationEpoch(object? _, DateTimeOffset epoch)
            {
                lock (sampleGate)
                {
                    navigation.Add(epoch);
                }
            }

            void OnFix(object? _, GpsSample sample)
            {
                lock (sampleGate)
                {
                    fixes.Add(sample.PositionSourceTimestamp);
                }
            }

            source.NavigationEpochReceived += OnNavigationEpoch;
            source.FixReady += OnFix;
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(seconds), cancellationToken);
            }
            finally
            {
                source.FixReady -= OnFix;
                source.NavigationEpochReceived -= OnNavigationEpoch;
            }

            lock (sampleGate)
            {
                GpsStreamStatistics after = source.Statistics;
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    Port = port,
                    Capabilities = capabilities,
                    Diagnostics = source.FixDiagnostics,
                    Seconds = elapsed.Elapsed.TotalSeconds,
                    ReceivedFixReports = after.ReceivedFixCount - before.ReceivedFixCount,
                    InvalidFixReports = after.InvalidFixCount - before.InvalidFixCount,
                    NavigationEpochs = navigation.Count,
                    NavigationMeasurementHz = MeasureEpochRate(navigation),
                    ValidFixEpochs = fixes.Count,
                    ValidFixArrivalHz = fixes.Count / elapsed.Elapsed.TotalSeconds,
                    ValidFixMeasurementHz = MeasureEpochRate(fixes)
                }, jsonOptions));
            }
        }
        finally
        {
            await source.StopAsync();
            if (source.ReleaseFault is { } releaseFault)
            {
                Console.Error.WriteLine(releaseFault.Message);
            }
            if (options.AllowReceiverCommandsThisSession)
            {
                Console.Error.WriteLine(source.ReceiverStatus);
            }
        }

        return source.ReleaseFault is null ? 0 : 1;
    }

    private static double? MeasureEpochRate(HashSet<DateTimeOffset> epochs)
        => epochs.Count > 1 ? (epochs.Count - 1) / (epochs.Max() - epochs.Min()).TotalSeconds : null;
}
