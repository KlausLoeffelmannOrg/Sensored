using System.Globalization;
using WarpToolkit.ComponentModel;
using WarpToolkit.WinForms.DirectX.Gauges;

namespace Sensored.TabViews;

/// <summary>
///  Shows the session's fuel use, economy, driving style and battery operation with a block histogram.
/// </summary>
/// <remarks>
///  <para>
///   The summary column and the histogram share a <see cref="SplitContainer"/>. The summary column keeps
///   its width when the tab grows; the user's chosen width is persisted in 96-DPI logical pixels under
///   <see cref="DemoSettings.ConsumptionSummaryWidthKey"/>.
///  </para>
/// </remarks>
public partial class ConsumptionTabView : UserControl
{
    private const int FuelInTankRow = 0;
    private const int TankCapacityRow = 1;
    private const int FuelUsedRow = 2;
    private const int DistanceRow = 3;
    private const int EconomyRow = 4;
    private const int SportinessRow = 5;
    private const int BatteryDriveRow = 6;
    private const int SourceRow = 7;
    private const int CarProfileRow = 8;
    private const int VinRow = 9;
    private const int FolderRow = 10;
    private const int LogicalDpi = 96;
    private const int GraphMinimumLines = 12;

    private static readonly string[] s_valueSamples =
    [
        FuelUnits.Format(8888.8d),
        "Fuel level",
        "Engine off"
    ];

    private static readonly string[] s_unitSamples =
    [
        "L/100 km",
        "mpg",
        "min"
    ];

    private readonly Label[] _values;
    private readonly Label?[] _units;
    private readonly bool _initialized;
    private IUserSettingsService? _settings;
    private bool _userMovingSplitter;
    private bool _liveEconomyShown;
    private int? _pendingLogicalWidth;

    /// <summary>
    ///  Initializes a new instance of the <see cref="ConsumptionTabView"/> class.
    /// </summary>
    public ConsumptionTabView()
    {
        InitializeComponent();

        _values =
        [
            _fuelInTankValue,
            _tankCapacityValue,
            _fuelUsedValue,
            _distanceValue,
            _economyValue,
            _sportinessValue,
            _batteryDriveValue,
            _sourceValue,
            _carProfileValue,
            _vinValue,
            _folderValue
        ];

        _units =
        [
            _fuelInTankUnit,
            _tankCapacityUnit,
            _fuelUsedUnit,
            _distanceUnit,
            _economyUnit,
            _sportinessUnit,
            _batteryDriveUnit,
            null,
            null,
            null,
            null
        ];

        _initialized = true;
        UpdateSplitLimits();
    }

    /// <summary>
    ///  Gets the summary column width in 96-DPI logical pixels.
    /// </summary>
    internal int LogicalSummaryWidth
        => (int)Math.Round(_split.SplitterDistance * (double)LogicalDpi / DeviceDpi);

    /// <summary>
    ///  Gets the number of histogram blocks.
    /// </summary>
    internal int HistogramBlockCount
        => _histogram.BlockCount;

    /// <summary>
    ///  Connects the per-user settings, restores the saved summary column width and saves later
    ///  user changes of the splitter.
    /// </summary>
    /// <param name="settings">The settings service, or <see langword="null"/> to disable persistence.</param>
    internal void AttachSettings(IUserSettingsService? settings)
    {
        _settings = settings;

        if (settings is not null
            && settings.TryGet(DemoSettings.ConsumptionSummaryWidthKey, out int logicalWidth))
        {
            _pendingLogicalWidth = logicalWidth;
            ApplyPendingSummaryWidth();
        }
    }

    /// <summary>
    ///  Applies a summary column width given in 96-DPI logical pixels, clamped to the readable range.
    /// </summary>
    /// <param name="logicalWidth">The width at 96 DPI.</param>
    /// <returns>
    ///  <see langword="true"/> when the width was applied; <see langword="false"/> for a non-positive
    ///  width or a container too narrow to honor both panel minimums.
    /// </returns>
    internal bool TryRestoreSummaryWidth(int logicalWidth)
    {
        int maximum = _split.Width - _split.SplitterWidth - _split.Panel2MinSize;

        if (logicalWidth <= 0 || maximum < _split.Panel1MinSize)
        {
            return false;
        }

        int deviceWidth = (int)Math.Round(logicalWidth * (double)DeviceDpi / LogicalDpi);
        _split.SplitterDistance = Math.Clamp(deviceWidth, _split.Panel1MinSize, maximum);

        return true;
    }

    /// <summary>
    ///  Shows the car receiving fuel data, or clears stale readings when no car is selected.
    /// </summary>
    internal void PresentProfile(VehicleProfile? profile, string? folder)
    {
        if (profile is null)
        {
            for (int row = 0; row <= SourceRow; row++)
            {
                SetRow(row, "---", string.Empty);
            }
        }

        SetRow(
            row: CarProfileRow,
            value: profile is null
                ? "Choose a car in Options > Fuel"
                : $"{profile.Name} ({profile.Manufacturer} {profile.Model})",
            unit: string.Empty);

        SetRow(VinRow, profile?.Vin ?? "Not available", string.Empty);
        SetRow(FolderRow, folder ?? "Choose a OneDrive folder in Options > Fuel", string.Empty);
        UpdateSplitLimits();
    }

    /// <summary>
    ///  Gets the displayed value of a summary row, for tests and accessibility checks.
    /// </summary>
    internal string SummaryValue(int row)
        => _values[row].Text;

    /// <summary>
    ///  Shows the live instantaneous economy readout at the top of the summary column.
    /// </summary>
    /// <param name="economy">The current economy, or NaN while it cannot be computed.</param>
    /// <param name="unit">The economy unit, such as <c>L/100 km</c> or <c>L/h</c>.</param>
    /// <param name="source">A short description of the measurement source.</param>
    internal void PresentInstantaneousEconomy(double economy, string unit, string source)
    {
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(source);

        SetText(_liveEconomyValue, FuelUnits.Format(economy));
        SetText(_liveEconomyUnit, unit);

        SetText(
            _liveEconomySource,
            string.Create(CultureInfo.CurrentCulture, $"Source: {source}"));

        ShowInstantaneousEconomy(true);
    }

    /// <summary>
    ///  Hides the live instantaneous economy readout.
    /// </summary>
    internal void ClearInstantaneousEconomy()
        => ShowInstantaneousEconomy(false);

    /// <summary>
    ///  Presents the session totals and the block histogram.
    /// </summary>
    /// <param name="blocks">The session blocks, oldest first.</param>
    /// <param name="session">The whole-session aggregate, or <see langword="null"/> without data.</param>
    /// <param name="fuelLevelPercent">The current fuel level, or NaN.</param>
    /// <param name="tank">The tank capacity model.</param>
    /// <param name="unit">The fuel unit selected on the gauge.</param>
    /// <param name="blockMinutes">The block length in minutes.</param>
    internal void Present(
        IReadOnlyList<ConsumptionBlock> blocks,
        ConsumptionBlock? session,
        double fuelLevelPercent,
        FuelTank tank,
        D2DFuelUnit unit,
        int blockMinutes)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        ArgumentNullException.ThrowIfNull(tank);

        bool imperial = unit == D2DFuelUnit.UsGallons;
        string volumeUnit = FuelUnits.VolumeSymbol(unit);

        if (unit == D2DFuelUnit.Percent)
        {
            SetRow(
                FuelInTankRow,
                FuelUnits.Format(fuelLevelPercent),
                "%");
        }
        else
        {
            SetRow(
                row: FuelInTankRow,
                value: FuelUnits.Format(
                    FuelUnits.FromLiters(
                        tank.LitersAt(fuelLevelPercent),
                        unit)),
                unit: volumeUnit);
        }

        SetRow(TankCapacityRow, FuelUnits.Format(FuelUnits.FromLiters(tank.CapacityLiters, unit)), volumeUnit);

        double liters = session?.Liters
            ?? double.NaN;

        double kilometers = session?.Kilometers ?? double.NaN;

        SetRow(
            FuelUsedRow,
            FuelUnits.Format(FuelUnits.FromLiters(liters, unit)),
            volumeUnit);

        SetRow(
            DistanceRow,
            FuelUnits.Format(imperial
                ? kilometers / FuelUnits.KilometersPerMile
                : kilometers),
            imperial
                ? "mi"
                : "km");

        SetRow(EconomyRow, FuelUnits.Format(session?.Economy(unit) ?? double.NaN), FuelUnits.EconomySymbol(unit));
        SetRow(SportinessRow, FuelUnits.Format(session?.SportinessPercent ?? double.NaN), "%");

        SetRow(
            BatteryDriveRow,
            FuelUnits.Format(session?.PureBatteryTime.TotalMinutes ?? double.NaN),
            "min");

        SetRow(SourceRow, Describe(session?.Source ?? ConsumptionSource.None), string.Empty);

        _histogram.SetBlocks(
            blocks,
            unit == D2DFuelUnit.Percent
                ? D2DFuelUnit.Liters
                : unit,
            blockMinutes);
    }

    /// <inheritdoc/>
    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        UpdateSplitLimits();
    }

    /// <inheritdoc/>
    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateSplitLimits();
        ApplyPendingSummaryWidth();
    }

    /// <inheritdoc/>
    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        ApplyPendingSummaryWidth();
    }

    /// <inheritdoc/>
    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        UpdateSplitLimits();
    }

    private void Split_SplitterMoving(object? sender, SplitterCancelEventArgs e)
        => _userMovingSplitter = true;

    /// <summary>
    ///  Restores the saved width once the view is shown at its real size, so that an intermediate
    ///  start-up size does not clamp the user's choice.
    /// </summary>
    private void ApplyPendingSummaryWidth()
    {
        if (_pendingLogicalWidth is not { } logicalWidth
            || !Visible
            || !IsHandleCreated)
        {
            return;
        }

        if (TryRestoreSummaryWidth(logicalWidth))
        {
            _pendingLogicalWidth = null;
        }
    }

    private void Split_SplitterMoved(object? sender, SplitterEventArgs e)
    {
        // SplitterMoving marks a mouse or keyboard gesture; layout and scaling also raise SplitterMoved.
        if (!_userMovingSplitter)
        {
            return;
        }

        _userMovingSplitter = false;
        _settings?.Set(DemoSettings.ConsumptionSummaryWidthKey, LogicalSummaryWidth);
    }

    private void Split_Paint(object? sender, PaintEventArgs e)
    {
        Rectangle splitter = _split.SplitterRectangle;
        int x = splitter.Left + splitter.Width / 2;
        using Pen grip = new(SystemColors.ControlDark);

        e.Graphics.DrawLine(
            grip,
            x,
            splitter.Top + Font.Height / 2,
            x,
            splitter.Bottom - Font.Height / 2);
    }

    /// <summary>
    ///  Keeps every summary label readable at the narrowest splitter position and leaves the
    ///  histogram enough room for its axes and legend.
    /// </summary>
    private void UpdateSplitLimits()
    {
        if (!_initialized)
        {
            return;
        }

        int available = _split.Width - _split.SplitterWidth;

        if (available <= 0)
        {
            return;
        }

        int summaryMinimum = Math.Min(MeasureSummaryMinimumWidth(), available);
        int graphMinimum = Math.Clamp(Font.Height * GraphMinimumLines, 0, available - summaryMinimum);
        int distance = _split.SplitterDistance;

        if (_split.Panel1MinSize != summaryMinimum)
        {
            _split.Panel1MinSize = summaryMinimum;
        }

        if (_split.Panel2MinSize != graphMinimum)
        {
            _split.Panel2MinSize = graphMinimum;
        }

        int clamped = Math.Clamp(distance, summaryMinimum, available - graphMinimum);

        if (_split.SplitterDistance != clamped)
        {
            _split.SplitterDistance = clamped;
        }
    }

    /// <summary>
    ///  Measures the narrowest summary width at which no caption word, value or unit is clipped.
    /// </summary>
    private int MeasureSummaryMinimumWidth()
    {
        int captionWidth = 0;
        int valueWidth = 0;
        int unitWidth = 0;
        int spanWidth = 0;

        foreach (Control control in _summaryLayout.Controls)
        {
            if (control is not Label label
                || (!_liveEconomyShown && IsLiveEconomyLabel(label)))
            {
                continue;
            }

            int column = _summaryLayout.GetColumn(label);
            int span = _summaryLayout.GetColumnSpan(label);

            if (span > 1)
            {
                // Car names and folder paths ellipsize; their unbreakable length is not a demand.
                if (label != _carProfileValue && label != _folderValue)
                {
                    spanWidth = Math.Max(spanWidth, MeasureUnbreakable(label));
                }

                continue;
            }

            switch (column)
            {
                case 0:
                    captionWidth = Math.Max(captionWidth, MeasureUnbreakable(label));
                    break;

                case 1:
                    valueWidth = Math.Max(valueWidth, label.GetPreferredSize(Size.Empty).Width + label.Margin.Horizontal);
                    break;

                default:
                    unitWidth = Math.Max(unitWidth, label.GetPreferredSize(Size.Empty).Width + label.Margin.Horizontal);
                    break;
            }
        }

        foreach (string sample in s_valueSamples)
        {
            valueWidth = Math.Max(valueWidth, MeasureLabel(_fuelInTankValue, sample));
        }

        foreach (string sample in s_unitSamples)
        {
            unitWidth = Math.Max(unitWidth, MeasureLabel(_economyUnit, sample));
        }

        int contentWidth = Math.Max(captionWidth + valueWidth + unitWidth, spanWidth);

        return contentWidth
            + _summaryLayout.Margin.Horizontal
            + _split.Panel1.Padding.Horizontal
            + SystemInformation.GetVerticalScrollBarWidthForDpi(DeviceDpi);
    }

    private bool IsLiveEconomyLabel(Label label)
        => label == _liveEconomyCaption
            || label == _liveEconomyValue
            || label == _liveEconomyUnit
            || label == _liveEconomySource;

    /// <summary>
    ///  Measures the widest word of a label, the width below which wrapping can no longer help.
    /// </summary>
    private static int MeasureUnbreakable(Label label)
    {
        int widest = 0;

        foreach (string word in label.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            widest = Math.Max(widest, TextRenderer.MeasureText(word, label.Font).Width);
        }

        return widest + label.Padding.Horizontal + label.Margin.Horizontal;
    }

    private static int MeasureLabel(Label label, string text)
        => TextRenderer.MeasureText(text, label.Font).Width
            + label.Padding.Horizontal
            + label.Margin.Horizontal;

    private void ShowInstantaneousEconomy(bool visible)
    {
        if (_liveEconomyShown == visible)
        {
            return;
        }

        _liveEconomyShown = visible;
        _summaryLayout.SuspendLayout();
        _liveEconomyCaption.Visible = visible;
        _liveEconomyValue.Visible = visible;
        _liveEconomyUnit.Visible = visible;
        _liveEconomySource.Visible = visible;
        _summaryLayout.ResumeLayout(performLayout: true);
        UpdateSplitLimits();
    }

    private void SetRow(int row, string value, string unit)
    {
        SetText(_values[row], value);

        if (_units[row] is { } unitLabel)
        {
            SetText(unitLabel, unit);
        }
    }

    private static void SetText(Label label, string text)
    {
        if (!string.Equals(label.Text, text, StringComparison.Ordinal))
        {
            label.Text = text;
        }
    }

    private static string Describe(ConsumptionSource source)
        => source switch
        {
            ConsumptionSource.FuelRate => "Fuel rate",
            ConsumptionSource.AirFlow => "Air flow",
            ConsumptionSource.FuelLevel => "Fuel level",
            ConsumptionSource.Battery => "Engine off",
            _ => "---"
        };
}
