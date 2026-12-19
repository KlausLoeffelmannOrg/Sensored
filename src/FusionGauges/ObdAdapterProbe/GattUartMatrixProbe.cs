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

/// <summary>
///  Summarizes the replies observed for one command written to one characteristic and write mode.
/// </summary>
internal sealed record GattUartAttempt(
    string WriteCharacteristic,
    string WriteMode,
    string Command,
    string WriteStatus,
    int ReceivedBytes,
    bool PromptReceived,
    string ResponseClass,
    string Ascii);

/// <summary>
///  Summarizes an unknown-adapter GATT UART investigation.
/// </summary>
internal sealed record GattUartMatrixAssessment(
    string Device,
    string Pairing,
    string ConnectionStatus,
    int MaxPduSize,
    IReadOnlyList<string> Characteristics,
    IReadOnlyList<string> Subscriptions,
    int UnsolicitedBytes,
    IReadOnlyList<GattUartAttempt> Attempts)
{
    internal bool AnyResponse
        => UnsolicitedBytes > 0
            || Attempts.Any(attempt => attempt.ReceivedBytes > 0);
}

/// <summary>
///  Writes a bounded set of read-only ELM commands to every writable vendor characteristic, in every
///  supported write mode, while listening on every notifiable vendor characteristic. It identifies the
///  working command/notify pair of an unknown BLE OBD adapter without guessing a single endpoint pair.
/// </summary>
internal static class GattUartMatrixProbe
{
    internal static readonly string[] DefaultCommands =
    [
        "",
        "ATI",
        "ATZ",
        "ATRV",
        "STI",
        "0100"
    ];

    private static readonly HashSet<string> s_safeAtCommands = new(StringComparer.OrdinalIgnoreCase)
    {
        "ATZ", "ATWS", "ATD", "ATI", "AT@1", "ATRV", "ATE0", "ATE1", "ATL0", "ATL1", "ATS0", "ATS1",
        "ATH0", "ATH1", "ATSP0", "ATDP", "ATDPN", "ATAT0", "ATAT1", "ATAT2", "ATST32", "ATST64",
        "ATST96", "ATSTFF", "ATCAF1", "STI", "STDI", "VTI", "VTVERS"
    };

    /// <summary>
    ///  Returns <see langword="true"/> for the empty "repeat/wake" line, the fixed safe AT/ST identity and
    ///  formatting commands, and Mode 01/09 hex requests. Everything else (Mode 04 clear, Mode 22/2E/2F/31,
    ///  programming, monitor and bus-control commands) is rejected.
    /// </summary>
    internal static bool IsSafeCommand(string command)
    {
        string compact = command
            .Replace(" ", "", StringComparison.Ordinal)
            .ToUpperInvariant();

        if (compact.Length == 0 || s_safeAtCommands.Contains(compact))
        {
            return true;
        }

        if (!compact.StartsWith("01", StringComparison.Ordinal)
            && !compact.StartsWith("09", StringComparison.Ordinal))
        {
            return false;
        }

        // A fifth digit is the ELM "expected responses" suffix (for example 010D1).
        return compact.Length switch
        {
            4 or 6 => compact.All(Uri.IsHexDigit),
            5 => compact[..4].All(Uri.IsHexDigit) && compact[4] is >= '1' and <= '9',
            _ => false
        };
    }

    /// <summary>
    ///  Splits an outgoing command into ATT payloads that fit the negotiated PDU size.
    /// </summary>
    internal static IReadOnlyList<byte[]> Chunk(ReadOnlySpan<byte> data, int maxPduSize)
    {
        int payload = Math.Max(
            1,
            maxPduSize - 3);
        List<byte[]> chunks = [];

        for (int offset = 0; offset < data.Length; offset += payload)
        {
            chunks.Add(data.Slice(offset, Math.Min(payload, data.Length - offset)).ToArray());
        }

        return chunks;
    }

    /// <summary>
    ///  Renders bytes as printable ASCII with escaped control characters for diagnostics.
    /// </summary>
    internal static string ToPrintable(ReadOnlySpan<byte> bytes)
    {
        StringBuilder text = new(bytes.Length);

        foreach (byte value in bytes)
        {
            text.Append(value switch
            {
                (byte)'\r' => "\\r",
                (byte)'\n' => "\\n",
                >= 32 and < 127 => ((char)value).ToString(),
                _ => FormattableString.Invariant($"\\x{value:X2}")
            });
        }

        return text.ToString();
    }

    internal static async Task<GattUartMatrixAssessment> RunAsync(
        ulong address,
        IReadOnlyList<string> commands,
        bool requireEncryption,
        TimeSpan listen,
        TextWriter log,
        CancellationToken cancellationToken)
    {
        foreach (string command in commands)
        {
            if (!IsSafeCommand(command))
            {
                throw new ArgumentException($"'{command}' is not in the read-only command allow-list.");
            }
        }

        using BluetoothLEDevice device = await BluetoothLEDevice.FromBluetoothAddressAsync(address)
            .AsTask(cancellationToken)
            ?? throw new InvalidOperationException("The BLE device could not be opened.");
        DeviceInformationPairing pairing = device.DeviceInformation.Pairing;
        string pairingText = $"IsPaired={pairing.IsPaired}, ProtectionLevel={pairing.ProtectionLevel}";
        await log.WriteLineAsync($"Device {device.Name}: {pairingText}");

        using GattSession session = await GattSession.FromDeviceIdAsync(device.BluetoothDeviceId)
            .AsTask(cancellationToken);
        session.MaintainConnection = true;

        GattDeviceServicesResult services = await device.GetGattServicesAsync(BluetoothCacheMode.Uncached)
            .AsTask(cancellationToken);
        if (services.Status is not GattCommunicationStatus.Success)
        {
            throw new InvalidOperationException(
                $"Reading GATT services failed: {services.Status} (ATT 0x{services.ProtocolError ?? 0:X2}).");
        }

        List<GattDeviceService> vendorServices = [];
        List<GattCharacteristic> writable = [];
        List<GattCharacteristic> notifiable = [];
        List<string> characteristicText = [];
        List<string> subscriptions = [];
        List<(GattCharacteristic Characteristic, TypedEventHandler<GattCharacteristic, GattValueChangedEventArgs> Handler)> handlers = [];
        List<GattUartAttempt> attempts = [];
        Lock receiveLock = new();
        List<byte> received = [];
        StringBuilder trace = new();
        Stopwatch clock = Stopwatch.StartNew();
        int unsolicited;

        try
        {
            foreach (GattDeviceService service in services.Services)
            {
                if (IsSigUuid(service.Uuid))
                {
                    service.Dispose();
                    continue;
                }

                vendorServices.Add(service);
                GattCharacteristicsResult characteristics = await service.GetCharacteristicsAsync(BluetoothCacheMode.Uncached)
                    .AsTask(cancellationToken);
                if (characteristics.Status is not GattCommunicationStatus.Success)
                {
                    characteristicText.Add($"{service.Uuid}: characteristics {characteristics.Status}");
                    continue;
                }

                foreach (GattCharacteristic characteristic in characteristics.Characteristics)
                {
                    if (requireEncryption)
                    {
                        characteristic.ProtectionLevel = GattProtectionLevel.EncryptionRequired;
                    }

                    GattCharacteristicProperties properties = characteristic.CharacteristicProperties;
                    string line = $"{service.Uuid}/{characteristic.Uuid}: {properties}, protection {characteristic.ProtectionLevel}";
                    characteristicText.Add(line);
                    await log.WriteLineAsync(line);

                    if ((properties & (GattCharacteristicProperties.Write | GattCharacteristicProperties.WriteWithoutResponse)) != 0)
                    {
                        writable.Add(characteristic);
                    }

                    if ((properties & (GattCharacteristicProperties.Notify | GattCharacteristicProperties.Indicate)) != 0)
                    {
                        notifiable.Add(characteristic);
                    }
                }
            }

            foreach (GattCharacteristic characteristic in notifiable)
            {
                string name = Short(characteristic.Uuid);
                TypedEventHandler<GattCharacteristic, GattValueChangedEventArgs> handler = (_, e) =>
                {
                    CryptographicBuffer.CopyToByteArray(e.CharacteristicValue, out byte[] bytes);
                    lock (receiveLock)
                    {
                        received.AddRange(bytes);
                        trace.AppendLine(FormattableString.Invariant(
                            $"  +{clock.ElapsedMilliseconds,6} ms RX {name} HEX {Convert.ToHexString(bytes)} ASCII \"{ToPrintable(bytes)}\""));
                    }
                };
                characteristic.ValueChanged += handler;
                handlers.Add((characteristic, handler));

                GattClientCharacteristicConfigurationDescriptorValue value =
                    characteristic.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Notify)
                        ? GattClientCharacteristicConfigurationDescriptorValue.Notify
                        : GattClientCharacteristicConfigurationDescriptorValue.Indicate;
                GattWriteResult result = await characteristic
                    .WriteClientCharacteristicConfigurationDescriptorWithResultAsync(value)
                    .AsTask(cancellationToken);
                string subscription = $"{name} {value}: {result.Status}"
                    + (result.ProtocolError is byte error ? $" (ATT 0x{error:X2})" : "");
                subscriptions.Add(subscription);
                await log.WriteLineAsync($"Subscribe {subscription}");
            }

            await log.WriteLineAsync(
                $"Session MaxPduSize={session.MaxPduSize}, status {session.SessionStatus}, connection {device.ConnectionStatus}");
            await log.WriteLineAsync($"Passive listen {listen.TotalSeconds:F0} s for unsolicited data...");
            await Task.Delay(listen, cancellationToken);
            unsolicited = Drain(receiveLock, received, trace, log, out _);

            foreach (GattCharacteristic characteristic in writable)
            {
                foreach (GattWriteOption option in SupportedOptions(characteristic.CharacteristicProperties))
                {
                    foreach (string command in commands)
                    {
                        attempts.Add(await AttemptAsync(
                            characteristic: characteristic,
                            option: option,
                            command: command,
                            maxPduSize: session.MaxPduSize,
                            receiveLock: receiveLock,
                            received: received,
                            trace: trace,
                            clock: clock,
                            log: log,
                            cancellationToken: cancellationToken));
                    }
                }
            }

            return new(
                Device: device.Name,
                Pairing: pairingText,
                ConnectionStatus: device.ConnectionStatus.ToString(),
                MaxPduSize: session.MaxPduSize,
                Characteristics: characteristicText,
                Subscriptions: subscriptions,
                UnsolicitedBytes: unsolicited,
                Attempts: attempts);
        }
        finally
        {
            foreach ((GattCharacteristic characteristic, TypedEventHandler<GattCharacteristic, GattValueChangedEventArgs> handler) in handlers)
            {
                characteristic.ValueChanged -= handler;
            }

            foreach (GattDeviceService service in vendorServices)
            {
                service.Dispose();
            }

            session.MaintainConnection = false;
        }
    }

    private static async Task<GattUartAttempt> AttemptAsync(
        GattCharacteristic characteristic,
        GattWriteOption option,
        string command,
        int maxPduSize,
        Lock receiveLock,
        List<byte> received,
        StringBuilder trace,
        Stopwatch clock,
        TextWriter log,
        CancellationToken cancellationToken)
    {
        string name = Short(characteristic.Uuid);
        string mode = option is GattWriteOption.WriteWithResponse
            ? "ack"
            : "noack";
        await log.WriteLineAsync(FormattableString.Invariant(
            $"+{clock.ElapsedMilliseconds,6} ms TX {name} {mode} \"{command}\\r\""));

        string status = "Success";
        foreach (byte[] chunk in Chunk(Encoding.ASCII.GetBytes(command + "\r"), maxPduSize))
        {
            GattWriteResult result = await characteristic
                .WriteValueWithResultAsync(CryptographicBuffer.CreateFromByteArray(chunk), option)
                .AsTask(cancellationToken);
            if (result.Status is not GattCommunicationStatus.Success)
            {
                status = $"{result.Status}" + (result.ProtocolError is byte error ? $" (ATT 0x{error:X2})" : "");
                break;
            }
        }

        bool prompt = false;
        if (status == "Success")
        {
            DateTime deadline = DateTime.UtcNow + TimeSpan.FromSeconds(2);
            while (DateTime.UtcNow < deadline && !prompt)
            {
                await Task.Delay(50, cancellationToken);
                lock (receiveLock)
                {
                    prompt = received.Contains((byte)'>');
                }
            }
        }

        int count = Drain(receiveLock, received, trace, log, out byte[] bytes);
        string ascii = Encoding.ASCII.GetString(bytes);

        return new(
            WriteCharacteristic: name,
            WriteMode: mode,
            Command: command,
            WriteStatus: status,
            ReceivedBytes: count,
            PromptReceived: prompt,
            ResponseClass: ElmResponseClassifier.Classify(ascii).ToString(),
            Ascii: ToPrintable(bytes));
    }

    private static int Drain(Lock receiveLock, List<byte> received, StringBuilder trace, TextWriter log, out byte[] bytes)
    {
        string text;
        lock (receiveLock)
        {
            bytes = [.. received];
            received.Clear();
            text = trace.ToString();
            trace.Clear();
        }

        log.Write(text);
        if (bytes.Length == 0)
        {
            log.WriteLine("  (no bytes)");
        }

        return bytes.Length;
    }

    private static IEnumerable<GattWriteOption> SupportedOptions(GattCharacteristicProperties properties)
    {
        if (properties.HasFlag(GattCharacteristicProperties.WriteWithoutResponse))
        {
            yield return GattWriteOption.WriteWithoutResponse;
        }

        if (properties.HasFlag(GattCharacteristicProperties.Write))
        {
            yield return GattWriteOption.WriteWithResponse;
        }
    }

    private static bool IsSigUuid(Guid uuid)
        => uuid.ToString("D").EndsWith("-0000-1000-8000-00805f9b34fb", StringComparison.OrdinalIgnoreCase)
            && uuid.ToString("D").StartsWith("0000", StringComparison.OrdinalIgnoreCase)
            && uuid.ToString("D")[4..8] is "1800" or "1801" or "180a" or "180f";

    private static string Short(Guid uuid)
        => uuid.ToString("D")[..8];
}
