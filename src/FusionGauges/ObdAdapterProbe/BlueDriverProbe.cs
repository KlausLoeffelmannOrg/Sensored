using System.Diagnostics;
using System.Globalization;
using System.Text;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Foundation;
using Windows.Security.Cryptography;
using Windows.Storage.Streams;

namespace ObdAdapterProbe;

// Wire format per the community analysis at https://github.com/sjalkote/bluedriver-reverse-engineering
// (independently re-implemented; no vendor specification exists).
internal static class BlueDriverCodec
{
    internal const byte Key = 0x26;

    internal static byte[] Transform(ReadOnlySpan<byte> bytes)
    {
        byte[] result = new byte[bytes.Length];
        for (int i = 0; i < bytes.Length; i++)
        {
            byte value = bytes[i];
            result[i] = value is 0x0D or 0x3E ? value : (byte)(value ^ Key);
        }

        return result;
    }

    internal static byte[] EncodeCommand(string command)
        => Transform(Encoding.ASCII.GetBytes(command.TrimEnd('\r') + "\r"));
}

internal sealed class BlueDriverResponseFramer
{
    private readonly StringBuilder _response = new();

    /// <summary>Appends already-decoded bytes; returns the response text once the '&gt;' prompt arrives.</summary>
    internal string? Append(ReadOnlySpan<byte> decoded)
    {
        foreach (byte value in decoded)
        {
            if (value == '>')
            {
                string response = _response.ToString().Trim();
                _response.Clear();
                return response;
            }

            if (value > 127 || (value < 32 && value is not (9 or 10 or 13)))
            {
                throw new FormatException($"Decoded BlueDriver response contains non-ASCII byte 0x{value:X2}.");
            }

            if (_response.Length >= 16384)
            {
                throw new FormatException("BlueDriver response exceeded 16 KiB.");
            }

            _response.Append((char)value);
        }

        return null;
    }
}

internal static class BlueDriverPid
{
    internal static readonly string[] LivePids =
        ["010D", "010C", "014C", "0105", "012F", "0142", "0146", "0111", "0104", "015B"];

    internal static readonly string[] OptionalPids =
        ["010B", "010F", "0110", "0133", "015C", "015E"];

    internal static string Describe(string pid, string response)
    {
        byte id = byte.Parse(pid.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
        int length = pid is "010C" or "0110" or "0142" or "015E" ? 2 : 1;
        byte[]? data = ReadPayloads(id, length, response).FirstOrDefault();

        return (pid, data) switch
        {
            ("010D", [var a]) => $"{a} km/h",
            ("010C", [var a, var b]) => $"{((a << 8) | b) / 4.0:0.##} rpm",
            ("0105", [var a]) => $"{a - 40} °C coolant",
            ("0142", [var a, var b]) => $"{((a << 8) | b) / 1000.0:0.000} V module",
            ("0146", [var a]) => $"{a - 40} °C ambient",
            ("010B" or "0133", [var a]) => $"{a} kPa",
            ("010F" or "015C", [var a]) => $"{a - 40} °C",
            ("0110", [var a, var b]) => $"{((a << 8) | b) / 100.0:0.##} g/s",
            ("015E", [var a, var b]) => $"{((a << 8) | b) / 20.0:0.##} L/h",
            ("0111" or "014C" or "012F" or "0104" or "015B", [var a]) => $"{a * 100.0 / 255.0:0.##}%",
            _ => $"undecoded: '{response}'"
        };
    }

    /// <summary>
    ///  Classifies a mode 09 / 22 reply: positive data after the echoed request,
    ///  a UDS negative response (7F) or an adapter message such as NO DATA.
    /// </summary>
    internal static string DescribeRaw(string request, string response)
    {
        string positive = ((Convert.ToByte(request[..2], 16) + 0x40) & 0xFF).ToString("X2", CultureInfo.InvariantCulture)
            + request[2..];
        string hex = string.Concat(response
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Replace(" ", "").Trim())
            .Select(line => line.Contains(':') ? line[(line.IndexOf(':') + 1)..] : line)
            .Where(line => !line.Equals(request, StringComparison.OrdinalIgnoreCase)));

        int index = hex.IndexOf(positive, StringComparison.OrdinalIgnoreCase);
        if (index >= 0)
        {
            return $"positive, data {hex[(index + positive.Length)..]}";
        }

        int negative = hex.IndexOf("7F" + request[..2], StringComparison.OrdinalIgnoreCase);
        if (negative >= 0 && hex.Length >= negative + 6)
        {
            return $"negative, NRC 0x{hex.Substring(negative + 4, 2)}";
        }

        return $"undecoded: '{response}'";
    }

    /// <summary>
    ///  Merges valid support replies without attributing them to individual ECUs.
    /// </summary>
    internal static byte[]? ReadSupportPage(byte page, string response)
    {
        List<byte> supported = [];
        uint bitmap = 0;
        bool received = false;
        foreach (byte[] bytes in ReadPayloads(pid: page, length: 4, response: response))
        {
            bitmap |= System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(bytes);
            received = true;
        }

        if (!received)
        {
            return null;
        }

        for (int bit = 0; bit < 32 && page + bit < byte.MaxValue; bit++)
        {
            if ((bitmap & (0x80000000u >> bit)) != 0)
            {
                supported.Add((byte)(page + bit + 1));
            }
        }

        return [.. supported];
    }

    private static IEnumerable<byte[]> ReadPayloads(byte pid, int length, string response)
    {
        foreach (string line in response.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string hex = line.Replace(" ", "").Replace("\t", "");
            if (hex.Equals($"01{pid:X2}", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (hex.Length == (length + 2) * 2
                && hex.StartsWith($"41{pid:X2}", StringComparison.OrdinalIgnoreCase))
            {
                hex = hex[4..];
            }

            if (hex.Length == length * 2
                && hex.All(char.IsAsciiHexDigit))
            {
                yield return Convert.FromHexString(hex);
            }
        }
    }
}

internal sealed record BlueDriverSupportPage(string Pid, string Raw, string[]? AdvertisedPids);

internal sealed record BlueDriverReading(string Pid, string Raw, string Value);

internal sealed record BlueDriverAssessment(
    string Identity,
    string? ObdProtocol,
    BlueDriverSupportPage[] SupportPages,
    BlueDriverReading[] Readings,
    int? AdvertisedMode01PidCount,
    int RespondingSamplePidCount,
    BlueDriverReading[]? Queries = null)
{
    public bool ProtocolDecoded => true;
    public bool VehicleTelemetryVerified => RespondingSamplePidCount > 0;
}

internal static class BlueDriverProbe
{
    internal static readonly Guid CommandUuid = BgxIdentityProbe.ReceiveUuid;
    internal static readonly Guid DataUuid = BgxIdentityProbe.TransmitUuid;
    internal static readonly Guid StatusUuid = BgxIdentityProbe.ModeUuid;

    // Documented official-app init order; standard AT commands after it reportedly break the firmware state.
    internal static readonly string[] InitSequence = ["LMD", "LML0", "LMI", "LMD", "LMDP", "LMI", "LMX1", "LMX0"];

    /// <summary>
    ///  Bonds the adapter with Windows using confirm-only pairing and an encrypted link,
    ///  which BGX firmware that rejects plain reads with ATT error 0x0F requires.
    /// </summary>
    internal static async Task PairAsync(string deviceIdOrAddress, TextWriter log, CancellationToken cancellationToken)
    {
        using BluetoothLEDevice device = (await (Program.TryParseAddress(deviceIdOrAddress, out ulong address)
            ? BluetoothLEDevice.FromBluetoothAddressAsync(address)
            : BluetoothLEDevice.FromIdAsync(deviceIdOrAddress)).AsTask(cancellationToken))
            ?? throw new InvalidOperationException($"BLE device '{deviceIdOrAddress}' could not be opened.");

        DeviceInformationPairing pairing = device.DeviceInformation.Pairing;
        await log.WriteLineAsync(
            $"Pairing state: IsPaired={pairing.IsPaired}, CanPair={pairing.CanPair}, protection {pairing.ProtectionLevel}");

        if (pairing.IsPaired)
        {
            return;
        }

        DeviceInformationCustomPairing custom = pairing.Custom;
        TypedEventHandler<DeviceInformationCustomPairing, DevicePairingRequestedEventArgs> onRequested = (_, e) =>
        {
            log.WriteLine($"Pairing requested: {e.PairingKind}{(string.IsNullOrEmpty(e.Pin) ? "" : $" PIN {e.Pin}")}");
            e.Accept();
        };

        custom.PairingRequested += onRequested;
        DevicePairingResult result;
        try
        {
            result = await custom.PairAsync(
                pairingKindsSupported: DevicePairingKinds.ConfirmOnly
                    | DevicePairingKinds.DisplayPin
                    | DevicePairingKinds.ConfirmPinMatch,
                minProtectionLevel: DevicePairingProtectionLevel.Encryption).AsTask(cancellationToken);
        }
        finally
        {
            custom.PairingRequested -= onRequested;
        }

        await log.WriteLineAsync($"Pairing result: {result.Status}, protection {result.ProtectionLevelUsed}");

        if (result.Status is not (DevicePairingResultStatus.Paired or DevicePairingResultStatus.AlreadyPaired))
        {
            throw new InvalidOperationException($"Windows pairing failed: {result.Status}.");
        }
    }

    /// <summary>
    ///  Returns <see langword="true"/> for read-only requests: mode 01 / 09 PIDs and
    ///  mode 22 ReadDataByIdentifier with a two-byte identifier.
    /// </summary>
    internal static bool IsReadOnlyQuery(string request)
        => request.All(char.IsAsciiHexDigit)
            && ((request.Length == 4 && (request.StartsWith("01", StringComparison.Ordinal)
                    || request.StartsWith("09", StringComparison.Ordinal)))
                || (request.Length == 5 && request.StartsWith("01", StringComparison.Ordinal)
                    && request[4] is >= '1' and <= '9')
                || (request.Length is >= 6 and <= 14 && request.Length % 2 == 0
                    && request.StartsWith("01", StringComparison.Ordinal))
                || (request.Length == 6 && request.StartsWith("22", StringComparison.Ordinal)));

    /// <summary>
    ///  Recognizes probe-only tokens: adapter-local LMI, connection-parameter logging/requests and pauses.
    /// </summary>
    internal static bool IsProbeToken(string token)
        => token is "LMI" or "LMX0" or "PARAMS" or "FAST" || IsDelay(token, out _);

    /// <summary>
    ///  Recognizes a probe-only pause token such as <c>W100</c> (milliseconds, 1-5000).
    /// </summary>
    internal static bool IsDelay(string token, out int milliseconds)
    {
        milliseconds = 0;

        return token.Length > 1
            && token[0] == 'W'
            && int.TryParse(token.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out milliseconds)
            && milliseconds is > 0 and <= 5000;
    }

    internal static Task<BlueDriverAssessment> RunAsync(string deviceIdOrAddress, bool live, TextWriter log,
        CancellationToken cancellationToken)
        => RunAsync(
            deviceIdOrAddress: deviceIdOrAddress,
            live: live,
            queries: [],
            log: log,
            cancellationToken: cancellationToken);

    internal static async Task<BlueDriverAssessment> RunAsync(string deviceIdOrAddress, bool live,
        IReadOnlyList<string> queries, TextWriter log, CancellationToken cancellationToken)
    {
        foreach (string query in queries)
        {
            if (!IsReadOnlyQuery(query) && !IsProbeToken(query))
            {
                throw new ArgumentException($"'{query}' is not a read-only 01xx, 09xx or 22xxxx request.");
            }
        }

        using CancellationTokenSource connection = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        connection.CancelAfter(TimeSpan.FromSeconds(15));
        using BluetoothLEDevice device = (await (Program.TryParseAddress(deviceIdOrAddress, out ulong address)
            ? BluetoothLEDevice.FromBluetoothAddressAsync(address)
            : BluetoothLEDevice.FromIdAsync(deviceIdOrAddress)).AsTask(connection.Token))
            ?? throw new InvalidOperationException($"BLE device '{deviceIdOrAddress}' could not be opened.");
        long opened = Stopwatch.GetTimestamp();
        BluetoothLEPreferredConnectionParametersRequest? preferred = null;
        string DescribeParameters()
        {
            BluetoothLEConnectionParameters parameters = device.GetConnectionParameters();

            return FormattableString.Invariant(
                $"interval={parameters.ConnectionInterval * 1.25:0.##} ms, latency={parameters.ConnectionLatency}, supervision={parameters.LinkTimeout * 10} ms");
        }

        device.ConnectionParametersChanged += (_, _) => log.WriteLine(
            $"[{Stopwatch.GetElapsedTime(opened).TotalSeconds:0.000}s] CONNECTION PARAMETERS CHANGED: {DescribeParameters()}");
        GattDeviceServicesResult services = await device.GetGattServicesForUuidAsync(BgxIdentityProbe.ServiceUuid,
            BluetoothCacheMode.Uncached).AsTask(connection.Token);
        Check(services.Status, "Opening BGX streaming service");
        if (services.Services.Count != 1)
        {
            foreach (GattDeviceService found in services.Services)
            {
                found.Dispose();
            }

            throw new InvalidOperationException("Expected exactly one BGX streaming service; not a BlueDriver layout.");
        }

        using GattDeviceService service = services.Services[0];
        GattCharacteristicsResult characteristics = await service.GetCharacteristicsAsync(
            BluetoothCacheMode.Uncached).AsTask(connection.Token);
        Check(characteristics.Status, "Reading BGX characteristics");
        GattCharacteristic cmd = characteristics.Characteristics.Single(c => c.Uuid == CommandUuid);
        GattCharacteristic data = characteristics.Characteristics.Single(c => c.Uuid == DataUuid);
        GattCharacteristic status = characteristics.Characteristics.Single(c => c.Uuid == StatusUuid);

        foreach (GattCharacteristic characteristic in characteristics.Characteristics)
        {
            await log.WriteLineAsync(
                $"Characteristic {characteristic.Uuid}: {characteristic.CharacteristicProperties}, protection {characteristic.ProtectionLevel}");
        }

        GattReadResult mode = await status.ReadValueAsync(BluetoothCacheMode.Uncached).AsTask(connection.Token);
        if (mode.Status == GattCommunicationStatus.ProtocolError)
        {
            throw new InvalidOperationException(
                $"Reading BGX bus mode: ProtocolError 0x{mode.ProtocolError:X2} ({DescribeAttError(mode.ProtocolError)})");
        }

        Check(mode.Status, "Reading BGX bus mode");
        CryptographicBuffer.CopyToByteArray(mode.Value, out byte[] modeBytes);
        await log.WriteLineAsync($"BGX bus mode HEX: {Convert.ToHexString(modeBytes)}");
        if (modeBytes is not [1])
        {
            throw new InvalidOperationException("BGX is not in Streaming Mode (01). Probe will not change bus mode.");
        }

        BlueDriverResponseFramer framer = new();
        long lastSent = Stopwatch.GetTimestamp();
        Lock receiveLock = new();
        TaskCompletionSource<string>? pending = null;
        TypedEventHandler<GattCharacteristic, GattValueChangedEventArgs> onData = (_, e) =>
        {
            CryptographicBuffer.CopyToByteArray(e.CharacteristicValue, out byte[] wire);
            // Credit-based flow control: every fragment must be acknowledged with 01 <len> 00.
            Task ack = AcknowledgeAsync(data, wire.Length, log);
            byte[] decoded = BlueDriverCodec.Transform(wire);
            lock (receiveLock)
            {
                log.WriteLine($"DATA RX HEX: {Convert.ToHexString(wire)} -> '{Printable(decoded)}' +{Stopwatch.GetElapsedTime(Volatile.Read(ref lastSent)).TotalMilliseconds:0} ms");
                try
                {
                    if (framer.Append(decoded) is { } response)
                    {
                        pending?.TrySetResult(response);
                    }
                }
                catch (FormatException error)
                {
                    pending?.TrySetException(error);
                }
            }
        };
        TypedEventHandler<GattCharacteristic, GattValueChangedEventArgs> onControl = (sender, e) =>
        {
            CryptographicBuffer.CopyToByteArray(e.CharacteristicValue, out byte[] bytes);
            log.WriteLine($"{(sender.Uuid == CommandUuid ? "CMD" : "STATUS")} RX HEX: {Convert.ToHexString(bytes)} +{Stopwatch.GetElapsedTime(Volatile.Read(ref lastSent)).TotalMilliseconds:0} ms");
        };

        data.ValueChanged += onData;
        cmd.ValueChanged += onControl;
        status.ValueChanged += onControl;
        List<GattCharacteristic> subscribed = [];
        try
        {
            foreach (GattCharacteristic characteristic in new[] { cmd, data, status })
            {
                Check(await characteristic.WriteClientCharacteristicConfigurationDescriptorAsync(
                    GattClientCharacteristicConfigurationDescriptorValue.Notify).AsTask(connection.Token),
                    $"Subscribing to {characteristic.Uuid}");
                subscribed.Add(characteristic);
            }

            await log.WriteLineAsync("Opening 255-byte receive credit window: DATA TX HEX 00FF7F");
            await WriteAsync(data, [0x00, 0xFF, 0x7F], connection.Token);

            async Task<string> SendAsync(string command)
            {
                TaskCompletionSource<string> response = new(TaskCreationOptions.RunContinuationsAsynchronously);
                lock (receiveLock)
                {
                    pending = response;
                }

                byte[] wire = BlueDriverCodec.EncodeCommand(command);
                await log.WriteLineAsync($"CMD TX '{command}' HEX: {Convert.ToHexString(wire)}");
                long sent = Stopwatch.GetTimestamp();
                Volatile.Write(ref lastSent, sent);
                using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(5));
                await WriteAsync(cmd, wire, timeout.Token);
                await log.WriteLineAsync($"  write completed +{Stopwatch.GetElapsedTime(sent).TotalMilliseconds:0} ms");
                try
                {
                    string text = await response.Task.WaitAsync(timeout.Token);
                    await log.WriteLineAsync(
                        $"  <- {Stopwatch.GetElapsedTime(sent).TotalMilliseconds:0} ms '{Printable(Encoding.ASCII.GetBytes(text))}'");
                    return text;
                }
                catch (OperationCanceledException e) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new TimeoutException($"No '>'-terminated response to {command} within five seconds.", e);
                }
            }

            string identity = await SendAsync("LMI");
            if (!identity.Contains("OSAPI", StringComparison.OrdinalIgnoreCase))
            {
                // The first LMI after connect is documented to answer '?'.
                identity = await SendAsync("LMI");
            }

            if (!identity.Contains("OSAPI", StringComparison.OrdinalIgnoreCase))
            {
                throw new FormatException($"LMI did not return an OSAPI identity: '{identity}'.");
            }

            if (!live && queries.Count == 0)
            {
                return new(identity, ObdProtocol: null, SupportPages: [], Readings: [],
                    AdvertisedMode01PidCount: null, RespondingSamplePidCount: 0);
            }

            Dictionary<string, string> init = [];
            foreach (string command in InitSequence)
            {
                init[command] = await SendAsync(command);
            }

            List<BlueDriverReading> queried = [];
            foreach (string query in queries)
            {
                if (IsDelay(query, out int delayMilliseconds))
                {
                    await Task.Delay(delayMilliseconds, cancellationToken);

                    continue;
                }

                if (query == "PARAMS")
                {
                    await log.WriteLineAsync(
                        $"[{Stopwatch.GetElapsedTime(opened).TotalSeconds:0.000}s] PARAMS {DescribeParameters()}");

                    continue;
                }

                if (query == "FAST")
                {
                    preferred?.Dispose();
                    preferred = device.RequestPreferredConnectionParameters(
                        BluetoothLEPreferredConnectionParameters.ThroughputOptimized);
                    await log.WriteLineAsync(
                        $"[{Stopwatch.GetElapsedTime(opened).TotalSeconds:0.000}s] FAST requested: {preferred.Status}");

                    continue;
                }

                string response;
                try
                {
                    response = await SendAsync(query);
                }
                catch (TimeoutException error)
                {
                    response = error.Message;
                }

                queried.Add(new(
                    query,
                    response,
                    query.StartsWith("01", StringComparison.Ordinal)
                        ? query.Length > 5 ? response : BlueDriverPid.Describe(query[..4], response)
                        : query is "LMI" or "LMX0" ? response
                        : BlueDriverPid.DescribeRaw(query, response)));
            }

            preferred?.Dispose();

            if (!live)
            {
                return new(identity, init["LMDP"], SupportPages: [], Readings: [],
                    AdvertisedMode01PidCount: null, RespondingSamplePidCount: 0, Queries: [.. queried]);
            }

            List<BlueDriverSupportPage> pages = [];
            HashSet<string> advertisedPids = new(StringComparer.Ordinal);
            int? advertisedCount = null;
            for (int page = 0; page <= 0xE0; page += 0x20)
            {
                string pid = $"01{page:X2}";
                string raw = await SendAsync(pid);
                byte[]? supported = BlueDriverPid.ReadSupportPage((byte)page, raw);
                if (supported is null)
                {
                    pages.Add(new(pid, raw, AdvertisedPids: null));
                    break;
                }

                string[] advertised = [.. supported.Where(id => id % 32 != 0).Select(id => $"{id:X2}")];
                pages.Add(new(pid, raw, advertised));
                advertisedPids.UnionWith(advertised);
                advertisedCount = advertisedPids.Count;
                if (page == 0xE0 || !supported.Contains((byte)(page + 32)))
                {
                    break;
                }
            }

            List<BlueDriverReading> readings = [];
            for (int round = 0; round < 2; round++)
            {
                foreach (string pid in BlueDriverPid.LivePids)
                {
                    string response = await SendAsync(pid);
                    readings.Add(new(pid, response, BlueDriverPid.Describe(pid, response)));
                }
            }

            foreach (string pid in BlueDriverPid.OptionalPids.Where(pid => advertisedPids.Contains(pid[2..])))
            {
                string response = await SendAsync(pid);
                readings.Add(new(pid, response, BlueDriverPid.Describe(pid, response)));
            }

            int responding = readings
                .Where(reading => !reading.Value.StartsWith("undecoded", StringComparison.Ordinal))
                .Select(reading => reading.Pid)
                .Distinct()
                .Count();

            return new(identity, init["LMDP"], [.. pages], [.. readings], advertisedCount, responding, [.. queried]);
        }
        finally
        {
            data.ValueChanged -= onData;
            cmd.ValueChanged -= onControl;
            status.ValueChanged -= onControl;
            using CancellationTokenSource cleanup = new(TimeSpan.FromSeconds(3));
            foreach (GattCharacteristic characteristic in subscribed)
            {
                try
                {
                    await characteristic.WriteClientCharacteristicConfigurationDescriptorAsync(
                        GattClientCharacteristicConfigurationDescriptorValue.None).AsTask(cleanup.Token);
                }
                catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException)
                {
                    await log.WriteLineAsync($"Notification cleanup for {characteristic.Uuid}: {e.GetType().Name}");
                }
            }
        }
    }

    private static async Task AcknowledgeAsync(GattCharacteristic data, int length, TextWriter log)
    {
        try
        {
            using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(2));
            await WriteAsync(data, [0x01, (byte)length, 0x00], timeout.Token);
        }
        catch (Exception e) when (e is OperationCanceledException or InvalidOperationException or ObjectDisposedException)
        {
            log.WriteLine($"DATA ACK failed: {e.Message}");
        }
    }

    private static async Task WriteAsync(GattCharacteristic characteristic, byte[] bytes, CancellationToken token)
    {
        IBuffer buffer = CryptographicBuffer.CreateFromByteArray(bytes);
        GattWriteResult result = await characteristic.WriteValueWithResultAsync(buffer,
            GattWriteOption.WriteWithoutResponse).AsTask(token);
        Check(result.Status, $"Writing {characteristic.Uuid}");
    }

    private static string Printable(byte[] bytes)
        => Encoding.ASCII.GetString(bytes).Replace("\r", "\\r").Replace("\n", "\\n");

    private static string DescribeAttError(byte? error)
        => error switch
        {
            0x02 => "read not permitted",
            0x05 => "insufficient authentication - device requires pairing/bonding",
            0x08 => "insufficient authorization",
            0x0C => "insufficient encryption key size",
            0x0F => "insufficient encryption - device requires an encrypted (paired) link",
            null => "no ATT error code",
            _ => "unrecognized ATT error"
        };

    private static void Check(GattCommunicationStatus status, string operation)
    {
        if (status != GattCommunicationStatus.Success)
        {
            throw new InvalidOperationException($"{operation}: {status}");
        }
    }
}
