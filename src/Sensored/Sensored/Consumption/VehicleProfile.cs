using System.Text.Json.Serialization;

namespace Sensored;

/// <summary>
///  Identifies a vehicle independently of the adapter or computer used to connect to it.
/// </summary>
internal sealed record VehicleProfile
{
    [JsonRequired]
    public Guid Id { get; init; } = Guid.NewGuid();

    [JsonRequired]
    public string Name { get; init; } = string.Empty;

    [JsonRequired]
    public string Manufacturer { get; init; } = string.Empty;

    [JsonRequired]
    public string Model { get; init; } = string.Empty;

    public string? Vin { get; init; }

    /// <summary>
    ///  Returns the canonical VIN, or null for a missing or invalid VIN. No vehicle is inferred.
    /// </summary>
    public static string? NormalizeVin(string? vin)
    {
        string? normalized = vin?.Trim().ToUpperInvariant();
        if (normalized is not { Length: 17 })
        {
            return null;
        }

        foreach (char character in normalized)
        {
            if (!(character is >= 'A' and <= 'H'
                or >= 'J' and <= 'N'
                or 'P'
                or >= 'R' and <= 'Z'
                or >= '0' and <= '9'))
            {
                return null;
            }
        }

        return normalized;
    }

    /// <inheritdoc/>
    public override string ToString()
        => Name;
}

/// <summary>
///  Stores a vehicle's fuel baseline, fill history and cumulative session checkpoints across devices.
/// </summary>
internal sealed record VehicleFuelState
{
    [JsonRequired]
    public double? LearnedCapacityLiters { get; init; }

    [JsonRequired]
    public double TankCapacityOverrideLiters { get; init; }

    /// <summary>
    ///  Gets when capacity was learned, overridden or forgotten, not when this snapshot was saved.
    ///  Null preserves compatibility with snapshots written before capacity timestamps existed.
    /// </summary>
    public DateTimeOffset? CapacityUpdatedAt { get; init; }

    /// <summary>
    ///  Gets the most recent fuel observation time, independently of when this snapshot was saved.
    ///  Null preserves compatibility with snapshots written before observation timestamps existed.
    /// </summary>
    public DateTimeOffset? FuelObservedAt { get; init; }

    [JsonRequired]
    public FuelFillDetectorState? Detector { get; init; }

    [JsonRequired]
    public FuelFillEvent? LastDetectedFill { get; init; }

    [JsonRequired]
    public FuelFillReport? PendingReport { get; init; }

    [JsonRequired]
    public FuelFillReport[] Reports { get; init; } = [];

    [JsonRequired]
    public ConsumptionBlock[] Sessions { get; init; } = [];

    [JsonRequired]
    public bool LegacyImported { get; init; }
}
