using System.Globalization;
using System.Net.Http;
using System.Text.Json;

namespace Sensored;

/// <summary>
///  Derives manufacturer, model and model year from a VIN read over Bluetooth.
///  The manufacturer comes from the offline World Manufacturer Identifier (WMI) table; model and year
///  come from the public NHTSA vPIC VIN decoder when reachable. Lookup failures never block identification.
/// </summary>
internal static class VinDecoder
{
    private const string DecodeUrl = "https://vpic.nhtsa.dot.gov/api/vehicles/DecodeVinValues/{0}?format=json";
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(6);
    private static readonly HttpClient s_http = new() { Timeout = s_timeout };

    private static readonly Dictionary<string, string> s_wmi = new(StringComparer.Ordinal)
    {
        ["AAV"] = "Volkswagen", ["ADM"] = "Opel", ["AFA"] = "Ford",
        ["JA3"] = "Mitsubishi", ["JA4"] = "Mitsubishi", ["JF1"] = "Subaru", ["JF2"] = "Subaru",
        ["JHL"] = "Honda", ["JHM"] = "Honda", ["JM1"] = "Mazda", ["JM3"] = "Mazda", ["JMZ"] = "Mazda",
        ["JN1"] = "Nissan", ["JN8"] = "Nissan", ["JS1"] = "Suzuki", ["JS2"] = "Suzuki", ["JS3"] = "Suzuki",
        ["JT2"] = "Toyota", ["JT3"] = "Toyota", ["JTD"] = "Toyota", ["JTE"] = "Toyota", ["JTH"] = "Lexus",
        ["JTJ"] = "Lexus", ["JTM"] = "Toyota", ["JTN"] = "Toyota", ["JYA"] = "Yamaha",
        ["KL1"] = "Chevrolet", ["KMH"] = "Hyundai", ["KM8"] = "Hyundai", ["KNA"] = "Kia", ["KND"] = "Kia",
        ["LRW"] = "Tesla", ["LVS"] = "Ford", ["LYV"] = "Volvo",
        ["MA3"] = "Suzuki", ["MAL"] = "Hyundai", ["MR0"] = "Toyota",
        ["NMT"] = "Toyota", ["NM0"] = "Ford",
        ["SAJ"] = "Jaguar", ["SAL"] = "Land Rover", ["SAR"] = "Rover", ["SCC"] = "Lotus", ["SCF"] = "Aston Martin",
        ["SHH"] = "Honda", ["SHS"] = "Honda", ["SJN"] = "Nissan", ["TMA"] = "Hyundai", ["TMB"] = "Škoda",
        ["TRU"] = "Audi", ["TSM"] = "Suzuki", ["UU1"] = "Dacia", ["VF1"] = "Renault", ["VF3"] = "Peugeot",
        ["VF7"] = "Citroën", ["VNK"] = "Toyota", ["VR3"] = "Peugeot", ["VSS"] = "SEAT", ["VWV"] = "Volkswagen",
        ["WAU"] = "Audi", ["WA1"] = "Audi", ["WBA"] = "BMW", ["WBS"] = "BMW M", ["WBX"] = "BMW", ["WBY"] = "BMW",
        ["WDB"] = "Mercedes-Benz", ["WDC"] = "Mercedes-Benz", ["WDD"] = "Mercedes-Benz", ["WMW"] = "MINI",
        ["WME"] = "smart", ["WF0"] = "Ford", ["WP0"] = "Porsche", ["WP1"] = "Porsche", ["W0L"] = "Opel",
        ["W0V"] = "Opel", ["WVW"] = "Volkswagen", ["WVG"] = "Volkswagen", ["WV1"] = "Volkswagen",
        ["WV2"] = "Volkswagen", ["W1K"] = "Mercedes-Benz", ["W1N"] = "Mercedes-Benz", ["W1V"] = "Mercedes-Benz",
        ["XTA"] = "Lada", ["YS3"] = "Saab", ["YV1"] = "Volvo", ["YV4"] = "Volvo", ["ZAR"] = "Alfa Romeo",
        ["ZFA"] = "Fiat", ["ZFF"] = "Ferrari", ["ZHW"] = "Lamborghini",
        ["1C3"] = "Chrysler", ["1C4"] = "Jeep", ["1C6"] = "Ram", ["1FA"] = "Ford", ["1FM"] = "Ford",
        ["1FT"] = "Ford", ["1G1"] = "Chevrolet", ["1GC"] = "Chevrolet", ["1GT"] = "GMC", ["1G6"] = "Cadillac",
        ["1HG"] = "Honda", ["1J4"] = "Jeep", ["1LN"] = "Lincoln", ["1N4"] = "Nissan", ["1N6"] = "Nissan",
        ["2C3"] = "Chrysler", ["2FA"] = "Ford", ["2G1"] = "Chevrolet", ["2HG"] = "Honda", ["2HK"] = "Honda",
        ["2T1"] = "Toyota", ["2T3"] = "Toyota", ["3FA"] = "Ford", ["3G1"] = "Chevrolet", ["3HG"] = "Honda",
        ["3N1"] = "Nissan", ["3VW"] = "Volkswagen", ["4S3"] = "Subaru", ["4S4"] = "Subaru", ["4T1"] = "Toyota",
        ["4T3"] = "Toyota", ["5FN"] = "Honda", ["5J6"] = "Honda", ["5NP"] = "Hyundai", ["5TD"] = "Toyota",
        ["5UX"] = "BMW", ["5XY"] = "Kia", ["5YJ"] = "Tesla", ["7SA"] = "Tesla", ["XP7"] = "Tesla"
    };

    /// <summary>
    ///  Returns the manufacturer encoded in the VIN's WMI, or null if the WMI is unknown.
    /// </summary>
    public static string? Manufacturer(string? vin)
        => VehicleProfile.NormalizeVin(vin) is { } normalized && s_wmi.TryGetValue(normalized[..3], out string? name)
            ? name
            : null;

    /// <summary>
    ///  Adds the offline manufacturer and, when the online decoder answers, the model and model year.
    ///  Network, timeout and format failures return the offline result; only caller cancellation propagates.
    /// </summary>
    public static Task<VehicleIdentification> DecodeAsync(VehicleIdentification identity, CancellationToken cancellationToken)
        => DecodeAsync(identity, s_http, cancellationToken);

    internal static async Task<VehicleIdentification> DecodeAsync(
        VehicleIdentification identity,
        HttpClient http,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(identity);
        if (VehicleProfile.NormalizeVin(identity.Vin) is not { } vin)
        {
            return identity;
        }

        VehicleIdentification decoded = identity with { Manufacturer = identity.Manufacturer ?? Manufacturer(vin) };
        try
        {
            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(s_timeout);
            using HttpResponseMessage response = await http.GetAsync(
                string.Format(CultureInfo.InvariantCulture, DecodeUrl, vin), timeout.Token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            await using Stream stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            using JsonDocument document = await JsonDocument.ParseAsync(stream, cancellationToken: timeout.Token).ConfigureAwait(false);
            decoded = Apply(decoded, document.RootElement);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested
            && exception is HttpRequestException or OperationCanceledException or JsonException
                or InvalidOperationException or KeyNotFoundException or IOException)
        {
        }

        return decoded with { Status = Describe(decoded) };
    }

    private static VehicleIdentification Apply(VehicleIdentification identity, JsonElement root)
    {
        if (!root.TryGetProperty("Results", out JsonElement results)
            || results.ValueKind != JsonValueKind.Array
            || results.GetArrayLength() == 0)
        {
            return identity;
        }

        JsonElement result = results[0];
        string? make = Text(result, "Make");
        string? model = Text(result, "Model");
        int? year = int.TryParse(Text(result, "ModelYear"), NumberStyles.None, CultureInfo.InvariantCulture, out int parsed)
            && parsed is >= 1980 and <= 2100 ? parsed : null;

        return identity with
        {
            Manufacturer = identity.Manufacturer ?? FormatMake(make),
            Model = model ?? identity.Model,
            ModelYear = year ?? identity.ModelYear
        };
    }

    private static string? Text(JsonElement element, string name)
        => element.TryGetProperty(name, out JsonElement value)
            && value.ValueKind == JsonValueKind.String
            && value.GetString()?.Trim() is { Length: > 0 } text
                ? text
                : null;

    private static string? FormatMake(string? make)
        => make is null || make.Length <= 3
            ? make
            : CultureInfo.InvariantCulture.TextInfo.ToTitleCase(make.ToLowerInvariant());

    private static string Describe(VehicleIdentification identity)
        => (identity.Manufacturer, identity.Model) switch
        {
            ({ }, { }) => "VIN, manufacturer and model identified over Bluetooth.",
            ({ }, null) => "VIN and manufacturer identified over Bluetooth; the model could not be decoded. Choose or create a car profile.",
            _ => "VIN received over Bluetooth, but manufacturer and model could not be decoded. Choose or create a car profile."
        };
}
