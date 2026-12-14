using System.Globalization;
using System.Text;

namespace Sensored;

/// <summary>
///  Contains read-only vehicle identification, independent of the Bluetooth adapter's identity.
/// </summary>
internal sealed record VehicleIdentification(string? Vin, string Status)
{
    /// <summary>Gets the manufacturer decoded from the Bluetooth-read VIN, if known.</summary>
    public string? Manufacturer { get; init; }

    /// <summary>Gets the model decoded from the Bluetooth-read VIN, if known.</summary>
    public string? Model { get; init; }

    /// <summary>Gets the model year decoded from the Bluetooth-read VIN, if known.</summary>
    public int? ModelYear { get; init; }

    /// <summary>Gets whether VIN, manufacturer and model are all known, so no manual input is needed.</summary>
    public bool IsComplete
        => Vin is not null && !string.IsNullOrWhiteSpace(Manufacturer) && !string.IsNullOrWhiteSpace(Model);

    /// <summary>Gets a profile name such as "2012 Honda Accord", or null without manufacturer and model.</summary>
    public string? SuggestedName
        => string.Join(' ', new[] { ModelYear?.ToString(CultureInfo.InvariantCulture), Manufacturer, Model }
            .Where(part => !string.IsNullOrWhiteSpace(part))) is { Length: > 0 } name
            && (Manufacturer is not null || Model is not null)
                ? name
                : null;

    /// <summary>
    ///  Decodes a Mode 09 PID 02 reply, keeping ISO-TP streams from different ECUs separate.
    /// </summary>
    internal static VehicleIdentification Parse(string response)
    {
        Dictionary<string, List<byte>> streams = [];
        Dictionary<string, int> lengths = [];
        Dictionary<string, int> sequences = [];
        foreach (string line in response.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] tokens = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length < 2 || tokens[0].Length is not (3 or 8)
                || !uint.TryParse(tokens[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _))
            {
                continue;
            }

            string ecu = tokens[0];
            List<byte> bytes = [];
            int payloadStart = tokens[1].Length == 1 && tokens[1][0] is >= '0' and <= '8' ? 2 : 1;
            foreach (string token in tokens.Skip(payloadStart))
            {
                if (token.Length != 2 || !byte.TryParse(token, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte value))
                {
                    throw new FormatException("Invalid byte in the vehicle identification reply.");
                }

                bytes.Add(value);
            }

            // Some adapters include a CAN DLC before the ISO-TP frame.
            if (bytes.Count == 9 && bytes[0] == 8)
            {
                bytes.RemoveAt(0);
            }

            if (bytes.Count < 2)
            {
                continue;
            }

            int kind = bytes[0] >> 4;
            if (kind == 1)
            {
                if (streams.ContainsKey(ecu))
                {
                    throw new FormatException("Duplicate vehicle identification first frame.");
                }

                lengths[ecu] = ((bytes[0] & 15) << 8) | bytes[1];
                streams[ecu] = [.. bytes.Skip(2)];
                sequences[ecu] = 1;
            }
            else if (kind == 2 && streams.TryGetValue(ecu, out List<byte>? stream))
            {
                if ((bytes[0] & 15) != sequences[ecu])
                {
                    throw new FormatException("Out-of-order vehicle identification frame.");
                }

                sequences[ecu] = (sequences[ecu] + 1) & 15;
                stream.AddRange(bytes.Skip(1));
            }
            else if (kind == 0 && bytes[0] <= bytes.Count - 1)
            {
                lengths[ecu] = bytes[0];
                streams[ecu] = [.. bytes.Skip(1).Take(bytes[0])];
            }
        }

        HashSet<string> vins = new(StringComparer.Ordinal);
        foreach ((string ecu, List<byte> bytes) in streams)
        {
            int length = lengths[ecu];
            if (bytes.Count < length || length != 20 || bytes[0] != 0x49 || bytes[1] != 0x02 || bytes[2] != 1)
            {
                continue;
            }

            string? vin = VehicleProfile.NormalizeVin(Encoding.ASCII.GetString(bytes.Skip(3).Take(17).ToArray()));
            if (vin is not null)
            {
                vins.Add(vin);
            }
        }

        if (vins.Count > 1)
        {
            return new(null, "ECUs reported different VINs; choose the car manually.");
        }

        return vins.Count == 1
            ? new(vins.Single(), "VIN received over Bluetooth. Manufacturer and model require confirmation.")
            : new(null, "The vehicle did not supply a valid VIN; choose or create a car profile.");
    }
}
