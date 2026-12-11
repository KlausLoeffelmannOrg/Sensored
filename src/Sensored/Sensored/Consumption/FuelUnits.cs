using System.Globalization;
using WarpToolkit.WinForms.DirectX.Gauges;

namespace Sensored;

/// <summary>
///  Converts and formats fuel volumes and fuel economy for the selected fuel unit.
/// </summary>
internal static class FuelUnits
{
    /// <summary>
    ///  Gets the number of liters in one US gallon.
    /// </summary>
    internal const double LitersPerUsGallon = 3.785411784d;

    /// <summary>
    ///  Gets the number of kilometers in one statute mile.
    /// </summary>
    internal const double KilometersPerMile = 1.609344d;

    /// <summary>
    ///  Gets the fixed one-decimal format whose decimal points align when right-aligned.
    /// </summary>
    internal const string VolumeFormat = "##0.0";

    /// <summary>
    ///  Gets the next unit in the % → gal → L cycle.
    /// </summary>
    internal static D2DFuelUnit Next(D2DFuelUnit unit)
        => unit switch
        {
            D2DFuelUnit.Percent => D2DFuelUnit.UsGallons,
            D2DFuelUnit.UsGallons => D2DFuelUnit.Liters,
            _ => D2DFuelUnit.Percent
        };

    /// <summary>
    ///  Gets the short unit symbol shown next to a volume.
    /// </summary>
    internal static string VolumeSymbol(D2DFuelUnit unit)
        => unit == D2DFuelUnit.UsGallons
            ? "gal"
            : "L";

    /// <summary>
    ///  Gets the unit symbol of the economy figure that matches <paramref name="unit"/>.
    /// </summary>
    internal static string EconomySymbol(D2DFuelUnit unit)
        => unit == D2DFuelUnit.UsGallons
            ? "mpg"
            : "L/100 km";

    /// <summary>
    ///  Converts liters into the volume unit; percent mode uses liters.
    /// </summary>
    internal static double FromLiters(double liters, D2DFuelUnit unit)
        => unit == D2DFuelUnit.UsGallons
            ? liters / LitersPerUsGallon
            : liters;

    /// <summary>
    ///  Converts a volume in <paramref name="unit"/> into liters; percent mode is treated as liters.
    /// </summary>
    internal static double ToLiters(double volume, D2DFuelUnit unit)
        => unit == D2DFuelUnit.UsGallons
            ? volume * LitersPerUsGallon
            : volume;

    /// <summary>
    ///  Calculates fuel economy as L/100 km, or US mpg for gallons; NaN without usable distance or fuel.
    /// </summary>
    internal static double Economy(double liters, double kilometers, D2DFuelUnit unit)
    {
        if (!double.IsFinite(liters) || !double.IsFinite(kilometers) || kilometers < 0.1d || liters < 0d)
        {
            return double.NaN;
        }

        if (unit != D2DFuelUnit.UsGallons)
        {
            return liters * 100d / kilometers;
        }

        return liters <= 0d
            ? double.NaN
            : kilometers / KilometersPerMile / (liters / LitersPerUsGallon);
    }

    /// <summary>
    ///  Formats a value as <c>##0.0</c>, or <c>---</c> when unavailable.
    /// </summary>
    internal static string Format(double value)
        => double.IsFinite(value)
            ? value.ToString(VolumeFormat, CultureInfo.CurrentCulture)
            : "---";
}
