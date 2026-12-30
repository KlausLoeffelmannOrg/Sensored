using System.Diagnostics;
using WarpToolkit.Sensors.Fusion;
using WarpToolkit.Windows.Bluetooth;

namespace Sensored;

/// <summary>Contains detached OBD measurements and connection state at a fusion input boundary.</summary>
internal sealed record ObdTelemetrySnapshot(bool Enabled, bool Connected, ObdReadings Readings, string Status)
{
    /// <summary>Gets the selected device's advertised name.</summary>
    public string? DeviceName { get; init; }

    /// <summary>
    ///  Gets the completed vehicle identification attempt, or null while it is pending.
    /// </summary>
    public VehicleIdentification? Vehicle { get; init; }

    /// <summary>Gets the measured valid speed-report cadence, not the polling target.</summary>
    public double Hertz { get; init; }

    /// <summary>Gets whether initial discovery or reconnect to the established adapter is pending.</summary>
    public bool Searching { get; init; }

    /// <summary>Gets whether the selected adapter was established before a temporary outage.</summary>
    public bool HasConnected { get; init; }

    internal long ConnectionGeneration { get; init; }

    internal TimeSpan? ReconnectOutage { get; init; }

    /// <summary>Gets whether the OBD dashboard stays established, independently of fresh telemetry.</summary>
    internal bool ModeEstablished => Enabled && (Connected || HasConnected);

    internal static ObdTelemetrySnapshot Disabled { get; } = new(false, false,
        new(ObdMetric.Pending, ObdMetric.Pending, ObdMetric.Pending, ObdMetric.Pending), "OBD2 off");

    internal VehicleSpeedMeasurement? Speed
        => Enabled && Connected && Readings.Speed is
        { Status: ObdReadingStatus.Valid, Value: { } value, Timestamp: { } time }
            ? new(value / 3.6d, time) : null;
}

/// <summary>Owns bounded selected-adapter discovery, persistent targeted reconnect, and terminal cleanup.</summary>
internal sealed class ObdTelemetrySource : IAsyncDisposable
{
    private readonly ObdLinkConnection _connection;
    private readonly Func<VehicleIdentification, CancellationToken, Task<VehicleIdentification>> _vinDecoder;
    private readonly Action<ObdDiagnosticEntry>? _rawTraffic;
    private readonly CancellationTokenSource _disposed = new();
    private readonly bool _sessionReadsVin;
    private string? _sessionVinKey;
    private VehicleIdentification? _vehicle;
    private int _vehicleRequest;
    private long? _disconnectedAt;
    private ObdTelemetrySnapshot _latest = ObdTelemetrySnapshot.Disabled with { Enabled = true, Status = "OBD2 searching" };

    internal ObdTelemetrySource(IBluetoothDeviceScanner? scanner = null,
        IBluetoothDeviceInspector? inspector = null, IBluetoothTransportFactory? transports = null,
        TimeSpan? searchDuration = null, ObdAdapterKind adapter = ObdAdapterKind.ObdLinkCx,
        Action<ObdDiagnosticEntry>? rawTraffic = null, BluetoothDeviceInfo? selectedDevice = null,
        Func<VehicleIdentification, CancellationToken, Task<VehicleIdentification>>? vinDecoder = null,
        bool allowBlueDriverMultiPid = false)
    {
        _vinDecoder = vinDecoder ?? VinDecoder.DecodeAsync;
        _rawTraffic = rawTraffic;
        transports ??= new BluetoothTransportFactory();
        if (adapter == ObdAdapterKind.BlueDriver)
        {
            // BlueDriver rejects the AT-based transport probe; its session reads the VIN itself.
            _sessionReadsVin = true;
        }
        else
        {
            transports = new VehicleIdentificationTransportFactory(
                inner: transports,
                publish: PublishVehicle,
                traffic: rawTraffic);
        }

        if (rawTraffic is not null)
        {
            transports = new DiagnosticTransportFactory(transports, rawTraffic);
        }

        _connection = new(searchDuration: searchDuration, scanner: scanner, inspector: inspector, transports: transports)
        {
            AllowBlueDriverMultiPid = allowBlueDriverMultiPid
        };
        _connection.RawTrafficReceived += rawTraffic;
        _connection.Changed += OnConnectionChanged;
        _connection.TelemetryReceived += readings =>
        {
            ObserveSessionVin(readings);
            ObdTelemetrySnapshot snapshot = Latest with { Readings = readings, Vehicle = Volatile.Read(ref _vehicle) };
            ReadingChanged?.Invoke(snapshot);
        };
        _connection.Start(adapter, selectedDevice);
    }

    internal ObdTelemetrySnapshot Latest => Volatile.Read(ref _latest);
    internal Exception? Fault => _connection.Fault;
    internal event Action<ObdTelemetrySnapshot>? ReadingChanged;

    private void OnConnectionChanged(ObdLinkConnectionSnapshot snapshot)
    {
        ObserveSessionVin(snapshot.Readings);
        ObdTelemetrySnapshot previous = Latest;
        long generation = previous.ConnectionGeneration;
        TimeSpan? outage = previous.ReconnectOutage;
        if (snapshot.Connected && !previous.Connected)
        {
            generation++;
            outage = _disconnectedAt is { } disconnectedAt
                ? Stopwatch.GetElapsedTime(disconnectedAt)
                : null;
            _disconnectedAt = null;
        }
        else if (!snapshot.Connected && previous.Connected)
        {
            _disconnectedAt = Stopwatch.GetTimestamp();
            outage = null;
        }

        ObdTelemetrySnapshot current = new(true, snapshot.Connected, snapshot.Readings, snapshot.Status)
        {
            DeviceName = snapshot.DeviceName,
            Vehicle = Volatile.Read(ref _vehicle),
            Hertz = snapshot.Statistics?.SamplesPerSecond ?? 0,
            Searching = snapshot.Searching,
            HasConnected = snapshot.HasConnected,
            ConnectionGeneration = generation,
            ReconnectOutage = outage
        };
        Volatile.Write(ref _latest, current);
        if (current.Connected != previous.Connected
            || current.Searching != previous.Searching
            || !string.Equals(current.Status, previous.Status, StringComparison.Ordinal))
        {
            _rawTraffic?.Invoke(new(DateTimeOffset.UtcNow, "STATE", DescribeConnection(current)));
        }

        ReadingChanged?.Invoke(current);
    }

    internal static string DescribeConnection(ObdTelemetrySnapshot snapshot)
        => FormattableString.Invariant(
            $"{snapshot.Status}; device={snapshot.DeviceName}; connected={snapshot.Connected}; searching={snapshot.Searching}; generation={snapshot.ConnectionGeneration}; outageMs={snapshot.ReconnectOutage?.TotalMilliseconds:F0}");

    /// <summary>
    ///  Publishes the VIN that a BlueDriver session read itself, once per distinct result.
    /// </summary>
    /// <remarks>
    ///  A reconnected session starts without a result; the previous identity stays valid until it
    ///  reports a different one.
    /// </remarks>
    private void ObserveSessionVin(ObdReadings readings)
    {
        if (!_sessionReadsVin || readings.VinStatus is null)
        {
            return;
        }

        string key = $"{readings.Vin}|{readings.VinStatus}";

        if (string.Equals(Interlocked.Exchange(ref _sessionVinKey, key), key, StringComparison.Ordinal))
        {
            return;
        }

        string? vin = VehicleProfile.NormalizeVin(readings.Vin);
        PublishVehicle(vin is not null
            ? new(vin, "VIN received over Bluetooth. Manufacturer and model require confirmation.")
            : new(null, $"{readings.VinStatus} Choose the car manually."));
    }

    /// <summary>
    ///  Keeps the identity pending while the VIN is decoded, so a profile is chosen only once.
    ///  Results of an earlier connection never overwrite a newer one.
    /// </summary>
    private void PublishVehicle(VehicleIdentification? identity)
    {
        int request = Interlocked.Increment(ref _vehicleRequest);
        if (identity?.Vin is null)
        {
            Volatile.Write(ref _vehicle, identity);
            return;
        }

        Volatile.Write(ref _vehicle, null);
        _ = DecodeVehicleAsync(identity, request);
    }

    private async Task DecodeVehicleAsync(VehicleIdentification identity, int request)
    {
        VehicleIdentification decoded;
        try
        {
            decoded = await _vinDecoder(identity, _disposed.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (_disposed.IsCancellationRequested)
        {
            return;
        }
        catch (Exception)
        {
            decoded = identity with { Manufacturer = VinDecoder.Manufacturer(identity.Vin) };
        }

        if (Volatile.Read(ref _vehicleRequest) == request)
        {
            Volatile.Write(ref _vehicle, decoded);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _disposed.CancelAsync().ConfigureAwait(false);
        await _connection.DisposeAsync().ConfigureAwait(false);
        _disposed.Dispose();
    }

    /// <summary>
    ///  Observes BLE state before the session translates faults into OBD status messages.
    /// </summary>
    private sealed class DiagnosticTransportFactory(
        IBluetoothTransportFactory inner,
        Action<ObdDiagnosticEntry> publish) : IBluetoothTransportFactory
    {
        private int _attempt;

        public IBluetoothTransport Create(BluetoothDeviceProfile profile)
        {
            IBluetoothTransport transport = inner.Create(profile);
            int attempt = Interlocked.Increment(ref _attempt);
            transport.ConnectionStateChanged += (_, change) =>
            {
                string message = $"transport={attempt}; {change.PreviousState} -> {change.State}";
                if (change.Error is { } error)
                {
                    Exception root = error.GetBaseException();
                    message += $"; {error.GetType().Name}: {error.Message}; root={root.GetType().Name}"
                        + $" (0x{root.HResult:X8}): {root.Message}";
                }

                publish(new(
                    Timestamp: DateTimeOffset.UtcNow,
                    Direction: "TRANSPORT",
                    Message: message,
                    IsWarning: change.Error is not null
                        || (change.PreviousState == BluetoothConnectionState.Connected
                            && change.State == BluetoothConnectionState.Disconnected)));
            };

            return transport;
        }
    }
}
