using WarpToolkit.WinForms.ToolStrips;

namespace Sensored;

/// <summary>
///  Edits the consumption histogram, tank-fill detection and tank capacity.
/// </summary>
internal sealed partial class OptionsDialog
{
    private readonly Label _consumptionBlockLabel = new()
    {
        Name = "_consumptionBlockLabel",
        Text = "Histogram block length (minutes)",
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(3)
    };

    private readonly NumericUpDown _consumptionBlockMinutes = new()
    {
        Name = "_consumptionBlockMinutes",
        AccessibleName = "Histogram block length in minutes",
        Minimum = ConsumptionOptions.MinimumBlockMinutes,
        Maximum = ConsumptionOptions.MaximumBlockMinutes,
        Increment = 1,
        DecimalPlaces = 0,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(3),
        AutoSize = false,
        Height = 23,
        Width = 96
    };

    private readonly Label _fillThresholdLabel = new()
    {
        Name = "_fillThresholdLabel",
        Text = "Tank fill threshold (% points)",
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(3)
    };

    private readonly NumericUpDown _fillThresholdPercent = new()
    {
        Name = "_fillThresholdPercent",
        AccessibleName = "Tank fill threshold in percentage points",
        Minimum = 1,
        Maximum = 50,
        Increment = 1,
        DecimalPlaces = 0,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(3),
        AutoSize = false,
        Height = 23,
        Width = 96
    };

    private readonly Label _fillSettleLabel = new()
    {
        Name = "_fillSettleLabel",
        Text = "Minimum fill settle time (seconds)",
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(3)
    };

    private readonly NumericUpDown _fillSettleSeconds = new()
    {
        Name = "_fillSettleSeconds",
        AccessibleName = "Minimum seconds without further rise before a fill is complete",
        Minimum = 10,
        Maximum = 600,
        Increment = 10,
        DecimalPlaces = 0,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(3),
        AutoSize = false,
        Height = 23,
        Width = 96
    };

    private readonly Label _tankCapacityLabel = new()
    {
        Name = "_tankCapacityLabel",
        Text = "Tank capacity override (L, 0 = learned)",
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(3)
    };

    private readonly NumericUpDown _tankCapacityLiters = new()
    {
        Name = "_tankCapacityLiters",
        AccessibleName = "Tank capacity override in liters; zero uses the learned capacity",
        Minimum = 0,
        Maximum = (decimal)FuelTank.MaximumCapacityLiters,
        Increment = 1,
        DecimalPlaces = 1,
        TextAlign = HorizontalAlignment.Right,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(3),
        AutoSize = false,
        Height = 23,
        Width = 96
    };

    private readonly CheckBox _forgetLearnedCapacityCheckBox = new()
    {
        Name = "_forgetLearnedCapacityCheckBox",
        Text = "Forget the capacity learned from reported fills",
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(3),
        UseVisualStyleBackColor = true
    };

    private readonly CheckBox _autoSelectProfileByVinCheckBox = new()
    {
        Name = "_autoSelectProfileByVinCheckBox",
        Text = "Use the car profile matching the VIN read from the car without asking",
        AccessibleDescription = "When the OBD2 adapter reads the VIN, the profile last used with that VIN is selected automatically; a new profile is created for an unknown VIN.",
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(3),
        UseVisualStyleBackColor = true
    };

    private readonly Label _tripContinuationLabel = new()
    {
        Name = "_tripContinuationLabel",
        Text = "Continue the previous trip within (minutes)",
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(3)
    };

    private readonly NumericUpDown _tripContinuationMinutes = new()
    {
        Name = "_tripContinuationMinutes",
        AccessibleName = "Minutes after the car's last use within which its previous trip continues",
        AccessibleDescription = "Distance and consumption continue only if no other VIN was used meanwhile.",
        Minimum = ConsumptionOptions.MinimumContinuationMinutes,
        Maximum = ConsumptionOptions.MaximumContinuationMinutes,
        Increment = 5,
        DecimalPlaces = 0,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(3),
        AutoSize = false,
        Height = 23,
        Width = 96
    };

    private readonly Label _consumptionExplanationLabel = new()
    {
        Name = "_consumptionExplanationLabel",
        AutoSize = true,
        Anchor = AnchorStyles.Left | AnchorStyles.Right,
        Margin = new Padding(3),
        Text = "Sensored remembers the minimum and date before even a slow fuel-level rise, then records the peak "
            + "when it settles. A full tank is not required. Report a fill below, including a previously detected "
            + "fill, and correct the starting level, peak and date. Double-click the fuel gauge to "
            + "switch between %, US gallons and liters. Consumption uses the OBD2 fuel rate or air flow when "
            + "available, otherwise the fuel level; driving with the engine stopped counts as battery operation."
    };

    private readonly SymbolToolStripButton _consumptionSectionButton = new("Fuel")
    {
        Name = "_consumptionSectionButton",
        CheckOnClick = true
    };

    private readonly Button _reportFuelFillButton = new()
    {
        Name = "_reportFuelFillButton",
        Text = "Report a fuel fill...",
        AccessibleName = "Report a fuel fill and correct its starting level",
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(3),
        UseVisualStyleBackColor = true
    };

    /// <summary>
    ///  Raised when a driver wants to report a fill without waiting for automatic detection.
    /// </summary>
    internal event EventHandler? FuelFillReportRequested;

    internal event EventHandler? CarProfilesRequested;

    private void OnCarProfilesClick(object? sender, EventArgs e)
        => CarProfilesRequested?.Invoke(this, EventArgs.Empty);

    internal void RefreshVehicleCapacity(double liters)
    {
        _tankCapacityLiters.Value = (decimal)Math.Clamp(liters, 0d, FuelTank.MaximumCapacityLiters);
        _forgetLearnedCapacityCheckBox.Checked = false;
    }

    /// <summary>
    ///  Gets or sets whether live fill reporting is available.
    /// </summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool CanReportFuelFill
    {
        get => _reportFuelFillButton.Enabled;
        set
        {
            _reportFuelFillButton.Enabled = value;
            _carProfilesButton.Enabled = value;
        }
    }

    private void BuildConsumptionPage()
    {
        TabPage page = new()
        {
            Name = "_consumptionPage",
            Text = "Consumption",
            AutoScroll = true,
            UseVisualStyleBackColor = true
        };
        TableLayoutPanel layout = new()
        {
            Name = "_consumptionLayout",
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            Dock = DockStyle.Top,
            Padding = new Padding(12),
            Margin = new Padding(3)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        layout.RowCount = 10;
        for (int row = 0; row < layout.RowCount; row++)
        {
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }

        layout.Controls.Add(_consumptionBlockLabel, 0, 0);
        layout.Controls.Add(_consumptionBlockMinutes, 1, 0);
        layout.Controls.Add(_fillThresholdLabel, 0, 1);
        layout.Controls.Add(_fillThresholdPercent, 1, 1);
        layout.Controls.Add(_fillSettleLabel, 0, 2);
        layout.Controls.Add(_fillSettleSeconds, 1, 2);
        layout.Controls.Add(_tankCapacityLabel, 0, 3);
        layout.Controls.Add(_tankCapacityLiters, 1, 3);
        layout.Controls.Add(_forgetLearnedCapacityCheckBox, 0, 4);
        layout.SetColumnSpan(_forgetLearnedCapacityCheckBox, 2);
        layout.Controls.Add(_autoSelectProfileByVinCheckBox, 0, 5);
        layout.SetColumnSpan(_autoSelectProfileByVinCheckBox, 2);
        layout.Controls.Add(_tripContinuationLabel, 0, 6);
        layout.Controls.Add(_tripContinuationMinutes, 1, 6);
        layout.Controls.Add(_consumptionExplanationLabel, 0, 7);
        layout.SetColumnSpan(_consumptionExplanationLabel, 2);
        layout.Controls.Add(_reportFuelFillButton, 0, 8);
        layout.SetColumnSpan(_reportFuelFillButton, 2);
        layout.Controls.Add(_carProfilesButton, 0, 9);
        layout.SetColumnSpan(_carProfilesButton, 2);
        _reportFuelFillButton.Click += (_, _) => FuelFillReportRequested?.Invoke(this, EventArgs.Empty);
        page.Controls.Add(layout);
        page.Resize += (_, _) => FitConsumptionCaptions(page);
        _tabControl.TabPages.Add(page);
        FitConsumptionCaptions(page);

        ConsumptionOptions consumption = _options.Consumption;
        _consumptionBlockMinutes.Value = Math.Clamp(
            consumption.BlockMinutes,
            ConsumptionOptions.MinimumBlockMinutes,
            ConsumptionOptions.MaximumBlockMinutes);
        _fillThresholdPercent.Value = (decimal)Math.Clamp(consumption.FillThresholdPercent, 1d, 50d);
        _fillSettleSeconds.Value = Math.Clamp(consumption.FillSettleSeconds, 10, 600);
        _tankCapacityLiters.Value = (decimal)Math.Clamp(
            consumption.TankCapacityOverrideLiters,
            0d,
            FuelTank.MaximumCapacityLiters);
        _autoSelectProfileByVinCheckBox.Checked = consumption.AutoSelectProfileByVin;
        _tripContinuationMinutes.Value = Math.Clamp(
            consumption.TripContinuationMinutes,
            ConsumptionOptions.MinimumContinuationMinutes,
            ConsumptionOptions.MaximumContinuationMinutes);

        _consumptionSectionButton.Symbol = SensorDemoSymbols.OptionsDisplay;
        _consumptionSectionButton.ToolTipText = "Fuel unit, tank-fill detection and consumption histogram options";
        _consumptionSectionButton.Click += (_, _) => _tabControl.SelectedTab = page;
        _sectionToolStrip.Items.Add(_consumptionSectionButton);
        _tabControl.SelectedIndexChanged += (_, _) =>
            _consumptionSectionButton.Checked = ReferenceEquals(_tabControl.SelectedTab, page);
    }

    private void FitConsumptionCaptions(TabPage page)
    {
        int width = Math.Max(160, page.ClientSize.Width - page.Controls[0].Padding.Horizontal - 24);
        Size limit = new(width, 0);
        if (_consumptionExplanationLabel.MaximumSize != limit)
        {
            _consumptionExplanationLabel.MaximumSize = limit;
            _forgetLearnedCapacityCheckBox.MaximumSize = limit;
            _autoSelectProfileByVinCheckBox.MaximumSize = limit;
        }
    }

    private ConsumptionOptions ReadConsumptionOptions()
    {
        decimal capacity = _tankCapacityLiters.Value;

        return _options.Consumption with
        {
            BlockMinutes = (int)_consumptionBlockMinutes.Value,
            FillThresholdPercent = (double)_fillThresholdPercent.Value,
            FillSettleSeconds = (int)_fillSettleSeconds.Value,
            TankCapacityOverrideLiters = capacity >= (decimal)FuelTank.MinimumCapacityLiters
                ? (double)capacity
                : 0d,
            ForgetLearnedCapacity = _forgetLearnedCapacityCheckBox.Checked,
            AutoSelectProfileByVin = _autoSelectProfileByVinCheckBox.Checked,
            TripContinuationMinutes = (int)_tripContinuationMinutes.Value
        };
    }
}
