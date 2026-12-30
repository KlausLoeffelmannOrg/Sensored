#nullable disable

using WarpToolkit.WinForms.DirectX.Components;
using WarpToolkit.WinForms.DirectX.Controls;

namespace Sensored.TabViews;

partial class ObdDataTabView
{
    private System.ComponentModel.IContainer components;

    protected override void Dispose(bool disposing)
    {
        if (disposing && (components != null))
        {
            components.Dispose();
        }

        base.Dispose(disposing);
    }

    private void InitializeComponent()
    {
        _obdDataLayout = new TableLayoutPanel();
        _rightColumnLayout = new TableLayoutPanel();
        _obdStatusLabel = new Label();
        _engineGroupBox = new GroupBox();
        _engineValueLayout = new TableLayoutPanel();
        _engineValueLayoutManager = new ValueLabelLayoutManager();
        _rpmLabel = new AnimatedValueLabel();
        _engineLoadLabel = new AnimatedValueLabel();
        _absoluteLoadLabel = new AnimatedValueLabel();
        _coolantLabel = new AnimatedValueLabel();
        _commandedThrottleLabel = new AnimatedValueLabel();
        _throttleLabel = new AnimatedValueLabel();
        _pedalLabel = new AnimatedValueLabel();
        _relativePedalLabel = new AnimatedValueLabel();
        _fuelGroupBox = new GroupBox();
        _fuelValueLayout = new TableLayoutPanel();
        _fuelValueLayoutManager = new ValueLabelLayoutManager();
        _fuelLevelLabel = new AnimatedValueLabel();
        _fuelRateLabel = new AnimatedValueLabel();
        _fuelMassRateLabel = new AnimatedValueLabel();
        _massAirFlowLabel = new AnimatedValueLabel();
        _lambdaLabel = new AnimatedValueLabel();
        _shortTrim1Label = new AnimatedValueLabel();
        _longTrim1Label = new AnimatedValueLabel();
        _shortTrim2Label = new AnimatedValueLabel();
        _longTrim2Label = new AnimatedValueLabel();
        _vehicleGroupBox = new GroupBox();
        _vehicleValueLayout = new TableLayoutPanel();
        _vehicleValueLayoutManager = new ValueLabelLayoutManager();
        _obdSpeedLabel = new AnimatedValueLabel();
        _moduleVoltageLabel = new AnimatedValueLabel();
        _hybridBatteryLabel = new AnimatedValueLabel();
        _ambientLabel = new AnimatedValueLabel();
        _lateralLabel = new AnimatedValueLabel();
        _transmissionTemperatureLabel = new AnimatedValueLabel();
        _cylinderHeadLabel = new AnimatedValueLabel();
        _gearLabel = new AnimatedValueLabel();
        _obdDataLayout.SuspendLayout();
        _rightColumnLayout.SuspendLayout();
        _engineGroupBox.SuspendLayout();
        _engineValueLayout.SuspendLayout();
        _fuelGroupBox.SuspendLayout();
        _fuelValueLayout.SuspendLayout();
        _vehicleGroupBox.SuspendLayout();
        _vehicleValueLayout.SuspendLayout();
        SuspendLayout();
        // 
        // _obdDataLayout
        // 
        _obdDataLayout.AutoSize = true;
        _obdDataLayout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _obdDataLayout.ColumnCount = 2;
        _obdDataLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        _obdDataLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        _obdDataLayout.Controls.Add(_engineGroupBox, 0, 0);
        _obdDataLayout.Controls.Add(_rightColumnLayout, 1, 0);
        _obdDataLayout.Controls.Add(_obdStatusLabel, 0, 1);
        _obdDataLayout.SetColumnSpan(_obdStatusLabel, 2);
        _obdDataLayout.Dock = DockStyle.Top;
        _obdDataLayout.Location = new Point(0, 0);
        _obdDataLayout.Margin = new Padding(4, 5, 4, 5);
        _obdDataLayout.Name = "_obdDataLayout";
        _obdDataLayout.RowCount = 2;
        _obdDataLayout.RowStyles.Add(new RowStyle());
        _obdDataLayout.RowStyles.Add(new RowStyle());
        _obdDataLayout.Size = new Size(1415, 809);
        _obdDataLayout.TabIndex = 0;
        // 
        // _rightColumnLayout
        // 
        _rightColumnLayout.AutoSize = true;
        _rightColumnLayout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _rightColumnLayout.ColumnCount = 1;
        _rightColumnLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        _rightColumnLayout.Controls.Add(_fuelGroupBox, 0, 0);
        _rightColumnLayout.Controls.Add(_vehicleGroupBox, 0, 1);
        _rightColumnLayout.Dock = DockStyle.Fill;
        _rightColumnLayout.Location = new Point(711, 5);
        _rightColumnLayout.Margin = new Padding(4, 5, 4, 5);
        _rightColumnLayout.Name = "_rightColumnLayout";
        _rightColumnLayout.RowCount = 2;
        _rightColumnLayout.RowStyles.Add(new RowStyle());
        _rightColumnLayout.RowStyles.Add(new RowStyle());
        _rightColumnLayout.Size = new Size(700, 707);
        _rightColumnLayout.TabIndex = 1;
        // 
        // _engineGroupBox
        // 
        _engineGroupBox.AutoSize = true;
        _engineGroupBox.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _engineGroupBox.Controls.Add(_engineValueLayout);
        _engineGroupBox.Dock = DockStyle.Fill;
        _engineGroupBox.FlatStyle = FlatStyle.Popup;
        _engineGroupBox.Margin = new Padding(8, 10, 8, 10);
        _engineGroupBox.Name = "_engineGroupBox";
        _engineGroupBox.Padding = new Padding(9, 10, 9, 10);
        _engineGroupBox.Size = new Size(691, 588);
        _engineGroupBox.TabIndex = 0;
        _engineGroupBox.TabStop = false;
        _engineGroupBox.Text = "Engine and driver";
        // 
        // _engineValueLayout
        // 
        _engineValueLayout.AutoSize = true;
        _engineValueLayout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _engineValueLayout.ColumnCount = 1;
        _engineValueLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        _engineValueLayout.Controls.Add(_rpmLabel, 0, 0);
        _engineValueLayout.Controls.Add(_engineLoadLabel, 0, 1);
        _engineValueLayout.Controls.Add(_absoluteLoadLabel, 0, 2);
        _engineValueLayout.Controls.Add(_coolantLabel, 0, 3);
        _engineValueLayout.Controls.Add(_commandedThrottleLabel, 0, 4);
        _engineValueLayout.Controls.Add(_throttleLabel, 0, 5);
        _engineValueLayout.Controls.Add(_pedalLabel, 0, 6);
        _engineValueLayout.Controls.Add(_relativePedalLabel, 0, 7);
        _engineValueLayout.Dock = DockStyle.Fill;
        _engineValueLayout.Margin = new Padding(4, 5, 4, 5);
        _engineValueLayout.Name = "_engineValueLayout";
        _engineValueLayout.RowCount = 8;
        _engineValueLayout.RowStyles.Add(new RowStyle());
        _engineValueLayout.RowStyles.Add(new RowStyle());
        _engineValueLayout.RowStyles.Add(new RowStyle());
        _engineValueLayout.RowStyles.Add(new RowStyle());
        _engineValueLayout.RowStyles.Add(new RowStyle());
        _engineValueLayout.RowStyles.Add(new RowStyle());
        _engineValueLayout.RowStyles.Add(new RowStyle());
        _engineValueLayout.RowStyles.Add(new RowStyle());
        _engineValueLayout.Size = new Size(665, 528);
        _engineValueLayout.TabIndex = 0;
        // 
        // _rpmLabel
        // 
        _rpmLabel.AccessibleName = "Engine speed";
        _rpmLabel.AccessibleRole = AccessibleRole.StaticText;
        _rpmLabel.BackColor = SystemColors.Control;
        _rpmLabel.Caption = "Engine speed";
        _rpmLabel.DecimalPlaces = 0;
        _rpmLabel.Dimension = "rpm";
        _rpmLabel.Dock = DockStyle.Fill;
        _rpmLabel.FixedDecimalPointPosition = 96;
        _rpmLabel.ForeColor = SystemColors.ControlText;
        _rpmLabel.LayoutManager = _engineValueLayoutManager;
        _rpmLabel.Margin = new Padding(10);
        _rpmLabel.MaximumValue = 8000D;
        _rpmLabel.MinimumValue = 0D;
        _rpmLabel.Name = "_rpmLabel";
        _rpmLabel.Padding = new Padding(5);
        _rpmLabel.Size = new Size(645, 46);
        _rpmLabel.TabIndex = 0;
        _rpmLabel.ValueEffectRendering = ValueEffectRendering.Bar | ValueEffectRendering.NewValueInertia | ValueEffectRendering.ResetInertia | ValueEffectRendering.IndicateLastValue | ValueEffectRendering.IndicateHighestValue | ValueEffectRendering.HighlightAverage;
        // 
        // _engineLoadLabel
        // 
        _engineLoadLabel.AccessibleName = "Engine load";
        _engineLoadLabel.AccessibleRole = AccessibleRole.StaticText;
        _engineLoadLabel.BackColor = SystemColors.Control;
        _engineLoadLabel.Caption = "Engine load";
        _engineLoadLabel.DecimalPlaces = 1;
        _engineLoadLabel.Dimension = "%";
        _engineLoadLabel.Dock = DockStyle.Fill;
        _engineLoadLabel.FixedDecimalPointPosition = 96;
        _engineLoadLabel.ForeColor = SystemColors.ControlText;
        _engineLoadLabel.LayoutManager = _engineValueLayoutManager;
        _engineLoadLabel.Margin = new Padding(10);
        _engineLoadLabel.MaximumValue = 100D;
        _engineLoadLabel.MinimumValue = 0D;
        _engineLoadLabel.Name = "_engineLoadLabel";
        _engineLoadLabel.Padding = new Padding(5);
        _engineLoadLabel.Size = new Size(645, 46);
        _engineLoadLabel.TabIndex = 1;
        _engineLoadLabel.ValueEffectRendering = ValueEffectRendering.Bar | ValueEffectRendering.NewValueInertia | ValueEffectRendering.ResetInertia | ValueEffectRendering.IndicateLastValue | ValueEffectRendering.IndicateHighestValue | ValueEffectRendering.HighlightAverage;
        // 
        // _absoluteLoadLabel
        // 
        _absoluteLoadLabel.AccessibleName = "Absolute load";
        _absoluteLoadLabel.AccessibleRole = AccessibleRole.StaticText;
        _absoluteLoadLabel.BackColor = SystemColors.Control;
        _absoluteLoadLabel.Caption = "Absolute load";
        _absoluteLoadLabel.DecimalPlaces = 1;
        _absoluteLoadLabel.Dimension = "%";
        _absoluteLoadLabel.Dock = DockStyle.Fill;
        _absoluteLoadLabel.FixedDecimalPointPosition = 96;
        _absoluteLoadLabel.ForeColor = SystemColors.ControlText;
        _absoluteLoadLabel.LayoutManager = _engineValueLayoutManager;
        _absoluteLoadLabel.Margin = new Padding(10);
        _absoluteLoadLabel.MaximumValue = 255D;
        _absoluteLoadLabel.MinimumValue = 0D;
        _absoluteLoadLabel.Name = "_absoluteLoadLabel";
        _absoluteLoadLabel.Padding = new Padding(5);
        _absoluteLoadLabel.Size = new Size(645, 46);
        _absoluteLoadLabel.TabIndex = 2;
        _absoluteLoadLabel.ValueEffectRendering = ValueEffectRendering.Bar | ValueEffectRendering.NewValueInertia | ValueEffectRendering.ResetInertia | ValueEffectRendering.IndicateLastValue | ValueEffectRendering.IndicateHighestValue | ValueEffectRendering.HighlightAverage;
        // 
        // _coolantLabel
        // 
        _coolantLabel.AccessibleName = "Coolant";
        _coolantLabel.AccessibleRole = AccessibleRole.StaticText;
        _coolantLabel.BackColor = SystemColors.Control;
        _coolantLabel.Caption = "Coolant";
        _coolantLabel.DecimalPlaces = 0;
        _coolantLabel.Dimension = "°C";
        _coolantLabel.Dock = DockStyle.Fill;
        _coolantLabel.FixedDecimalPointPosition = 96;
        _coolantLabel.ForeColor = SystemColors.ControlText;
        _coolantLabel.LayoutManager = _engineValueLayoutManager;
        _coolantLabel.Margin = new Padding(10);
        _coolantLabel.MaximumValue = 130D;
        _coolantLabel.MinimumValue = -40D;
        _coolantLabel.Name = "_coolantLabel";
        _coolantLabel.Padding = new Padding(5);
        _coolantLabel.Size = new Size(645, 46);
        _coolantLabel.TabIndex = 3;
        // 
        // _commandedThrottleLabel
        // 
        _commandedThrottleLabel.AccessibleName = "Commanded throttle";
        _commandedThrottleLabel.AccessibleRole = AccessibleRole.StaticText;
        _commandedThrottleLabel.BackColor = SystemColors.Control;
        _commandedThrottleLabel.Caption = "Commanded throttle";
        _commandedThrottleLabel.DecimalPlaces = 1;
        _commandedThrottleLabel.Dimension = "%";
        _commandedThrottleLabel.Dock = DockStyle.Fill;
        _commandedThrottleLabel.FixedDecimalPointPosition = 96;
        _commandedThrottleLabel.ForeColor = SystemColors.ControlText;
        _commandedThrottleLabel.LayoutManager = _engineValueLayoutManager;
        _commandedThrottleLabel.Margin = new Padding(10);
        _commandedThrottleLabel.MaximumValue = 100D;
        _commandedThrottleLabel.MinimumValue = 0D;
        _commandedThrottleLabel.Name = "_commandedThrottleLabel";
        _commandedThrottleLabel.Padding = new Padding(5);
        _commandedThrottleLabel.Size = new Size(645, 46);
        _commandedThrottleLabel.TabIndex = 4;
        _commandedThrottleLabel.ValueEffectRendering = ValueEffectRendering.Bar | ValueEffectRendering.NewValueInertia | ValueEffectRendering.ResetInertia | ValueEffectRendering.IndicateLastValue | ValueEffectRendering.IndicateHighestValue | ValueEffectRendering.HighlightAverage;
        // 
        // _throttleLabel
        // 
        _throttleLabel.AccessibleName = "Throttle position";
        _throttleLabel.AccessibleRole = AccessibleRole.StaticText;
        _throttleLabel.BackColor = SystemColors.Control;
        _throttleLabel.Caption = "Throttle position";
        _throttleLabel.DecimalPlaces = 1;
        _throttleLabel.Dimension = "%";
        _throttleLabel.Dock = DockStyle.Fill;
        _throttleLabel.FixedDecimalPointPosition = 96;
        _throttleLabel.ForeColor = SystemColors.ControlText;
        _throttleLabel.LayoutManager = _engineValueLayoutManager;
        _throttleLabel.Margin = new Padding(10);
        _throttleLabel.MaximumValue = 100D;
        _throttleLabel.MinimumValue = 0D;
        _throttleLabel.Name = "_throttleLabel";
        _throttleLabel.Padding = new Padding(5);
        _throttleLabel.Size = new Size(645, 46);
        _throttleLabel.TabIndex = 5;
        _throttleLabel.ValueEffectRendering = ValueEffectRendering.Bar | ValueEffectRendering.NewValueInertia | ValueEffectRendering.ResetInertia | ValueEffectRendering.IndicateLastValue | ValueEffectRendering.IndicateHighestValue | ValueEffectRendering.HighlightAverage;
        // 
        // _pedalLabel
        // 
        _pedalLabel.AccessibleName = "Accelerator pedal D";
        _pedalLabel.AccessibleRole = AccessibleRole.StaticText;
        _pedalLabel.BackColor = SystemColors.Control;
        _pedalLabel.Caption = "Accelerator pedal D";
        _pedalLabel.DecimalPlaces = 1;
        _pedalLabel.Dimension = "%";
        _pedalLabel.Dock = DockStyle.Fill;
        _pedalLabel.FixedDecimalPointPosition = 96;
        _pedalLabel.ForeColor = SystemColors.ControlText;
        _pedalLabel.LayoutManager = _engineValueLayoutManager;
        _pedalLabel.Margin = new Padding(10);
        _pedalLabel.MaximumValue = 100D;
        _pedalLabel.MinimumValue = 0D;
        _pedalLabel.Name = "_pedalLabel";
        _pedalLabel.Padding = new Padding(5);
        _pedalLabel.Size = new Size(645, 46);
        _pedalLabel.TabIndex = 6;
        _pedalLabel.ValueEffectRendering = ValueEffectRendering.Bar | ValueEffectRendering.NewValueInertia | ValueEffectRendering.ResetInertia | ValueEffectRendering.IndicateLastValue | ValueEffectRendering.IndicateHighestValue | ValueEffectRendering.HighlightAverage;
        // 
        // _relativePedalLabel
        // 
        _relativePedalLabel.AccessibleName = "Relative pedal";
        _relativePedalLabel.AccessibleRole = AccessibleRole.StaticText;
        _relativePedalLabel.BackColor = SystemColors.Control;
        _relativePedalLabel.Caption = "Relative pedal";
        _relativePedalLabel.DecimalPlaces = 1;
        _relativePedalLabel.Dimension = "%";
        _relativePedalLabel.Dock = DockStyle.Fill;
        _relativePedalLabel.FixedDecimalPointPosition = 96;
        _relativePedalLabel.ForeColor = SystemColors.ControlText;
        _relativePedalLabel.LayoutManager = _engineValueLayoutManager;
        _relativePedalLabel.Margin = new Padding(10);
        _relativePedalLabel.MaximumValue = 100D;
        _relativePedalLabel.MinimumValue = 0D;
        _relativePedalLabel.Name = "_relativePedalLabel";
        _relativePedalLabel.Padding = new Padding(5);
        _relativePedalLabel.Size = new Size(645, 46);
        _relativePedalLabel.TabIndex = 7;
        _relativePedalLabel.ValueEffectRendering = ValueEffectRendering.Bar | ValueEffectRendering.NewValueInertia | ValueEffectRendering.ResetInertia | ValueEffectRendering.IndicateLastValue | ValueEffectRendering.IndicateHighestValue | ValueEffectRendering.HighlightAverage;
        // 
        // _fuelGroupBox
        // 
        _fuelGroupBox.AutoSize = true;
        _fuelGroupBox.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _fuelGroupBox.Controls.Add(_fuelValueLayout);
        _fuelGroupBox.Dock = DockStyle.Fill;
        _fuelGroupBox.FlatStyle = FlatStyle.Popup;
        _fuelGroupBox.Margin = new Padding(8, 10, 8, 10);
        _fuelGroupBox.Name = "_fuelGroupBox";
        _fuelGroupBox.Padding = new Padding(9, 10, 9, 10);
        _fuelGroupBox.Size = new Size(691, 654);
        _fuelGroupBox.TabIndex = 1;
        _fuelGroupBox.TabStop = false;
        _fuelGroupBox.Text = "Fuel and air";
        // 
        // _fuelValueLayout
        // 
        _fuelValueLayout.AutoSize = true;
        _fuelValueLayout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _fuelValueLayout.ColumnCount = 1;
        _fuelValueLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        _fuelValueLayout.Controls.Add(_fuelLevelLabel, 0, 0);
        _fuelValueLayout.Controls.Add(_fuelRateLabel, 0, 1);
        _fuelValueLayout.Controls.Add(_fuelMassRateLabel, 0, 2);
        _fuelValueLayout.Controls.Add(_massAirFlowLabel, 0, 3);
        _fuelValueLayout.Controls.Add(_lambdaLabel, 0, 4);
        _fuelValueLayout.Controls.Add(_shortTrim1Label, 0, 5);
        _fuelValueLayout.Controls.Add(_longTrim1Label, 0, 6);
        _fuelValueLayout.Controls.Add(_shortTrim2Label, 0, 7);
        _fuelValueLayout.Controls.Add(_longTrim2Label, 0, 8);
        _fuelValueLayout.Dock = DockStyle.Fill;
        _fuelValueLayout.Margin = new Padding(4, 5, 4, 5);
        _fuelValueLayout.Name = "_fuelValueLayout";
        _fuelValueLayout.RowCount = 9;
        _fuelValueLayout.RowStyles.Add(new RowStyle());
        _fuelValueLayout.RowStyles.Add(new RowStyle());
        _fuelValueLayout.RowStyles.Add(new RowStyle());
        _fuelValueLayout.RowStyles.Add(new RowStyle());
        _fuelValueLayout.RowStyles.Add(new RowStyle());
        _fuelValueLayout.RowStyles.Add(new RowStyle());
        _fuelValueLayout.RowStyles.Add(new RowStyle());
        _fuelValueLayout.RowStyles.Add(new RowStyle());
        _fuelValueLayout.RowStyles.Add(new RowStyle());
        _fuelValueLayout.Size = new Size(665, 594);
        _fuelValueLayout.TabIndex = 0;
        // 
        // _fuelLevelLabel
        // 
        _fuelLevelLabel.AccessibleName = "Fuel level";
        _fuelLevelLabel.AccessibleRole = AccessibleRole.StaticText;
        _fuelLevelLabel.BackColor = SystemColors.Control;
        _fuelLevelLabel.Caption = "Fuel level";
        _fuelLevelLabel.DecimalPlaces = 1;
        _fuelLevelLabel.Dimension = "%";
        _fuelLevelLabel.Dock = DockStyle.Fill;
        _fuelLevelLabel.FixedDecimalPointPosition = 96;
        _fuelLevelLabel.ForeColor = SystemColors.ControlText;
        _fuelLevelLabel.LayoutManager = _fuelValueLayoutManager;
        _fuelLevelLabel.Margin = new Padding(10);
        _fuelLevelLabel.MaximumValue = 100D;
        _fuelLevelLabel.MinimumValue = 0D;
        _fuelLevelLabel.Name = "_fuelLevelLabel";
        _fuelLevelLabel.Padding = new Padding(5);
        _fuelLevelLabel.Size = new Size(645, 46);
        _fuelLevelLabel.TabIndex = 0;
        // 
        // _fuelRateLabel
        // 
        _fuelRateLabel.AccessibleName = "Fuel rate";
        _fuelRateLabel.AccessibleRole = AccessibleRole.StaticText;
        _fuelRateLabel.BackColor = SystemColors.Control;
        _fuelRateLabel.Caption = "Fuel rate";
        _fuelRateLabel.DecimalPlaces = 2;
        _fuelRateLabel.Dimension = "L/h";
        _fuelRateLabel.Dock = DockStyle.Fill;
        _fuelRateLabel.FixedDecimalPointPosition = 96;
        _fuelRateLabel.ForeColor = SystemColors.ControlText;
        _fuelRateLabel.LayoutManager = _fuelValueLayoutManager;
        _fuelRateLabel.Margin = new Padding(10);
        _fuelRateLabel.MaximumValue = 50D;
        _fuelRateLabel.MinimumValue = 0D;
        _fuelRateLabel.Name = "_fuelRateLabel";
        _fuelRateLabel.Padding = new Padding(5);
        _fuelRateLabel.Size = new Size(645, 46);
        _fuelRateLabel.TabIndex = 1;
        _fuelRateLabel.ValueEffectRendering = ValueEffectRendering.Bar | ValueEffectRendering.NewValueInertia | ValueEffectRendering.ResetInertia | ValueEffectRendering.IndicateLastValue | ValueEffectRendering.IndicateHighestValue | ValueEffectRendering.HighlightAverage;
        // 
        // _fuelMassRateLabel
        // 
        _fuelMassRateLabel.AccessibleName = "Fuel mass rate";
        _fuelMassRateLabel.AccessibleRole = AccessibleRole.StaticText;
        _fuelMassRateLabel.BackColor = SystemColors.Control;
        _fuelMassRateLabel.Caption = "Fuel mass rate";
        _fuelMassRateLabel.DecimalPlaces = 2;
        _fuelMassRateLabel.Dimension = "g/s";
        _fuelMassRateLabel.Dock = DockStyle.Fill;
        _fuelMassRateLabel.FixedDecimalPointPosition = 96;
        _fuelMassRateLabel.ForeColor = SystemColors.ControlText;
        _fuelMassRateLabel.LayoutManager = _fuelValueLayoutManager;
        _fuelMassRateLabel.Margin = new Padding(10);
        _fuelMassRateLabel.MaximumValue = 50D;
        _fuelMassRateLabel.MinimumValue = 0D;
        _fuelMassRateLabel.Name = "_fuelMassRateLabel";
        _fuelMassRateLabel.Padding = new Padding(5);
        _fuelMassRateLabel.Size = new Size(645, 46);
        _fuelMassRateLabel.TabIndex = 2;
        _fuelMassRateLabel.ValueEffectRendering = ValueEffectRendering.Bar | ValueEffectRendering.NewValueInertia | ValueEffectRendering.ResetInertia | ValueEffectRendering.IndicateLastValue | ValueEffectRendering.IndicateHighestValue | ValueEffectRendering.HighlightAverage;
        // 
        // _massAirFlowLabel
        // 
        _massAirFlowLabel.AccessibleName = "Mass air flow";
        _massAirFlowLabel.AccessibleRole = AccessibleRole.StaticText;
        _massAirFlowLabel.BackColor = SystemColors.Control;
        _massAirFlowLabel.Caption = "Mass air flow";
        _massAirFlowLabel.DecimalPlaces = 1;
        _massAirFlowLabel.Dimension = "g/s";
        _massAirFlowLabel.Dock = DockStyle.Fill;
        _massAirFlowLabel.FixedDecimalPointPosition = 96;
        _massAirFlowLabel.ForeColor = SystemColors.ControlText;
        _massAirFlowLabel.LayoutManager = _fuelValueLayoutManager;
        _massAirFlowLabel.Margin = new Padding(10);
        _massAirFlowLabel.MaximumValue = 300D;
        _massAirFlowLabel.MinimumValue = 0D;
        _massAirFlowLabel.Name = "_massAirFlowLabel";
        _massAirFlowLabel.Padding = new Padding(5);
        _massAirFlowLabel.Size = new Size(645, 46);
        _massAirFlowLabel.TabIndex = 3;
        _massAirFlowLabel.ValueEffectRendering = ValueEffectRendering.Bar | ValueEffectRendering.NewValueInertia | ValueEffectRendering.ResetInertia | ValueEffectRendering.IndicateLastValue | ValueEffectRendering.IndicateHighestValue | ValueEffectRendering.HighlightAverage;
        // 
        // _lambdaLabel
        // 
        _lambdaLabel.AccessibleName = "Commanded lambda";
        _lambdaLabel.AccessibleRole = AccessibleRole.StaticText;
        _lambdaLabel.BackColor = SystemColors.Control;
        _lambdaLabel.Caption = "Commanded lambda";
        _lambdaLabel.DecimalPlaces = 3;
        _lambdaLabel.Dimension = "λ";
        _lambdaLabel.Dock = DockStyle.Fill;
        _lambdaLabel.FixedDecimalPointPosition = 96;
        _lambdaLabel.ForeColor = SystemColors.ControlText;
        _lambdaLabel.LayoutManager = _fuelValueLayoutManager;
        _lambdaLabel.Margin = new Padding(10);
        _lambdaLabel.MaximumValue = 2D;
        _lambdaLabel.MinimumValue = 0D;
        _lambdaLabel.Name = "_lambdaLabel";
        _lambdaLabel.Padding = new Padding(5);
        _lambdaLabel.Size = new Size(645, 46);
        _lambdaLabel.TabIndex = 4;
        // 
        // _shortTrim1Label
        // 
        _shortTrim1Label.AccessibleName = "Short trim bank 1";
        _shortTrim1Label.AccessibleRole = AccessibleRole.StaticText;
        _shortTrim1Label.BackColor = SystemColors.Control;
        _shortTrim1Label.Caption = "Short trim bank 1";
        _shortTrim1Label.DecimalPlaces = 1;
        _shortTrim1Label.Dimension = "%";
        _shortTrim1Label.Dock = DockStyle.Fill;
        _shortTrim1Label.FixedDecimalPointPosition = 96;
        _shortTrim1Label.ForeColor = SystemColors.ControlText;
        _shortTrim1Label.LayoutManager = _fuelValueLayoutManager;
        _shortTrim1Label.Margin = new Padding(10);
        _shortTrim1Label.MaximumValue = 25D;
        _shortTrim1Label.MinimumValue = -25D;
        _shortTrim1Label.Name = "_shortTrim1Label";
        _shortTrim1Label.Padding = new Padding(5);
        _shortTrim1Label.Size = new Size(645, 46);
        _shortTrim1Label.TabIndex = 5;
        // 
        // _longTrim1Label
        // 
        _longTrim1Label.AccessibleName = "Long trim bank 1";
        _longTrim1Label.AccessibleRole = AccessibleRole.StaticText;
        _longTrim1Label.BackColor = SystemColors.Control;
        _longTrim1Label.Caption = "Long trim bank 1";
        _longTrim1Label.DecimalPlaces = 1;
        _longTrim1Label.Dimension = "%";
        _longTrim1Label.Dock = DockStyle.Fill;
        _longTrim1Label.FixedDecimalPointPosition = 96;
        _longTrim1Label.ForeColor = SystemColors.ControlText;
        _longTrim1Label.LayoutManager = _fuelValueLayoutManager;
        _longTrim1Label.Margin = new Padding(10);
        _longTrim1Label.MaximumValue = 25D;
        _longTrim1Label.MinimumValue = -25D;
        _longTrim1Label.Name = "_longTrim1Label";
        _longTrim1Label.Padding = new Padding(5);
        _longTrim1Label.Size = new Size(645, 46);
        _longTrim1Label.TabIndex = 6;
        // 
        // _shortTrim2Label
        // 
        _shortTrim2Label.AccessibleName = "Short trim bank 2";
        _shortTrim2Label.AccessibleRole = AccessibleRole.StaticText;
        _shortTrim2Label.BackColor = SystemColors.Control;
        _shortTrim2Label.Caption = "Short trim bank 2";
        _shortTrim2Label.DecimalPlaces = 1;
        _shortTrim2Label.Dimension = "%";
        _shortTrim2Label.Dock = DockStyle.Fill;
        _shortTrim2Label.FixedDecimalPointPosition = 96;
        _shortTrim2Label.ForeColor = SystemColors.ControlText;
        _shortTrim2Label.LayoutManager = _fuelValueLayoutManager;
        _shortTrim2Label.Margin = new Padding(10);
        _shortTrim2Label.MaximumValue = 25D;
        _shortTrim2Label.MinimumValue = -25D;
        _shortTrim2Label.Name = "_shortTrim2Label";
        _shortTrim2Label.Padding = new Padding(5);
        _shortTrim2Label.Size = new Size(645, 46);
        _shortTrim2Label.TabIndex = 7;
        // 
        // _longTrim2Label
        // 
        _longTrim2Label.AccessibleName = "Long trim bank 2";
        _longTrim2Label.AccessibleRole = AccessibleRole.StaticText;
        _longTrim2Label.BackColor = SystemColors.Control;
        _longTrim2Label.Caption = "Long trim bank 2";
        _longTrim2Label.DecimalPlaces = 1;
        _longTrim2Label.Dimension = "%";
        _longTrim2Label.Dock = DockStyle.Fill;
        _longTrim2Label.FixedDecimalPointPosition = 96;
        _longTrim2Label.ForeColor = SystemColors.ControlText;
        _longTrim2Label.LayoutManager = _fuelValueLayoutManager;
        _longTrim2Label.Margin = new Padding(10);
        _longTrim2Label.MaximumValue = 25D;
        _longTrim2Label.MinimumValue = -25D;
        _longTrim2Label.Name = "_longTrim2Label";
        _longTrim2Label.Padding = new Padding(5);
        _longTrim2Label.Size = new Size(645, 46);
        _longTrim2Label.TabIndex = 8;
        // 
        // _vehicleGroupBox
        // 
        _vehicleGroupBox.AutoSize = true;
        _vehicleGroupBox.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _vehicleGroupBox.Controls.Add(_vehicleValueLayout);
        _vehicleGroupBox.Dock = DockStyle.Fill;
        _vehicleGroupBox.FlatStyle = FlatStyle.Popup;
        _vehicleGroupBox.Margin = new Padding(8, 10, 8, 10);
        _vehicleGroupBox.Name = "_vehicleGroupBox";
        _vehicleGroupBox.Padding = new Padding(9, 10, 9, 10);
        _vehicleGroupBox.Size = new Size(691, 390);
        _vehicleGroupBox.TabIndex = 2;
        _vehicleGroupBox.TabStop = false;
        _vehicleGroupBox.Text = "Vehicle and environment";
        // 
        // _vehicleValueLayout
        // 
        _vehicleValueLayout.AutoSize = true;
        _vehicleValueLayout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _vehicleValueLayout.ColumnCount = 1;
        _vehicleValueLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        _vehicleValueLayout.Controls.Add(_obdSpeedLabel, 0, 0);
        _vehicleValueLayout.Controls.Add(_moduleVoltageLabel, 0, 1);
        _vehicleValueLayout.Controls.Add(_hybridBatteryLabel, 0, 2);
        _vehicleValueLayout.Controls.Add(_ambientLabel, 0, 3);
        _vehicleValueLayout.Controls.Add(_lateralLabel, 0, 4);
        _vehicleValueLayout.Controls.Add(_transmissionTemperatureLabel, 0, 5);
        _vehicleValueLayout.Controls.Add(_cylinderHeadLabel, 0, 6);
        _vehicleValueLayout.Controls.Add(_gearLabel, 0, 7);
        _vehicleValueLayout.Dock = DockStyle.Fill;
        _vehicleValueLayout.Margin = new Padding(4, 5, 4, 5);
        _vehicleValueLayout.Name = "_vehicleValueLayout";
        _vehicleValueLayout.RowCount = 8;
        _vehicleValueLayout.RowStyles.Add(new RowStyle());
        _vehicleValueLayout.RowStyles.Add(new RowStyle());
        _vehicleValueLayout.RowStyles.Add(new RowStyle());
        _vehicleValueLayout.RowStyles.Add(new RowStyle());
        _vehicleValueLayout.RowStyles.Add(new RowStyle());
        _vehicleValueLayout.RowStyles.Add(new RowStyle());
        _vehicleValueLayout.RowStyles.Add(new RowStyle());
        _vehicleValueLayout.RowStyles.Add(new RowStyle());
        _vehicleValueLayout.Size = new Size(665, 528);
        _vehicleValueLayout.TabIndex = 0;
        // 
        // _obdSpeedLabel
        // 
        _obdSpeedLabel.AccessibleName = "OBD2 speed";
        _obdSpeedLabel.AccessibleRole = AccessibleRole.StaticText;
        _obdSpeedLabel.BackColor = SystemColors.Control;
        _obdSpeedLabel.Caption = "OBD2 speed";
        _obdSpeedLabel.DecimalPlaces = 1;
        _obdSpeedLabel.Dimension = "km/h";
        _obdSpeedLabel.Dock = DockStyle.Fill;
        _obdSpeedLabel.FixedDecimalPointPosition = 96;
        _obdSpeedLabel.ForeColor = SystemColors.ControlText;
        _obdSpeedLabel.LayoutManager = _vehicleValueLayoutManager;
        _obdSpeedLabel.Margin = new Padding(10);
        _obdSpeedLabel.MaximumValue = 250D;
        _obdSpeedLabel.MinimumValue = 0D;
        _obdSpeedLabel.Name = "_obdSpeedLabel";
        _obdSpeedLabel.Padding = new Padding(5);
        _obdSpeedLabel.Size = new Size(645, 46);
        _obdSpeedLabel.TabIndex = 0;
        _obdSpeedLabel.ValueEffectRendering = ValueEffectRendering.Bar | ValueEffectRendering.NewValueInertia | ValueEffectRendering.ResetInertia | ValueEffectRendering.IndicateLastValue | ValueEffectRendering.IndicateHighestValue | ValueEffectRendering.HighlightAverage;
        // 
        // _moduleVoltageLabel
        // 
        _moduleVoltageLabel.AccessibleName = "Module voltage";
        _moduleVoltageLabel.AccessibleRole = AccessibleRole.StaticText;
        _moduleVoltageLabel.BackColor = SystemColors.Control;
        _moduleVoltageLabel.Caption = "Module voltage";
        _moduleVoltageLabel.DecimalPlaces = 2;
        _moduleVoltageLabel.Dimension = "V";
        _moduleVoltageLabel.Dock = DockStyle.Fill;
        _moduleVoltageLabel.FixedDecimalPointPosition = 96;
        _moduleVoltageLabel.ForeColor = SystemColors.ControlText;
        _moduleVoltageLabel.LayoutManager = _vehicleValueLayoutManager;
        _moduleVoltageLabel.Margin = new Padding(10);
        _moduleVoltageLabel.MaximumValue = 16D;
        _moduleVoltageLabel.MinimumValue = 0D;
        _moduleVoltageLabel.Name = "_moduleVoltageLabel";
        _moduleVoltageLabel.Padding = new Padding(5);
        _moduleVoltageLabel.Size = new Size(645, 46);
        _moduleVoltageLabel.TabIndex = 1;
        // 
        // _hybridBatteryLabel
        // 
        _hybridBatteryLabel.AccessibleName = "Hybrid battery";
        _hybridBatteryLabel.AccessibleRole = AccessibleRole.StaticText;
        _hybridBatteryLabel.BackColor = SystemColors.Control;
        _hybridBatteryLabel.Caption = "Hybrid battery";
        _hybridBatteryLabel.DecimalPlaces = 1;
        _hybridBatteryLabel.Dimension = "%";
        _hybridBatteryLabel.Dock = DockStyle.Fill;
        _hybridBatteryLabel.FixedDecimalPointPosition = 96;
        _hybridBatteryLabel.ForeColor = SystemColors.ControlText;
        _hybridBatteryLabel.LayoutManager = _vehicleValueLayoutManager;
        _hybridBatteryLabel.Margin = new Padding(10);
        _hybridBatteryLabel.MaximumValue = 100D;
        _hybridBatteryLabel.MinimumValue = 0D;
        _hybridBatteryLabel.Name = "_hybridBatteryLabel";
        _hybridBatteryLabel.Padding = new Padding(5);
        _hybridBatteryLabel.Size = new Size(645, 46);
        _hybridBatteryLabel.TabIndex = 2;
        // 
        // _ambientLabel
        // 
        _ambientLabel.AccessibleName = "Ambient";
        _ambientLabel.AccessibleRole = AccessibleRole.StaticText;
        _ambientLabel.BackColor = SystemColors.Control;
        _ambientLabel.Caption = "Ambient";
        _ambientLabel.DecimalPlaces = 0;
        _ambientLabel.Dimension = "°C";
        _ambientLabel.Dock = DockStyle.Fill;
        _ambientLabel.FixedDecimalPointPosition = 96;
        _ambientLabel.ForeColor = SystemColors.ControlText;
        _ambientLabel.LayoutManager = _vehicleValueLayoutManager;
        _ambientLabel.Margin = new Padding(10);
        _ambientLabel.MaximumValue = 60D;
        _ambientLabel.MinimumValue = -40D;
        _ambientLabel.Name = "_ambientLabel";
        _ambientLabel.Padding = new Padding(5);
        _ambientLabel.Size = new Size(645, 46);
        _ambientLabel.TabIndex = 3;
        // 
        // _lateralLabel
        // 
        _lateralLabel.AccessibleName = "Lateral (GPS course)";
        _lateralLabel.AccessibleRole = AccessibleRole.StaticText;
        _lateralLabel.BackColor = SystemColors.Control;
        _lateralLabel.Caption = "Lateral (GPS course)";
        _lateralLabel.DecimalPlaces = 2;
        _lateralLabel.Dimension = "g";
        _lateralLabel.Dock = DockStyle.Fill;
        _lateralLabel.FixedDecimalPointPosition = 96;
        _lateralLabel.ForeColor = SystemColors.ControlText;
        _lateralLabel.LayoutManager = _vehicleValueLayoutManager;
        _lateralLabel.Margin = new Padding(10);
        _lateralLabel.MaximumValue = 1D;
        _lateralLabel.MinimumValue = -1D;
        _lateralLabel.Name = "_lateralLabel";
        _lateralLabel.Padding = new Padding(5);
        _lateralLabel.Size = new Size(645, 46);
        _lateralLabel.TabIndex = 4;
        _lateralLabel.ValueEffectRendering = ValueEffectRendering.Bar | ValueEffectRendering.NewValueInertia | ValueEffectRendering.ResetInertia | ValueEffectRendering.IndicateLastValue | ValueEffectRendering.IndicateHighestValue | ValueEffectRendering.HighlightAverage;
        // 
        // _transmissionTemperatureLabel
        // 
        _transmissionTemperatureLabel.AccessibleName = "Transmission fluid";
        _transmissionTemperatureLabel.AccessibleRole = AccessibleRole.StaticText;
        _transmissionTemperatureLabel.BackColor = SystemColors.Control;
        _transmissionTemperatureLabel.Caption = "Transmission fluid";
        _transmissionTemperatureLabel.DecimalPlaces = 0;
        _transmissionTemperatureLabel.Dimension = "°C";
        _transmissionTemperatureLabel.Dock = DockStyle.Fill;
        _transmissionTemperatureLabel.FixedDecimalPointPosition = 96;
        _transmissionTemperatureLabel.ForeColor = SystemColors.ControlText;
        _transmissionTemperatureLabel.LayoutManager = _vehicleValueLayoutManager;
        _transmissionTemperatureLabel.Margin = new Padding(10);
        _transmissionTemperatureLabel.MaximumValue = 150D;
        _transmissionTemperatureLabel.MinimumValue = -40D;
        _transmissionTemperatureLabel.Name = "_transmissionTemperatureLabel";
        _transmissionTemperatureLabel.Padding = new Padding(5);
        _transmissionTemperatureLabel.Size = new Size(645, 46);
        _transmissionTemperatureLabel.TabIndex = 5;
        // 
        // _cylinderHeadLabel
        // 
        _cylinderHeadLabel.AccessibleName = "Cylinder head";
        _cylinderHeadLabel.AccessibleRole = AccessibleRole.StaticText;
        _cylinderHeadLabel.BackColor = SystemColors.Control;
        _cylinderHeadLabel.Caption = "Cylinder head";
        _cylinderHeadLabel.DecimalPlaces = 0;
        _cylinderHeadLabel.Dimension = "°C";
        _cylinderHeadLabel.Dock = DockStyle.Fill;
        _cylinderHeadLabel.FixedDecimalPointPosition = 96;
        _cylinderHeadLabel.ForeColor = SystemColors.ControlText;
        _cylinderHeadLabel.LayoutManager = _vehicleValueLayoutManager;
        _cylinderHeadLabel.Margin = new Padding(10);
        _cylinderHeadLabel.MaximumValue = 150D;
        _cylinderHeadLabel.MinimumValue = -40D;
        _cylinderHeadLabel.Name = "_cylinderHeadLabel";
        _cylinderHeadLabel.Padding = new Padding(5);
        _cylinderHeadLabel.Size = new Size(645, 46);
        _cylinderHeadLabel.TabIndex = 6;
        // 
        // _gearLabel
        // 
        _gearLabel.AccessibleName = "Gear (transmission)";
        _gearLabel.AccessibleRole = AccessibleRole.StaticText;
        _gearLabel.BackColor = SystemColors.Control;
        _gearLabel.Caption = "Gear (transmission)";
        _gearLabel.DecimalPlaces = 0;
        _gearLabel.Dock = DockStyle.Fill;
        _gearLabel.FixedDecimalPointPosition = 96;
        _gearLabel.ForeColor = SystemColors.ControlText;
        _gearLabel.LayoutManager = _vehicleValueLayoutManager;
        _gearLabel.Margin = new Padding(10);
        _gearLabel.MaximumValue = 10D;
        _gearLabel.MinimumValue = 0D;
        _gearLabel.Name = "_gearLabel";
        _gearLabel.Padding = new Padding(5);
        _gearLabel.Size = new Size(645, 46);
        _gearLabel.TabIndex = 7;
        // 
        // _obdStatusLabel
        // 
        _obdStatusLabel.AutoEllipsis = true;
        _obdStatusLabel.AutoSize = true;
        _obdStatusLabel.Dock = DockStyle.Fill;
        _obdStatusLabel.Margin = new Padding(10);
        _obdStatusLabel.Name = "_obdStatusLabel";
        _obdStatusLabel.Size = new Size(1395, 32);
        _obdStatusLabel.TabIndex = 2;
        _obdStatusLabel.Text = "OBD2 not connected.";
        _obdStatusLabel.TextAlign = ContentAlignment.MiddleLeft;
        // 
        // ObdDataTabView
        // 
        AccessibleName = "Other OBD data";
        AutoScaleMode = AutoScaleMode.Inherit;
        AutoScroll = true;
        Controls.Add(_obdDataLayout);
        Margin = new Padding(4, 5, 4, 5);
        Name = "ObdDataTabView";
        Size = new Size(1415, 809);
        VisualStylesMode = VisualStylesMode.Net11;
        _obdDataLayout.ResumeLayout(false);
        _obdDataLayout.PerformLayout();
        _rightColumnLayout.ResumeLayout(false);
        _rightColumnLayout.PerformLayout();
        _engineGroupBox.ResumeLayout(false);
        _engineGroupBox.PerformLayout();
        _engineValueLayout.ResumeLayout(false);
        _engineValueLayout.PerformLayout();
        _fuelGroupBox.ResumeLayout(false);
        _fuelGroupBox.PerformLayout();
        _fuelValueLayout.ResumeLayout(false);
        _fuelValueLayout.PerformLayout();
        _vehicleGroupBox.ResumeLayout(false);
        _vehicleGroupBox.PerformLayout();
        _vehicleValueLayout.ResumeLayout(false);
        _vehicleValueLayout.PerformLayout();
        ResumeLayout(false);
        PerformLayout();
    }

    private TableLayoutPanel _obdDataLayout;
    private TableLayoutPanel _rightColumnLayout;
    private Label _obdStatusLabel;
    private GroupBox _engineGroupBox;
    private TableLayoutPanel _engineValueLayout;
    private ValueLabelLayoutManager _engineValueLayoutManager;
    private AnimatedValueLabel _rpmLabel;
    private AnimatedValueLabel _engineLoadLabel;
    private AnimatedValueLabel _absoluteLoadLabel;
    private AnimatedValueLabel _coolantLabel;
    private AnimatedValueLabel _commandedThrottleLabel;
    private AnimatedValueLabel _throttleLabel;
    private AnimatedValueLabel _pedalLabel;
    private AnimatedValueLabel _relativePedalLabel;
    private GroupBox _fuelGroupBox;
    private TableLayoutPanel _fuelValueLayout;
    private ValueLabelLayoutManager _fuelValueLayoutManager;
    private AnimatedValueLabel _fuelLevelLabel;
    private AnimatedValueLabel _fuelRateLabel;
    private AnimatedValueLabel _fuelMassRateLabel;
    private AnimatedValueLabel _massAirFlowLabel;
    private AnimatedValueLabel _lambdaLabel;
    private AnimatedValueLabel _shortTrim1Label;
    private AnimatedValueLabel _longTrim1Label;
    private AnimatedValueLabel _shortTrim2Label;
    private AnimatedValueLabel _longTrim2Label;
    private GroupBox _vehicleGroupBox;
    private TableLayoutPanel _vehicleValueLayout;
    private ValueLabelLayoutManager _vehicleValueLayoutManager;
    private AnimatedValueLabel _obdSpeedLabel;
    private AnimatedValueLabel _moduleVoltageLabel;
    private AnimatedValueLabel _hybridBatteryLabel;
    private AnimatedValueLabel _ambientLabel;
    private AnimatedValueLabel _lateralLabel;
    private AnimatedValueLabel _transmissionTemperatureLabel;
    private AnimatedValueLabel _cylinderHeadLabel;
    private AnimatedValueLabel _gearLabel;
}
