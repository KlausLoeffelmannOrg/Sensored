using ObdAdapterProbe;
using WarpToolkit.Windows.Bluetooth;
using WarpToolkit.Sensors;

namespace FusionGauges.Tests;

public sealed class ObdAdapterProbeTests
{
    [Fact]
    public void SerialProbeRequiresAnExplicitPortAndTemporaryMode()
    {
        Assert.True(SerialProbe.TryParse(["gps", "COM6"], out SerialNmeaGpsSourceOptions? passive, out _));
        Assert.NotNull(passive);
        Assert.False(passive.AllowReceiverCommandsThisSession);
        Assert.False(SerialProbe.TryParse(["gps", "auto", "--temporary", "gps", "100"], out _, out _));
        Assert.False(SerialProbe.TryParse(["gps", "COM6", "--temporary", "gps", "50"], out _, out _));
        Assert.True(SerialProbe.TryParse(["gps", "COM6", "--temporary", "glonass", "auto", "--seconds", "60"],
            out SerialNmeaGpsSourceOptions? active, out int seconds));
        Assert.NotNull(active);
        Assert.True(active.AllowReceiverCommandsThisSession);
        Assert.Equal(SerialGnssProfile.Glonass, active.GnssProfile);
        Assert.Equal(60, seconds);
    }

    [Fact]
    public void ProbeRequiresExplicitValidEndpoints()
    {
        Assert.False(Program.ValidArguments(["probe", "BlueDriver"]));
        Assert.False(Program.ValidArguments(["probe", "BlueDriver", "bad", "bad", "bad"]));
        Assert.True(Program.ValidArguments(["inspect", "BlueDriver-E1D8"]));
        Assert.True(Program.ValidArguments(["list", "--nearby"]));
        Assert.False(Program.ValidArguments(["list", "--nearby", "anything"]));
    }

    [Fact]
    public void DuplicateNamesRequireAddressSelection()
    {
        BluetoothDeviceInfo first = Device("first");
        BluetoothDeviceInfo second = Device("second");
        Assert.Throws<InvalidOperationException>(() => Program.SelectDevice([first, second], first.Name));
        Assert.Same(second, Program.SelectDevice([first, second], "second"));
    }

    [Fact]
    public void EndpointsMustBelongToTheSelectedServiceAndSupportTheirOperations()
    {
        Guid service = Guid.NewGuid(), write = Guid.NewGuid(), notify = Guid.NewGuid();
        BluetoothDeviceProfile profile = new(Device("address"), [],
            [new(service, [new(write, BluetoothGattCharacteristicProperties.Write),
                new(notify, BluetoothGattCharacteristicProperties.Read)], false)],
            BluetoothTransportVerdict.Unknown);
        Assert.Throws<ArgumentException>(() => Program.SelectEndpoints(profile, service, write, notify));
        profile = profile with
        {
            GattServices = [new(service, [new(write, BluetoothGattCharacteristicProperties.WriteWithoutResponse),
                new(notify, BluetoothGattCharacteristicProperties.Indicate)], false)]
        };
        Assert.Throws<ArgumentException>(() => Program.SelectEndpoints(profile, Guid.NewGuid(), write, notify));
        Assert.Equal(notify, Program.SelectEndpoints(profile, service, write, notify).GattNotifyCharacteristicUuid);
    }

    [Theory]
    [InlineData("a9da6040-0823-4995-94ec-9ce41ca28833")]
    [InlineData("75a9f022-af03-4e41-b4bc-9de90a47d50b")]
    public void BgxFlowControlAndModeCannotBeUsedAsDataNotifications(string notify)
    {
        BluetoothDeviceProfile profile = new(Device("address"), [], [], BluetoothTransportVerdict.Unknown);
        Assert.Throws<ArgumentException>(() => Program.SelectEndpoints(profile,
            BgxIdentityProbe.ServiceUuid, BgxIdentityProbe.ReceiveUuid, Guid.Parse(notify)));
    }

    [Theory]
    [InlineData("5C:C7:C1:02:E1:D8", true)]
    [InlineData("5cc7c102e1d8", true)]
    [InlineData("BlueDriver-E1D8", false)]
    [InlineData("GG:C7:C1:02:E1:D8", false)]
    public void BleAddressSelectorsBypassDiscovery(string selector, bool expected)
        => Assert.Equal(expected, Program.TryParseAddress(selector, out _));

    [Fact]
    public void IdentityIsFramedAcrossNotificationsNotByPacketBoundaries()
    {
        ElmIdentityProbe parser = new();
        Assert.Null(parser.Append("ATI\rEL"u8));
        Assert.Null(parser.Append("M327 v1.5\r"u8));
        Assert.Equal("ATI\rELM327 v1.5", parser.Append(">"u8));
    }

    [Theory]
    [InlineData("?\r>")]
    [InlineData("OK\r>")]
    [InlineData("ATI\r>")]
    [InlineData("NOT ELM327\r>")]
    public void PromptAloneDoesNotEstablishIdentity(string response)
        => Assert.Throws<FormatException>(() => new ElmIdentityProbe().Append(System.Text.Encoding.ASCII.GetBytes(response)));

    [Fact]
    public void BinaryAndOversizedResponsesAreRejected()
    {
        Assert.Throws<FormatException>(() => new ElmIdentityProbe().Append([0x80]));
        Assert.Throws<FormatException>(() => new ElmIdentityProbe().Append([0x19, 0x0d, 0x3e]));
        Assert.Throws<FormatException>(() => new ElmIdentityProbe().Append(new byte[16385].Select(_ => (byte)'A').ToArray()));
    }

    [Fact]
    public void ObservedBlueDriverReplyToAtiDecodesToUnknownCommandPrompt()
    {
        byte[] decoded = BlueDriverCodec.Transform([0x19, 0x0D, 0x3E]);
        Assert.Equal("?", new BlueDriverResponseFramer().Append(decoded));
    }

    [Fact]
    public void BlueDriverCommandsAreXorEncodedExceptCarriageReturnAndPrompt()
    {
        byte[] wire = BlueDriverCodec.EncodeCommand("LMI");
        Assert.Equal(new byte[] { (byte)'L' ^ 0x26, (byte)'M' ^ 0x26, (byte)'I' ^ 0x26, 0x0D }, wire);
        Assert.Equal("LMI\r"u8.ToArray(), BlueDriverCodec.Transform(wire));
    }

    [Fact]
    public void BlueDriverResponsesAreFramedAcrossFragments()
    {
        BlueDriverResponseFramer framer = new();
        Assert.Null(framer.Append(BlueDriverCodec.Transform(BlueDriverCodec.Transform("OSAPI v2"u8))));
        Assert.Equal("OSAPI v2.60\rOK", framer.Append(".60\rOK\r>"u8));
        Assert.Throws<FormatException>(() => framer.Append([0x80]));
    }

    [Theory]
    [InlineData("010D", "3C", "60 km/h")]
    [InlineData("010C", "0F 80", "992 rpm")]
    [InlineData("010C", "41 0C 0F 80", "992 rpm")]
    [InlineData("010C", "010C\r410C0F80", "992 rpm")]
    [InlineData("010C", "010C", "undecoded: '010C'")]
    [InlineData("0105", "5A", "50 °C coolant")]
    [InlineData("015E", "41 5E 00 28", "2 L/h")]
    [InlineData("010D", "NO DATA", "undecoded: 'NO DATA'")]
    public void BlueDriverPidResponsesDecodeStandardFormulas(string pid, string response, string expected)
        => Assert.Equal(expected, BlueDriverPid.Describe(pid, response));

    [Fact]
    public void BlueDriverSupportPageUnionsValidBitmapsFromMultipleLines()
    {
        Assert.Equal(new byte[] { 0x21, 0x22, 0x3F, 0x40 },
            BlueDriverPid.ReadSupportPage(0x20, "0120\r41 20 80 00 00 01\r40000002\rNO DATA"));
        Assert.Empty(BlueDriverPid.ReadSupportPage(0x20, "00 00 00 00")!);
        Assert.Null(BlueDriverPid.ReadSupportPage(0x20, "41 00 80 00 00 01\rNO DATA"));
    }

    [Fact]
    public void BlueDriverCommandAcceptsOnlyOptionalLiveAndPairFlags()
    {
        Assert.True(Program.ValidArguments(["bluedriver", "5C:C7:C1:02:E1:D8"]));
        Assert.True(Program.ValidArguments(["bluedriver", "5C:C7:C1:02:E1:D8", "--live"]));
        Assert.True(Program.ValidArguments(["bluedriver", "90:1F:09:B0:79:9A", "--pair"]));
        Assert.True(Program.ValidArguments(["bluedriver", "90:1F:09:B0:79:9A", "--pair", "--live"]));
        Assert.True(Program.ValidArguments(["bluedriver", "90:1F:09:B0:79:9A", "--live", "--pair"]));
        Assert.False(Program.ValidArguments(["bluedriver", "90:1F:09:B0:79:9A", "--pair", "--pair"]));
        Assert.False(Program.ValidArguments(["bluedriver", " ", "--pair"]));
        Assert.False(Program.ValidArguments(["bluedriver", "5C:C7:C1:02:E1:D8", "--reset"]));
        Assert.False(Program.ValidArguments(["bluedriver", " "]));
    }

    [Theory]
    [InlineData("0902,221E1C,22F45C", true)]
    [InlineData("010D", true)]
    [InlineData("04", false)]
    [InlineData("2E1E1C00", false)]
    [InlineData("1003", false)]
    [InlineData("221E1", false)]
    [InlineData("31010203", false)]
    [InlineData("", false)]
    public void BlueDriverQueriesAcceptOnlyReadOnlyServices(string queries, bool expected)
        => Assert.Equal(expected, Program.ValidArguments(["bluedriver", "90:1F:09:B0:79:9A", "--query", queries]));

    [Theory]
    [InlineData("90", true)]
    [InlineData("4", false)]
    [InlineData("241", false)]
    [InlineData("x", false)]
    public void BlueDriverSessionRequiresABoundedDuration(string seconds, bool expected)
        => Assert.Equal(expected, Program.ValidArguments(["bluedriver", "90:1F:09:B0:79:9A", "--session", seconds]));

    [Theory]
    [InlineData("221E1C", "621E1C05A0", "positive, data 05A0")]
    [InlineData("221E1C", "7E8 05 62 1E 1C 05 A0", "positive, data 05A0")]
    [InlineData("221310", "7F2231", "negative, NRC 0x31")]
    [InlineData("0902", "014\r0: 49 02 01 31 46 54\r1: 46 57", "positive, data 013146544657")]
    [InlineData("22F45C", "NO DATA", "undecoded: 'NO DATA'")]
    public void BlueDriverRawRepliesAreClassified(string request, string response, string expected)
        => Assert.Equal(expected, BlueDriverPid.DescribeRaw(request, response));

    [Fact]
    public void Elm327LiveAssessmentRequiresExplicitLiveFlag()
    {
        Assert.True(Program.ValidArguments(["elm327", "OBDII", "--live"]));
        Assert.True(Program.ValidArguments(["elm327", "OBDII", "--live", "--speed-only"]));
        Assert.True(Program.ValidArguments(["elm327", "00:10:CC:4F:36:03", "--live", "--classic", "--speed-only"]));
        Assert.True(Program.ValidArguments(["elm327", "--discover", "--live"]));
        Assert.False(Program.ValidArguments(["elm327", "--discover", "--live", "--classic"]));
        Assert.False(Program.ValidArguments(["elm327", "OBDII", "--live", "--classic", "--classic"]));
        Assert.False(Program.ValidArguments(["elm327", "OBDII"]));
        Assert.False(Program.ValidArguments(["elm327", "OBDII", "--reset"]));
        Assert.False(Program.ValidArguments(["elm327", " ", "--live"]));
        Assert.True(Program.ValidArguments(["elm327", "IOS-Vlink", "--live", "--seconds", "15"]));
        Assert.True(Program.ValidArguments(["elm327", "--discover", "--live", "--seconds", "120", "--speed-only"]));
        Assert.False(Program.ValidArguments(["elm327", "IOS-Vlink", "--live", "--seconds", "9"]));
        Assert.False(Program.ValidArguments(["elm327", "IOS-Vlink", "--live", "--seconds"]));
        Assert.False(Program.ValidArguments(["elm327", "IOS-Vlink", "--live", "--seconds", "15", "--seconds", "20"]));
    }

    [Theory]
    [InlineData("010C0D0F1011,0902,221E1C,ATSH7E0,ATSH7DF,ATDP", true)]
    [InlineData("0180", true)]
    [InlineData("04", false)]
    [InlineData("010C0D0F10110405", false)]
    [InlineData("ATSH7E8", false)]
    [InlineData("2E1E1C00", false)]
    [InlineData("", false)]
    public void InfoQueriesAcceptOnlyReadOnlyRequests(string queries, bool expected)
        => Assert.Equal(expected, Program.ValidArguments(["info", "41:42:86:9B:78:3D", "--query", queries]));

    [Fact]
    public void Elm327AssessmentWaitsForEveryPolledMetricButNotUnsupportedBatteryPower()
    {
        ObdMetric unsupported = new(null, null, ObdReadingStatus.Unsupported);
        ObdReadings readings = new(unsupported, unsupported, unsupported, unsupported)
        {
            FuelLevel = unsupported,
            Voltage = unsupported,
            AmbientTemperature = unsupported,
            ActualThrottle = unsupported,
            EngineLoad = unsupported
        };
        Assert.False(ElmLiveProbe.HasCompleteTelemetry(readings));
        Assert.True(ElmLiveProbe.HasCompleteTelemetry(readings with { Battery = unsupported }));
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("ATI", true)]
    [InlineData("0100", true)]
    [InlineData("010D1", true)]
    [InlineData("0902", true)]
    [InlineData("04", false)]
    [InlineData("0400", false)]
    [InlineData("221E1C", false)]
    [InlineData("ATMA", false)]
    [InlineData("ATPB9106", false)]
    [InlineData("STM", false)]
    public void GattUartMatrixOnlySendsReadOnlyCommands(string command, bool expected)
        => Assert.Equal(expected, GattUartMatrixProbe.IsSafeCommand(command));

    [Fact]
    public void GattUartMatrixValidatesArguments()
    {
        Assert.True(Program.ValidArguments(["uart", "41:3B:18:CA:39:A9"]));
        Assert.True(Program.ValidArguments(["uart", "41:3B:18:CA:39:A9", "--encrypt", "--listen", "4", "--commands", "CR,ATI,0100"]));
        Assert.False(Program.ValidArguments(["uart", "AD20-13303"]));
        Assert.False(Program.ValidArguments(["uart", "41:3B:18:CA:39:A9", "--listen", "61"]));
        Assert.False(Program.ValidArguments(["uart", "41:3B:18:CA:39:A9", "--commands", "ATI,04"]));
        Assert.False(Program.ValidArguments(["uart", "41:3B:18:CA:39:A9", "--encrypt", "--encrypt"]));
    }

    [Fact]
    public void GattUartMatrixChunksToTheNegotiatedAttPayload()
    {
        IReadOnlyList<byte[]> chunks = GattUartMatrixProbe.Chunk(new byte[45], maxPduSize: 23);

        Assert.Equal([20, 20, 5], chunks.Select(chunk => chunk.Length));
        Assert.Single(GattUartMatrixProbe.Chunk(new byte[45], maxPduSize: 251));
    }

    [Theory]
    [InlineData("", nameof(ElmResponseKind.None))]
    [InlineData("\xFF\x01", nameof(ElmResponseKind.Binary))]
    [InlineData("ELM327 v1.5", nameof(ElmResponseKind.Incomplete))]
    [InlineData("\0ELM327 v1.5\r\r>", nameof(ElmResponseKind.Identity))]
    [InlineData("OK\r\r>", nameof(ElmResponseKind.Ok))]
    [InlineData("?\r\r>", nameof(ElmResponseKind.Unknown))]
    [InlineData("SEARCHING...\rNO DATA\r\r>", nameof(ElmResponseKind.NoData))]
    [InlineData("BUS INIT: ...OK\r41 00 BE 3E B8 13\r\r>", nameof(ElmResponseKind.Data))]
    [InlineData("BUS INIT: ...ERROR\r\r>", nameof(ElmResponseKind.BusError))]
    [InlineData("12.4V\r\r>", nameof(ElmResponseKind.Text))]
    public void ElmResponseClassifierRecognizesAdapterStates(string raw, string expected)
        => Assert.Equal(expected, ElmResponseClassifier.Classify(raw).ToString());

    private static BluetoothDeviceInfo Device(string address)
        => new(address, "BlueDriver", address, BluetoothDeviceKind.LowEnergy, true, null, []);
}
