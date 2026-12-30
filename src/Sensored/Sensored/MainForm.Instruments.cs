using WarpToolkit.WinForms.Sensors.DirectX;

namespace Sensored;

/// <content>Alphabetic speedometer profiles independent of the fusion input selection.</content>
public partial class MainForm
{
    private const string SpeedProfileKey = "Speedometer.Profile";
    private const string LegacySpeedDisplayModeKey = "Speedometer.DisplayMode";
    private const int SpeedProfileCount = 6;

    // Legacy modes were (unit, source): km/h OBD, km/h OBD+GPS, km/h GPS, mph OBD, mph OBD+GPS, mph GPS.
    private static readonly int[] s_legacySpeedModeProfiles = [0, 4, 2, 1, 5, 3];

    private int _speedDisplayMode = 4;

    /// <summary>
    ///  Gets whether the profile shows GPS receiver speed on the outer ring (profiles C and D).
    /// </summary>
    private bool PreferGpsInstrument
        => Volatile.Read(ref _speedDisplayMode) is 2 or 3;

    /// <summary>
    ///  Gets whether the profile shows miles per hour on the outer ring (profiles B, D and F).
    /// </summary>
    private bool MilesOuterRing
        => Volatile.Read(ref _speedDisplayMode) % 2 == 1;

    /// <summary>
    ///  Gets whether the inner ring compares GPS receiver speed in the outer ring's unit (profiles E and F).
    /// </summary>
    private bool CompareGpsOnInnerRing
        => Volatile.Read(ref _speedDisplayMode) >= 4;

    private void InitializeInstrumentModes()
    {
        int profile = _userSettings?.Get(SpeedProfileKey, -1) ?? -1;
        if (profile is < 0 or >= SpeedProfileCount)
        {
            int legacy = _userSettings?.Get(LegacySpeedDisplayModeKey, 1) ?? 1;
            profile = legacy is >= 0 and < SpeedProfileCount
                ? s_legacySpeedModeProfiles[legacy]
                : 4;
        }

        Volatile.Write(ref _speedDisplayMode, profile);
        ApplySpeedModeOptions();
        _speedometer.DisplayModeChangeRequested += OnSpeedModeChangeRequested;
    }

    private void OnSpeedModeChangeRequested(object? sender, EventArgs e)
    {
        Volatile.Write(ref _speedDisplayMode, (_speedDisplayMode + 1) % SpeedProfileCount);
        ApplySpeedModeOptions();
        ResetPerformanceTiming();
        PresentObd();
        _speedometer.ShowModeCaption(_speedometer.DisplayModeLabel);
        _userSettings?.Set(SpeedProfileKey, _speedDisplayMode);
        _userSettings?.Flush();
    }

    private void ApplySpeedModeOptions()
    {
        _speedometer.DisplayUnit = MilesOuterRing
            ? SpeedUnit.MilesPerHour
            : SpeedUnit.KilometersPerHour;
        _speedometer.ShowGpsSpeed = CompareGpsOnInnerRing;
    }

    /// <summary>
    ///  Describes the active profile, for example "E: OBD2 km/h outer / GPS km/h inner".
    /// </summary>
    private void UpdateSpeedModeCaption(bool obdEffective, bool obdBridged = false)
    {
        string outerUnit = MilesOuterRing
            ? "mph"
            : "km/h";
        string otherUnit = MilesOuterRing
            ? "km/h"
            : "mph";
        string outerSource = obdEffective
            ? obdBridged
                ? "OBD2 hold"
                : "OBD2"
            : PreferGpsInstrument
                ? "GPS"
                : "GPS fallback";
        bool compare = CompareGpsOnInnerRing && obdEffective;
        string inner = compare
            ? $"GPS {outerUnit}"
            : $"{outerSource} {otherUnit}";
        _speedometer.SetDisplayModeLabel(
            $"{(char)('A' + _speedDisplayMode)}: {outerSource} {outerUnit} outer / {inner} inner");
    }
}
