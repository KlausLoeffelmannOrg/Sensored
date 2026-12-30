using System.Text.Json;
using System.Text.Json.Serialization;
using System.Globalization;
using Windows.Devices.Bluetooth;
using WarpToolkit.Windows.Bluetooth;

namespace ObdAdapterProbe;

internal static class Program
{
    private const string Usage = """
        ObdAdapterProbe list [--nearby]
        ObdAdapterProbe inspect <exact-name-or-address>
        ObdAdapterProbe probe <exact-name-or-address> <service-uuid> <write-uuid> <notify-uuid>
        ObdAdapterProbe bluedriver <exact-name-or-address> [--live] [--pair] [--query <requests>]
        ObdAdapterProbe bluedriver <exact-name-or-address> --session <seconds> [--multipid]
        ObdAdapterProbe elm327 <exact-name-or-address> --live [--speed-only] [--classic] [--seconds <10-120>]
        ObdAdapterProbe elm327 --discover --live [--speed-only] [--seconds <10-120>]
        ObdAdapterProbe info <exact-name-or-address> [--query <requests>]
        ObdAdapterProbe uart <BLE-address> [--encrypt] [--listen <seconds>] [--commands <list>]
        ObdAdapterProbe serial list
        ObdAdapterProbe serial gps <COM-port> [--seconds <5-120>]
        ObdAdapterProbe serial gps <COM-port> --temporary <gps|glonass|current> <auto|100-1000 ms> [--seconds <5-120>]

        serial list reads Windows metadata without opening any ports.
        serial gps opens only the selected port and polls UBX capabilities without changing settings.
        --temporary permits volatile GNSS/rate changes on an identified receiver only; run parked.

        list/inspect discover and read service metadata only; they send no adapter commands.
        info connects through the auto-classified transport (classic SPP or BLE UART) and runs a
        fixed read-only ELM query set: identity, voltage, protocol, supported/live mode 01 PIDs,
        mode 09 vehicle info and mode 03/07 stored/pending DTCs. It never clears codes.
        info --query replaces that set with a fixed setup (ATZ, ATE0, ATH1, ATSP0, 0100, ATDPN) followed by
        comma-separated read-only requests (01xx incl. multi-PID 010C0D, 09xx, 22xxxx, safe AT/ST,
        ATSH7DF/ATSH7E0) and reports each response with its latency.
        elm327 --seconds measures the production polling rate for that long (default 10 s).
        probe subscribes to the explicitly selected endpoints and sends only ATI\r.
        Use probe ONLY on confirmed diagnostic UART endpoints, never firmware-update services.
        A Bluetooth connection or ELM identity does not establish vehicle telemetry support.
        Address selectors use BLE directly, bypassing discovery. list --nearby and
        bluedriver name selection watch paired and unpaired BLE devices for 15 seconds
        without pairing. Other name selectors and plain list use paired devices.
        BGX probes read bus mode and use legacy acknowledged writes.
        bluedriver uses the community-documented XOR/credit protocol and sends only LMI;
        --live additionally sends the observed LM init sequence and read-only mode 01 PIDs,
        reporting advertised and sampled PID counts separately (ignition ON, parked).
        bluedriver --pair first bonds the adapter with Windows (confirm-only, encrypted link);
        BlueDriver-799A-style firmware rejects unencrypted reads with ATT error 0x0F.
        bluedriver --query sends a comma-separated list of read-only requests after LM init:
        mode 01xx / 09xx PIDs and mode 22xxxx ReadDataByIdentifier (e.g. 0902,221E1C).
        Any other service is rejected; nothing is written, cleared or actuated.
        bluedriver --session runs the production ObdLinkConnection (as Sensored does) for 5-240 s
        and logs timestamped raw traffic, connection transitions and faults; --multipid opts into
        experimental BlueDriver multi-PID batching.
        elm327 --live assesses the OBDII adapter using the production ELM327 library connection,
        standard adapter setup and read-only mode 01 polling; --speed-only measures speed cadence.
        --classic uses the classic Serial Port Profile (RFCOMM) entry of a dual-mode clone instead of
        its FFF0 BLE UART; --discover uses Sensored's paired discovery, alternating LE and classic.
        uart triages an unknown BLE adapter: it subscribes to every notifiable vendor characteristic,
        listens passively, then writes each command (default: \r, ATI, ATZ, ATRV, STI, 0100) to every
        writable vendor characteristic in each advertised write mode, logging timestamped raw bytes and
        the ELM reply class. --encrypt requires an encrypted link on every characteristic. --commands
        accepts only the read-only allow-list (safe AT/ST identity and formatting, Mode 01/09).
        Close other adapter apps first. Operate only while parked.
        """;

    private static readonly JsonSerializerOptions s_jsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private static async Task<int> Main(string[] args)
    {
        if (args is ["serial", ..])
        {
            return await SerialProbe.RunAsync(args[1..], s_jsonOptions);
        }

        if (args is ["--help"] or ["-h"])
        {
            Console.WriteLine(Usage);
            return 0;
        }

        if (!ValidArguments(args))
        {
            Console.Error.WriteLine(Usage);
            return 2;
        }

        int timeoutSeconds = args[0] switch
        {
            "info" => 240,
            "uart" => 240,
            "elm327" => 180,
            "bluedriver" => 300,
            _ => 60
        };
        using CancellationTokenSource stop = new(TimeSpan.FromSeconds(timeoutSeconds));
        ConsoleCancelEventHandler cancel = (_, e) =>
        {
            e.Cancel = true;
            stop.Cancel();
        };
        Console.CancelKeyPress += cancel;

        try
        {
            if (args[0] == "uart")
            {
                return await RunGattUartMatrixAsync(args, stop.Token);
            }

            if (args is ["elm327", "--discover", ..])
            {
                return await RunElmLiveAsync(device: null, args, stop.Token);
            }

            BluetoothDeviceInfo device;
            if (args[0] != "list" && TryParseAddress(args[1], out ulong address))
            {
                Console.Error.WriteLine("Opening BLE address directly; bypassing device discovery.");
                if (args[0] == "bluedriver")
                {
                    if (ReadSessionSeconds(args) is int sessionSeconds)
                    {
                        using BluetoothLEDevice sessionDevice = await BluetoothLEDevice.FromBluetoothAddressAsync(address)
                            .AsTask(stop.Token)
                            ?? throw new InvalidOperationException($"BLE device '{args[1]}' could not be opened.");
                        BluetoothDeviceInfo sessionInfo = new(sessionDevice.DeviceId, sessionDevice.Name, args[1],
                            BluetoothDeviceKind.LowEnergy, sessionDevice.DeviceInformation.Pairing.IsPaired, null, []);

                        return await RunBlueDriverSessionAsync(sessionInfo, sessionSeconds, args.Contains("--multipid"), stop.Token);
                    }

                    return await RunBlueDriverAsync(
                        deviceIdOrAddress: args[1],
                        live: args.Contains("--live"),
                        pair: args.Contains("--pair"),
                        queries: ReadQueries(args),
                        token: stop.Token);
                }

                if (args[0] == "elm327" && args.Contains("--classic"))
                {
                    using BluetoothDevice classic = await BluetoothDevice.FromBluetoothAddressAsync(address)
                        .AsTask(stop.Token)
                        ?? throw new InvalidOperationException($"Classic device '{args[1]}' could not be opened.");
                    BluetoothDeviceInfo classicInfo = new(
                        classic.DeviceId,
                        classic.Name,
                        args[1],
                        BluetoothDeviceKind.Classic,
                        classic.DeviceInformation.Pairing.IsPaired,
                        null,
                        []);

                    return await RunElmLiveAsync(classicInfo, args, stop.Token);
                }

                using BluetoothLEDevice opened = await BluetoothLEDevice.FromBluetoothAddressAsync(address)
                    .AsTask(stop.Token)
                    ?? throw new InvalidOperationException($"BLE device '{args[1]}' could not be opened.");
                device = new(opened.DeviceId, opened.Name, args[1], BluetoothDeviceKind.LowEnergy,
                    opened.DeviceInformation.Pairing.IsPaired, null, []);
            }
            else
            {
                BluetoothDeviceScanner scanner = new();
                bool nearby = args[0] == "bluedriver" || args is ["list", "--nearby"];
                Console.Error.WriteLine(nearby
                    ? "Watching paired and unpaired BLE devices for 15 seconds; no pairing requested."
                    : "Discovering paired devices.");
                IReadOnlyList<BluetoothDeviceInfo> devices = nearby
                    ? await WatchNearbyAsync(scanner, stop.Token)
                    : await scanner.ScanAsync(
                        new()
                        {
                            IncludeUnpaired = false,
                            IncludeClassic = args[0] is "list" or "inspect" or "info"
                                || (args[0] == "elm327" && args.Contains("--classic")),
                            IncludeAdvertisements = false
                        },
                        stop.Token);
                if (args[0] == "list")
                {
                    Console.WriteLine(JsonSerializer.Serialize(devices, s_jsonOptions));
                    return 0;
                }

                device = SelectDevice(
                    args[0] == "elm327" && args.Contains("--classic")
                        ? [.. devices.Where(candidate => candidate.Kind == BluetoothDeviceKind.Classic)]
                        : devices,
                    args[1]);
            }

            if (args[0] == "bluedriver")
            {
                if (device.Kind != BluetoothDeviceKind.LowEnergy)
                {
                    throw new ArgumentException("BlueDriver uses Bluetooth LE; select its LowEnergy entry or BLE address.");
                }

                if (ReadSessionSeconds(args) is int sessionSeconds)
                {
                    return await RunBlueDriverSessionAsync(device, sessionSeconds, args.Contains("--multipid"), stop.Token);
                }

                return await RunBlueDriverAsync(
                    deviceIdOrAddress: device.Id,
                    live: args.Contains("--live"),
                    pair: args.Contains("--pair"),
                    queries: ReadQueries(args),
                    token: stop.Token);
            }

            if (args[0] == "elm327")
            {
                return await RunElmLiveAsync(device, args, stop.Token);
            }

            Console.Error.WriteLine($"Inspecting {device.Name} ({device.Kind}); no adapter commands sent.");
            BluetoothDeviceProfile profile = await new BluetoothDeviceInspector().InspectAsync(device, stop.Token);
            Console.WriteLine(JsonSerializer.Serialize(profile, s_jsonOptions));
            Console.Error.WriteLine("TransportVerdict describes byte transport, NOT OBD protocol compatibility.");
            if (args[0] == "inspect")
            {
                return 0;
            }

            if (args[0] == "info")
            {
                await using IBluetoothTransport infoTransport = new BluetoothTransportFactory().Create(profile);
                infoTransport.ConnectionStateChanged += (_, e) =>
                    Console.Error.WriteLine($"Transport: {e.State} {e.Error?.Message}");
                using CancellationTokenSource infoConnection = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
                infoConnection.CancelAfter(TimeSpan.FromSeconds(20));
                await infoTransport.ConnectAsync(infoConnection.Token);
                IReadOnlyList<ElmInfoExchange> exchanges = await ElmInfoProbe.RunAsync(
                    transport: infoTransport,
                    commands: args is [_, _, "--query", var queries]
                        ? ElmInfoProbe.BuildQuerySession(SplitQueries(queries))
                        : ElmInfoProbe.Commands,
                    log: Console.Error,
                    cancellationToken: stop.Token);
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    Device = device.Name,
                    profile.TransportVerdict,
                    Exchanges = exchanges
                }, s_jsonOptions));
                return 0;
            }

            profile = SelectEndpoints(profile, Guid.Parse(args[2]), Guid.Parse(args[3]), Guid.Parse(args[4]));
            Console.Error.WriteLine($"Explicit ELM identity probe: {profile.GattServiceUuid} / "
                + $"{profile.GattWriteCharacteristicUuid} / {profile.GattNotifyCharacteristicUuid}");
            string identity;
            if (profile.GattServiceUuid == BgxIdentityProbe.ServiceUuid)
            {
                identity = await BgxIdentityProbe.RunAsync(profile, Console.Error, stop.Token);
            }
            else
            {
                await using IBluetoothTransport transport = new BluetoothTransportFactory().Create(profile);
                transport.ConnectionStateChanged += (_, e) =>
                    Console.Error.WriteLine($"Transport: {e.State} {e.Error?.Message}");
                using CancellationTokenSource connection = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
                connection.CancelAfter(TimeSpan.FromSeconds(15));
                await transport.ConnectAsync(connection.Token);
                identity = await ElmIdentityProbe.RunAsync(transport, Console.Error, stop.Token);
            }
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                Device = device.Name,
                Identity = identity,
                VehicleTelemetryVerified = false
            }, s_jsonOptions));
            return 0;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or BluetoothException
            or TimeoutException or FormatException or OperationCanceledException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"{e.GetType().Name}: {e.Message}");
            if (e.InnerException is { } inner)
            {
                Console.Error.WriteLine($"{inner.GetType().Name}: {inner.Message}");
            }

            return 1;
        }
        finally
        {
            Console.CancelKeyPress -= cancel;
        }
    }

    private static async Task<int> RunBlueDriverSessionAsync(
        BluetoothDeviceInfo device,
        int seconds,
        bool multiPid,
        CancellationToken token)
    {
        Console.Error.WriteLine(
            $"BlueDriver production session: ObdLinkConnection for {seconds} s, read-only Mode 01 polling{(multiPid ? ", experimental multi-PID" : "")}.");
        BlueDriverSessionAssessment result = await BlueDriverSessionProbe.RunAsync(
            device: device,
            duration: TimeSpan.FromSeconds(seconds),
            log: Console.Error,
            allowMultiPid: multiPid,
            cancellationToken: token);
        Console.WriteLine(JsonSerializer.Serialize(result, s_jsonOptions));

        return result.Connects > 0 && result.Disconnects <= 1
            ? 0
            : 1;
    }

    private static async Task<int> RunBlueDriverAsync(
        string deviceIdOrAddress,
        bool live,
        bool pair,
        IReadOnlyList<string> queries,
        CancellationToken token)
    {
        if (pair)
        {
            await BlueDriverProbe.PairAsync(deviceIdOrAddress, Console.Error, token);
        }

        Console.Error.WriteLine(live || queries.Count > 0
            ? "BlueDriver live probe: LM init + read-only requests. Parked, ignition ON."
            : "BlueDriver identity probe: sends only LMI.");
        BlueDriverAssessment result = await BlueDriverProbe.RunAsync(
            deviceIdOrAddress: deviceIdOrAddress,
            live: live,
            queries: queries,
            log: Console.Error,
            cancellationToken: token);
        Console.WriteLine(JsonSerializer.Serialize(result, s_jsonOptions));

        if (live && !result.VehicleTelemetryVerified)
        {
            Console.Error.WriteLine("The adapter responded, but no sampled vehicle PID returned valid data.");
            return 1;
        }

        return 0;
    }

    private static async Task<int> RunGattUartMatrixAsync(string[] args, CancellationToken token)
    {
        TryParseAddress(args[1], out ulong address);
        int listenIndex = Array.IndexOf(args, "--listen");
        int commandsIndex = Array.IndexOf(args, "--commands");
        TimeSpan listen = TimeSpan.FromSeconds(listenIndex < 0
            ? 3
            : int.Parse(args[listenIndex + 1], CultureInfo.InvariantCulture));
        IReadOnlyList<string> commands = commandsIndex < 0
            ? GattUartMatrixProbe.DefaultCommands
            : SplitCommands(args[commandsIndex + 1]);

        Console.Error.WriteLine("GATT UART matrix: read-only allow-listed commands on every vendor endpoint.");
        GattUartMatrixAssessment result = await GattUartMatrixProbe.RunAsync(
            address: address,
            commands: commands,
            requireEncryption: args.Contains("--encrypt"),
            listen: listen,
            log: Console.Error,
            cancellationToken: token);
        Console.WriteLine(JsonSerializer.Serialize(result, s_jsonOptions));

        return result.AnyResponse
            ? 0
            : 1;
    }

    /// <summary>
    ///  Accepts <c>uart &lt;BLE-address&gt;</c> followed by distinct <c>--encrypt</c>,
    ///  <c>--listen &lt;0-60&gt;</c> and <c>--commands &lt;allow-listed commands&gt;</c> options.
    /// </summary>
    internal static bool IsGattUartArguments(string[] args)
    {
        if (args is not ["uart", var selector, ..] || !TryParseAddress(selector, out _))
        {
            return false;
        }

        HashSet<string> seen = new(StringComparer.Ordinal);
        for (int i = 2; i < args.Length; i++)
        {
            if (!seen.Add(args[i]))
            {
                return false;
            }

            if (args[i] == "--listen")
            {
                if (i + 1 >= args.Length
                    || !int.TryParse(args[++i], NumberStyles.None, CultureInfo.InvariantCulture, out int seconds)
                    || seconds > 60)
                {
                    return false;
                }
            }
            else if (args[i] == "--commands")
            {
                if (i + 1 >= args.Length
                    || SplitCommands(args[++i]) is not { Length: > 0 } commands
                    || !commands.All(GattUartMatrixProbe.IsSafeCommand))
                {
                    return false;
                }
            }
            else if (args[i] != "--encrypt")
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///  Splits a comma-separated command list; the token <c>CR</c> denotes a bare carriage return.
    /// </summary>
    private static string[] SplitCommands(string text)
        => [.. text
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(command => command.Equals("CR", StringComparison.OrdinalIgnoreCase)
                ? ""
                : command.ToUpperInvariant())];

    private static async Task<IReadOnlyList<BluetoothDeviceInfo>> WatchNearbyAsync(
        IBluetoothDeviceScanner scanner,
        CancellationToken token)
    {
        using CancellationTokenSource scan = CancellationTokenSource.CreateLinkedTokenSource(token);
        scan.CancelAfter(TimeSpan.FromSeconds(15));
        Dictionary<string, BluetoothDeviceInfo> devices = new(StringComparer.OrdinalIgnoreCase);

        try
        {
            await foreach (BluetoothDeviceInfo device in scanner.WatchAsync(new() { IncludeClassic = false }, scan.Token))
            {
                string key = string.IsNullOrEmpty(device.Address) ? device.Id : device.Address;
                devices[key] = device;
            }
        }
        catch (OperationCanceledException) when (scan.IsCancellationRequested && !token.IsCancellationRequested)
        {
            // The scan window has ended; report the devices observed so far.
        }

        return [.. devices.Values.OrderBy(device => device.Name, StringComparer.OrdinalIgnoreCase)];
    }

    internal static bool ValidArguments(string[] args)
        => args is ["list"] or ["list", "--nearby"]
            || (args is ["inspect", var selector] && !string.IsNullOrWhiteSpace(selector))
            || (args is ["info", var infoSelector] && !string.IsNullOrWhiteSpace(infoSelector))
            || (args is ["info", var querySelector, "--query", var infoQueries]
                && !string.IsNullOrWhiteSpace(querySelector)
                && SplitQueries(infoQueries) is { Length: > 0 } parsed
                && parsed.All(ElmInfoProbe.IsQueryAllowed))
            || IsBlueDriverArguments(args)
            || IsGattUartArguments(args)
            || IsElm327Arguments(args)
            || (args is ["probe", var target, var service, var write, var notify]
                && !string.IsNullOrWhiteSpace(target)
                && Guid.TryParse(service, out Guid s) && s != Guid.Empty
                && Guid.TryParse(write, out Guid w) && w != Guid.Empty
                && Guid.TryParse(notify, out Guid n) && n != Guid.Empty);

    /// <summary>
    ///  Accepts <c>elm327 &lt;selector&gt; --live</c> followed by distinct <c>--speed-only</c>,
    ///  <c>--classic</c> and <c>--seconds &lt;10-120&gt;</c> options, or
    ///  <c>elm327 --discover --live [--speed-only] [--seconds &lt;10-120&gt;]</c>, which uses the
    ///  production paired discovery across the Bluetooth LE and classic entries.
    /// </summary>
    internal static bool IsElm327Arguments(string[] args)
    {
        if (args is not ["elm327", var selector, "--live", .. var options]
            || string.IsNullOrWhiteSpace(selector))
        {
            return false;
        }

        int secondsIndex = Array.IndexOf(options, "--seconds");
        if (secondsIndex >= 0)
        {
            if (ReadLiveSeconds(args) is null)
            {
                return false;
            }

            options = [.. options.Where((_, index) => index != secondsIndex && index != secondsIndex + 1)];
        }

        if (options.Distinct(StringComparer.Ordinal).Count() != options.Length)
        {
            return false;
        }

        string[] allowed = selector == "--discover"
            ? ["--speed-only"]
            : ["--speed-only", "--classic"];

        return options.All(option => allowed.Contains(option, StringComparer.Ordinal));
    }

    /// <summary>
    ///  Reads the optional <c>--seconds</c> live-measurement duration (10-120 seconds).
    /// </summary>
    private static int? ReadLiveSeconds(string[] args)
    {
        int index = Array.IndexOf(args, "--seconds");

        return index >= 0
            && index + 1 < args.Length
            && Array.LastIndexOf(args, "--seconds") == index
            && int.TryParse(args[index + 1], NumberStyles.None, CultureInfo.InvariantCulture, out int seconds)
            && seconds is >= 10 and <= 120
                ? seconds
                : null;
    }

    private static async Task<int> RunElmLiveAsync(
        BluetoothDeviceInfo? device,
        string[] args,
        CancellationToken cancellationToken)
    {
        Console.Error.WriteLine(
            $"ELM327 live assessment ({device?.Kind.ToString() ?? "paired discovery"}): standard setup + read-only mode 01 PIDs.");
        ElmLiveAssessment result = await ElmLiveProbe.RunAsync(
            device: device,
            speedOnly: args.Contains("--speed-only"),
            duration: TimeSpan.FromSeconds(ReadLiveSeconds(args) ?? 10),
            log: Console.Error,
            cancellationToken: cancellationToken);
        Console.WriteLine(JsonSerializer.Serialize(result, s_jsonOptions));

        return 0;
    }

    /// <summary>
    ///  Accepts <c>bluedriver &lt;selector&gt;</c> followed by any distinct combination of
    ///  <c>--live</c>, <c>--pair</c> and <c>--query &lt;comma-separated read-only requests&gt;</c>.
    /// </summary>
    private static bool IsBlueDriverArguments(string[] args)
    {
        if (args is not ["bluedriver", var selector, ..] || string.IsNullOrWhiteSpace(selector))
        {
            return false;
        }

        HashSet<string> seen = new(StringComparer.Ordinal);
        for (int i = 2; i < args.Length; i++)
        {
            if (!seen.Add(args[i]))
            {
                return false;
            }

            if (args[i] == "--session")
            {
                if (i + 1 >= args.Length
                    || !int.TryParse(args[++i], NumberStyles.None, CultureInfo.InvariantCulture, out int seconds)
                    || seconds is < 5 or > 240)
                {
                    return false;
                }
            }
            else if (args[i] == "--query")
            {
                if (i + 1 >= args.Length)
                {
                    return false;
                }

                string[] queries = SplitQueries(args[++i]);
                if (queries.Length == 0 || !queries.All(query => BlueDriverProbe.IsReadOnlyQuery(query)
                    || BlueDriverProbe.IsProbeToken(query)))
                {
                    return false;
                }
            }
            else if (args[i] is not ("--live" or "--pair" or "--multipid"))
            {
                return false;
            }
        }

        return true;
    }

    private static int? ReadSessionSeconds(string[] args)
    {
        int index = Array.IndexOf(args, "--session");

        return index < 0
            ? null
            : int.Parse(args[index + 1], CultureInfo.InvariantCulture);
    }

    private static string[] ReadQueries(string[] args)
    {
        int index = Array.IndexOf(args, "--query");

        return index < 0
            ? []
            : SplitQueries(args[index + 1]);
    }

    private static string[] SplitQueries(string text)
        => [.. text
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(query => query.ToUpperInvariant())];

    internal static bool TryParseAddress(string text, out ulong address)
    {
        string compact = text.Replace(":", "").Replace("-", "");
        address = 0;
        return compact.Length == 12
            && ulong.TryParse(compact, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out address);
    }

    internal static BluetoothDeviceInfo SelectDevice(IReadOnlyList<BluetoothDeviceInfo> devices, string selector)
    {
        BluetoothDeviceInfo[] matches = devices.Where(device =>
            string.Equals(device.Name, selector, StringComparison.OrdinalIgnoreCase)
            || string.Equals(device.Address, selector, StringComparison.OrdinalIgnoreCase)).ToArray();
        return matches.Length switch
        {
            1 => matches[0],
            0 => throw new InvalidOperationException(
                $"Device '{selector}' was not discovered. Run list --nearby with the adapter powered."),
            _ => throw new InvalidOperationException($"Device name '{selector}' is ambiguous. Use its address from list.")
        };
    }

    internal static BluetoothDeviceProfile SelectEndpoints(BluetoothDeviceProfile inspected,
        Guid serviceUuid, Guid writeUuid, Guid notifyUuid)
    {
        if (serviceUuid == BgxIdentityProbe.ServiceUuid
            && (writeUuid != BgxIdentityProbe.ReceiveUuid || notifyUuid != BgxIdentityProbe.TransmitUuid))
        {
            throw new ArgumentException("BGX requires writes to Peripheral Rx and data notifications from Peripheral Tx, not Rx flow control or Mode.");
        }

        BluetoothGattServiceInfo? service = inspected.GattServices.SingleOrDefault(s => s.Uuid == serviceUuid);
        const BluetoothGattCharacteristicProperties writable =
            BluetoothGattCharacteristicProperties.Write | BluetoothGattCharacteristicProperties.WriteWithoutResponse;
        const BluetoothGattCharacteristicProperties notifiable =
            BluetoothGattCharacteristicProperties.Notify | BluetoothGattCharacteristicProperties.Indicate;
        if (inspected.Device.Kind != BluetoothDeviceKind.LowEnergy
            || service is null
            || !service.Characteristics.Any(c => c.Uuid == writeUuid && (c.Properties & writable) != 0)
            || !service.Characteristics.Any(c => c.Uuid == notifyUuid && (c.Properties & notifiable) != 0))
        {
            throw new ArgumentException("The selected BLE service must contain the specified writable and notifiable endpoints.");
        }

        return inspected with
        {
            TransportVerdict = BluetoothTransportVerdict.LowEnergyUartLike,
            RfcommServiceUuid = null,
            GattServiceUuid = serviceUuid,
            GattWriteCharacteristicUuid = writeUuid,
            GattNotifyCharacteristicUuid = notifyUuid
        };
    }
}
