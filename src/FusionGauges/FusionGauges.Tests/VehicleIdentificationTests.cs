using Sensored;

namespace Sensored.Tests;

public sealed class VehicleIdentificationTests
{
    private const string Reply = "7E8 10 14 49 02 01 31 48 47\r7E8 21 43 4D 38 32 36 33 33\r7E8 22 41 30 30 34 33 35 32";

    [Theory]
    [InlineData("7E8")]
    [InlineData("18DAF110")]
    public void IsoTpVinIsReassembledFromOneEcu(string responder)
    {
        VehicleIdentification identity = VehicleIdentification.Parse("0902\rSEARCHING...\r" + Reply.Replace("7E8", responder));
        Assert.Equal("1HGCM82633A004352", identity.Vin);
        Assert.Contains("Manufacturer and model", identity.Status);
    }

    [Fact]
    public void CanDataLengthCodesDoNotBecomeVinBytes()
    {
        Assert.Equal("1HGCM82633A004352", VehicleIdentification.Parse(Reply.Replace("7E8 ", "7E8 8 ")).Vin);
        Assert.Equal("1HGCM82633A004352", VehicleIdentification.Parse(Reply.Replace("7E8 ", "7E8 08 ")).Vin);
    }

    [Theory]
    [InlineData("NO DATA")]
    [InlineData("?")]
    [InlineData("7E8 10 14 49 02 01 31 48 47\r7E8 21 43 4D 38 32 36 33 33")]
    [InlineData("7E8 10 14 49 02 01 31 48 47\r7E9 21 43 4D 38 32 36 33 33\r7E9 22 41 30 30 34 33 35 32")]
    public void MissingOrIncompleteVinRequiresManualSelection(string response)
    {
        VehicleIdentification identity = VehicleIdentification.Parse(response);
        Assert.Null(identity.Vin);
        Assert.Contains("choose", identity.Status, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ConflictingEcuIdentitiesAreNotGuessed()
    {
        string other = Reply.Replace("7E8", "7E9").Replace("41 30 30 34 33 35 32", "41 30 30 34 33 35 33");
        VehicleIdentification identity = VehicleIdentification.Parse(Reply + "\r" + other);
        Assert.Null(identity.Vin);
        Assert.Contains("different VINs", identity.Status);
    }

    [Fact]
    public void MissingOrDuplicatedConsecutiveFrameIsRejected()
    {
        Assert.Throws<FormatException>(() => VehicleIdentification.Parse(Reply.Replace("7E8 21", "7E8 22")));
        Assert.Throws<FormatException>(() => VehicleIdentification.Parse(Reply + "\r7E8 22 41 30 30 34 33 35 32"));
    }

    [Fact]
    public async Task VinDecoderAddsManufacturerModelAndYear()
    {
        using HttpClient http = new(new Handler(_ => new(System.Net.HttpStatusCode.OK)
        {
            Content = new StringContent("""{"Results":[{"Make":"HONDA","Model":"Accord","ModelYear":"2003"}]}""")
        }));
        VehicleIdentification identity = await VinDecoder.DecodeAsync(new("1HGCM82633A004352", "read"), http, CancellationToken.None);
        Assert.Equal(("Honda", "Accord", 2003), (identity.Manufacturer, identity.Model, identity.ModelYear));
        Assert.True(identity.IsComplete);
        Assert.Equal("2003 Honda Accord", identity.SuggestedName);
    }

    [Fact]
    public async Task OfflineVinDecodingStillSuppliesTheManufacturerButRequiresTheModel()
    {
        using HttpClient http = new(new Handler(_ => throw new HttpRequestException("offline")));
        VehicleIdentification identity = await VinDecoder.DecodeAsync(new("WVWZZZ1KZ6W000001", "read"), http, CancellationToken.None);
        Assert.Equal("Volkswagen", identity.Manufacturer);
        Assert.Null(identity.Model);
        Assert.False(identity.IsComplete);
        Assert.Contains("Choose or create", identity.Status);
    }

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(respond(request));
    }
}
