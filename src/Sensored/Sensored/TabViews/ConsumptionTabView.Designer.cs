#nullable disable

namespace Sensored.TabViews;

partial class ConsumptionTabView
{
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
        _split = new SplitContainer();
        _summaryLayout = new TableLayoutPanel();
        _liveEconomyCaption = new Label();
        _liveEconomyValue = new Label();
        _liveEconomyUnit = new Label();
        _liveEconomySource = new Label();
        _fuelInTankCaption = new Label();
        _fuelInTankValue = new Label();
        _fuelInTankUnit = new Label();
        _tankCapacityCaption = new Label();
        _tankCapacityValue = new Label();
        _tankCapacityUnit = new Label();
        _fuelUsedCaption = new Label();
        _fuelUsedValue = new Label();
        _fuelUsedUnit = new Label();
        _distanceCaption = new Label();
        _distanceValue = new Label();
        _distanceUnit = new Label();
        _economyCaption = new Label();
        _economyValue = new Label();
        _economyUnit = new Label();
        _sportinessCaption = new Label();
        _sportinessValue = new Label();
        _sportinessUnit = new Label();
        _batteryDriveCaption = new Label();
        _batteryDriveValue = new Label();
        _batteryDriveUnit = new Label();
        _sourceCaption = new Label();
        _sourceValue = new Label();
        _carProfileCaption = new Label();
        _carProfileValue = new Label();
        _vinCaption = new Label();
        _vinValue = new Label();
        _folderCaption = new Label();
        _folderValue = new Label();
        _histogram = new ConsumptionHistogram();
        ((System.ComponentModel.ISupportInitialize)_split).BeginInit();
        _split.Panel1.SuspendLayout();
        _split.Panel2.SuspendLayout();
        _split.SuspendLayout();
        _summaryLayout.SuspendLayout();
        SuspendLayout();
        // 
        // _split
        // 
        _split.Dock = DockStyle.Fill;
        _split.FixedPanel = FixedPanel.Panel1;
        _split.Location = new Point(0, 0);
        _split.Margin = new Padding(0);
        _split.Name = "_split";
        // 
        // _split.Panel1
        // 
        _split.Panel1.AccessibleName = "Consumption summary";
        _split.Panel1.AutoScroll = true;
        _split.Panel1.Controls.Add(_summaryLayout);
        _split.Panel1.Padding = new Padding(4, 5, 4, 5);
        // 
        // _split.Panel2
        // 
        _split.Panel2.Controls.Add(_histogram);
        _split.Panel2.Padding = new Padding(4, 5, 4, 5);
        _split.Size = new Size(974, 650);
        _split.SplitterDistance = 400;
        _split.SplitterWidth = 9;
        _split.TabIndex = 0;
        _split.TabStop = false;
        _split.SplitterMoving += Split_SplitterMoving;
        _split.SplitterMoved += Split_SplitterMoved;
        _split.Paint += Split_Paint;
        // 
        // _summaryLayout
        // 
        _summaryLayout.AccessibleName = "Consumption summary";
        _summaryLayout.AutoSize = true;
        _summaryLayout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _summaryLayout.ColumnCount = 3;
        _summaryLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        _summaryLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _summaryLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _summaryLayout.Controls.Add(_liveEconomyCaption, 0, 0);
        _summaryLayout.Controls.Add(_liveEconomyValue, 1, 0);
        _summaryLayout.Controls.Add(_liveEconomyUnit, 2, 0);
        _summaryLayout.Controls.Add(_liveEconomySource, 0, 1);
        _summaryLayout.Controls.Add(_fuelInTankCaption, 0, 2);
        _summaryLayout.Controls.Add(_fuelInTankValue, 1, 2);
        _summaryLayout.Controls.Add(_fuelInTankUnit, 2, 2);
        _summaryLayout.Controls.Add(_tankCapacityCaption, 0, 3);
        _summaryLayout.Controls.Add(_tankCapacityValue, 1, 3);
        _summaryLayout.Controls.Add(_tankCapacityUnit, 2, 3);
        _summaryLayout.Controls.Add(_fuelUsedCaption, 0, 4);
        _summaryLayout.Controls.Add(_fuelUsedValue, 1, 4);
        _summaryLayout.Controls.Add(_fuelUsedUnit, 2, 4);
        _summaryLayout.Controls.Add(_distanceCaption, 0, 5);
        _summaryLayout.Controls.Add(_distanceValue, 1, 5);
        _summaryLayout.Controls.Add(_distanceUnit, 2, 5);
        _summaryLayout.Controls.Add(_economyCaption, 0, 6);
        _summaryLayout.Controls.Add(_economyValue, 1, 6);
        _summaryLayout.Controls.Add(_economyUnit, 2, 6);
        _summaryLayout.Controls.Add(_sportinessCaption, 0, 7);
        _summaryLayout.Controls.Add(_sportinessValue, 1, 7);
        _summaryLayout.Controls.Add(_sportinessUnit, 2, 7);
        _summaryLayout.Controls.Add(_batteryDriveCaption, 0, 8);
        _summaryLayout.Controls.Add(_batteryDriveValue, 1, 8);
        _summaryLayout.Controls.Add(_batteryDriveUnit, 2, 8);
        _summaryLayout.Controls.Add(_sourceCaption, 0, 9);
        _summaryLayout.Controls.Add(_sourceValue, 1, 9);
        _summaryLayout.Controls.Add(_carProfileCaption, 0, 10);
        _summaryLayout.Controls.Add(_carProfileValue, 0, 11);
        _summaryLayout.Controls.Add(_vinCaption, 0, 12);
        _summaryLayout.Controls.Add(_vinValue, 0, 13);
        _summaryLayout.Controls.Add(_folderCaption, 0, 14);
        _summaryLayout.Controls.Add(_folderValue, 0, 15);
        _summaryLayout.Dock = DockStyle.Top;
        _summaryLayout.Location = new Point(4, 5);
        _summaryLayout.Margin = new Padding(0);
        _summaryLayout.Name = "_summaryLayout";
        _summaryLayout.RowCount = 16;
        _summaryLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _summaryLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _summaryLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _summaryLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _summaryLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _summaryLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _summaryLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _summaryLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _summaryLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _summaryLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _summaryLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _summaryLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _summaryLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _summaryLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _summaryLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _summaryLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _summaryLayout.Size = new Size(383, 520);
        _summaryLayout.TabIndex = 0;
        // 
        // _liveEconomyCaption
        // 
        _liveEconomyCaption.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _liveEconomyCaption.AutoSize = true;
        _liveEconomyCaption.Location = new Point(4, 5);
        _liveEconomyCaption.Margin = new Padding(4, 5, 4, 0);
        _liveEconomyCaption.Name = "_liveEconomyCaption";
        _liveEconomyCaption.Size = new Size(250, 32);
        _liveEconomyCaption.TabIndex = 0;
        _liveEconomyCaption.Text = "Current economy";
        _liveEconomyCaption.Visible = false;
        // 
        // _liveEconomyValue
        // 
        _liveEconomyValue.Anchor = AnchorStyles.Right;
        _liveEconomyValue.AutoSize = true;
        _liveEconomyValue.Location = new Point(262, 5);
        _liveEconomyValue.Margin = new Padding(4, 5, 4, 0);
        _liveEconomyValue.Name = "_liveEconomyValue";
        _liveEconomyValue.Size = new Size(40, 32);
        _liveEconomyValue.TabIndex = 1;
        _liveEconomyValue.Text = "---";
        _liveEconomyValue.TextAlign = ContentAlignment.MiddleRight;
        _liveEconomyValue.Visible = false;
        // 
        // _liveEconomyUnit
        // 
        _liveEconomyUnit.Anchor = AnchorStyles.Left;
        _liveEconomyUnit.AutoSize = true;
        _liveEconomyUnit.Location = new Point(310, 5);
        _liveEconomyUnit.Margin = new Padding(4, 5, 4, 0);
        _liveEconomyUnit.Name = "_liveEconomyUnit";
        _liveEconomyUnit.Size = new Size(0, 32);
        _liveEconomyUnit.TabIndex = 2;
        _liveEconomyUnit.Visible = false;
        // 
        // _liveEconomySource
        // 
        _liveEconomySource.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _liveEconomySource.AutoSize = true;
        _summaryLayout.SetColumnSpan(_liveEconomySource, 3);
        _liveEconomySource.Location = new Point(20, 37);
        _liveEconomySource.Margin = new Padding(20, 0, 4, 10);
        _liveEconomySource.Name = "_liveEconomySource";
        _liveEconomySource.Size = new Size(359, 32);
        _liveEconomySource.TabIndex = 3;
        _liveEconomySource.Text = "Source: ---";
        _liveEconomySource.Visible = false;
        // 
        // _fuelInTankCaption
        // 
        _fuelInTankCaption.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _fuelInTankCaption.AutoSize = true;
        _fuelInTankCaption.Location = new Point(4, 5);
        _fuelInTankCaption.Margin = new Padding(4, 5, 4, 5);
        _fuelInTankCaption.Name = "_fuelInTankCaption";
        _fuelInTankCaption.Size = new Size(250, 32);
        _fuelInTankCaption.TabIndex = 4;
        _fuelInTankCaption.Text = "Fuel in tank";
        // 
        // _fuelInTankValue
        // 
        _fuelInTankValue.Anchor = AnchorStyles.Right;
        _fuelInTankValue.AutoSize = true;
        _fuelInTankValue.Location = new Point(262, 5);
        _fuelInTankValue.Margin = new Padding(4, 5, 4, 5);
        _fuelInTankValue.Name = "_fuelInTankValue";
        _fuelInTankValue.Size = new Size(40, 32);
        _fuelInTankValue.TabIndex = 5;
        _fuelInTankValue.Text = "---";
        _fuelInTankValue.TextAlign = ContentAlignment.MiddleRight;
        // 
        // _fuelInTankUnit
        // 
        _fuelInTankUnit.Anchor = AnchorStyles.Left;
        _fuelInTankUnit.AutoSize = true;
        _fuelInTankUnit.Location = new Point(310, 5);
        _fuelInTankUnit.Margin = new Padding(4, 5, 4, 5);
        _fuelInTankUnit.Name = "_fuelInTankUnit";
        _fuelInTankUnit.Size = new Size(0, 32);
        _fuelInTankUnit.TabIndex = 6;
        // 
        // _tankCapacityCaption
        // 
        _tankCapacityCaption.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _tankCapacityCaption.AutoSize = true;
        _tankCapacityCaption.Location = new Point(4, 47);
        _tankCapacityCaption.Margin = new Padding(4, 5, 4, 5);
        _tankCapacityCaption.Name = "_tankCapacityCaption";
        _tankCapacityCaption.Size = new Size(250, 32);
        _tankCapacityCaption.TabIndex = 7;
        _tankCapacityCaption.Text = "Tank capacity";
        // 
        // _tankCapacityValue
        // 
        _tankCapacityValue.Anchor = AnchorStyles.Right;
        _tankCapacityValue.AutoSize = true;
        _tankCapacityValue.Location = new Point(262, 47);
        _tankCapacityValue.Margin = new Padding(4, 5, 4, 5);
        _tankCapacityValue.Name = "_tankCapacityValue";
        _tankCapacityValue.Size = new Size(40, 32);
        _tankCapacityValue.TabIndex = 8;
        _tankCapacityValue.Text = "---";
        _tankCapacityValue.TextAlign = ContentAlignment.MiddleRight;
        // 
        // _tankCapacityUnit
        // 
        _tankCapacityUnit.Anchor = AnchorStyles.Left;
        _tankCapacityUnit.AutoSize = true;
        _tankCapacityUnit.Location = new Point(310, 47);
        _tankCapacityUnit.Margin = new Padding(4, 5, 4, 5);
        _tankCapacityUnit.Name = "_tankCapacityUnit";
        _tankCapacityUnit.Size = new Size(0, 32);
        _tankCapacityUnit.TabIndex = 9;
        // 
        // _fuelUsedCaption
        // 
        _fuelUsedCaption.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _fuelUsedCaption.AutoSize = true;
        _fuelUsedCaption.Location = new Point(4, 89);
        _fuelUsedCaption.Margin = new Padding(4, 5, 4, 5);
        _fuelUsedCaption.Name = "_fuelUsedCaption";
        _fuelUsedCaption.Size = new Size(250, 32);
        _fuelUsedCaption.TabIndex = 10;
        _fuelUsedCaption.Text = "Fuel used (session)";
        // 
        // _fuelUsedValue
        // 
        _fuelUsedValue.Anchor = AnchorStyles.Right;
        _fuelUsedValue.AutoSize = true;
        _fuelUsedValue.Location = new Point(262, 89);
        _fuelUsedValue.Margin = new Padding(4, 5, 4, 5);
        _fuelUsedValue.Name = "_fuelUsedValue";
        _fuelUsedValue.Size = new Size(40, 32);
        _fuelUsedValue.TabIndex = 11;
        _fuelUsedValue.Text = "---";
        _fuelUsedValue.TextAlign = ContentAlignment.MiddleRight;
        // 
        // _fuelUsedUnit
        // 
        _fuelUsedUnit.Anchor = AnchorStyles.Left;
        _fuelUsedUnit.AutoSize = true;
        _fuelUsedUnit.Location = new Point(310, 89);
        _fuelUsedUnit.Margin = new Padding(4, 5, 4, 5);
        _fuelUsedUnit.Name = "_fuelUsedUnit";
        _fuelUsedUnit.Size = new Size(0, 32);
        _fuelUsedUnit.TabIndex = 12;
        // 
        // _distanceCaption
        // 
        _distanceCaption.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _distanceCaption.AutoSize = true;
        _distanceCaption.Location = new Point(4, 131);
        _distanceCaption.Margin = new Padding(4, 5, 4, 5);
        _distanceCaption.Name = "_distanceCaption";
        _distanceCaption.Size = new Size(250, 32);
        _distanceCaption.TabIndex = 13;
        _distanceCaption.Text = "Distance (session)";
        // 
        // _distanceValue
        // 
        _distanceValue.Anchor = AnchorStyles.Right;
        _distanceValue.AutoSize = true;
        _distanceValue.Location = new Point(262, 131);
        _distanceValue.Margin = new Padding(4, 5, 4, 5);
        _distanceValue.Name = "_distanceValue";
        _distanceValue.Size = new Size(40, 32);
        _distanceValue.TabIndex = 14;
        _distanceValue.Text = "---";
        _distanceValue.TextAlign = ContentAlignment.MiddleRight;
        // 
        // _distanceUnit
        // 
        _distanceUnit.Anchor = AnchorStyles.Left;
        _distanceUnit.AutoSize = true;
        _distanceUnit.Location = new Point(310, 131);
        _distanceUnit.Margin = new Padding(4, 5, 4, 5);
        _distanceUnit.Name = "_distanceUnit";
        _distanceUnit.Size = new Size(0, 32);
        _distanceUnit.TabIndex = 15;
        // 
        // _economyCaption
        // 
        _economyCaption.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _economyCaption.AutoSize = true;
        _economyCaption.Location = new Point(4, 173);
        _economyCaption.Margin = new Padding(4, 5, 4, 5);
        _economyCaption.Name = "_economyCaption";
        _economyCaption.Size = new Size(250, 32);
        _economyCaption.TabIndex = 16;
        _economyCaption.Text = "Economy (session)";
        // 
        // _economyValue
        // 
        _economyValue.Anchor = AnchorStyles.Right;
        _economyValue.AutoSize = true;
        _economyValue.Location = new Point(262, 173);
        _economyValue.Margin = new Padding(4, 5, 4, 5);
        _economyValue.Name = "_economyValue";
        _economyValue.Size = new Size(40, 32);
        _economyValue.TabIndex = 17;
        _economyValue.Text = "---";
        _economyValue.TextAlign = ContentAlignment.MiddleRight;
        // 
        // _economyUnit
        // 
        _economyUnit.Anchor = AnchorStyles.Left;
        _economyUnit.AutoSize = true;
        _economyUnit.Location = new Point(310, 173);
        _economyUnit.Margin = new Padding(4, 5, 4, 5);
        _economyUnit.Name = "_economyUnit";
        _economyUnit.Size = new Size(0, 32);
        _economyUnit.TabIndex = 18;
        // 
        // _sportinessCaption
        // 
        _sportinessCaption.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _sportinessCaption.AutoSize = true;
        _sportinessCaption.Location = new Point(4, 215);
        _sportinessCaption.Margin = new Padding(4, 5, 4, 5);
        _sportinessCaption.Name = "_sportinessCaption";
        _sportinessCaption.Size = new Size(250, 32);
        _sportinessCaption.TabIndex = 19;
        _sportinessCaption.Text = "Sportiness (avg throttle)";
        // 
        // _sportinessValue
        // 
        _sportinessValue.Anchor = AnchorStyles.Right;
        _sportinessValue.AutoSize = true;
        _sportinessValue.Location = new Point(262, 215);
        _sportinessValue.Margin = new Padding(4, 5, 4, 5);
        _sportinessValue.Name = "_sportinessValue";
        _sportinessValue.Size = new Size(40, 32);
        _sportinessValue.TabIndex = 20;
        _sportinessValue.Text = "---";
        _sportinessValue.TextAlign = ContentAlignment.MiddleRight;
        // 
        // _sportinessUnit
        // 
        _sportinessUnit.Anchor = AnchorStyles.Left;
        _sportinessUnit.AutoSize = true;
        _sportinessUnit.Location = new Point(310, 215);
        _sportinessUnit.Margin = new Padding(4, 5, 4, 5);
        _sportinessUnit.Name = "_sportinessUnit";
        _sportinessUnit.Size = new Size(0, 32);
        _sportinessUnit.TabIndex = 21;
        // 
        // _batteryDriveCaption
        // 
        _batteryDriveCaption.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _batteryDriveCaption.AutoSize = true;
        _batteryDriveCaption.Location = new Point(4, 257);
        _batteryDriveCaption.Margin = new Padding(4, 5, 4, 5);
        _batteryDriveCaption.Name = "_batteryDriveCaption";
        _batteryDriveCaption.Size = new Size(250, 32);
        _batteryDriveCaption.TabIndex = 22;
        _batteryDriveCaption.Text = "Battery-only driving";
        // 
        // _batteryDriveValue
        // 
        _batteryDriveValue.Anchor = AnchorStyles.Right;
        _batteryDriveValue.AutoSize = true;
        _batteryDriveValue.Location = new Point(262, 257);
        _batteryDriveValue.Margin = new Padding(4, 5, 4, 5);
        _batteryDriveValue.Name = "_batteryDriveValue";
        _batteryDriveValue.Size = new Size(40, 32);
        _batteryDriveValue.TabIndex = 23;
        _batteryDriveValue.Text = "---";
        _batteryDriveValue.TextAlign = ContentAlignment.MiddleRight;
        // 
        // _batteryDriveUnit
        // 
        _batteryDriveUnit.Anchor = AnchorStyles.Left;
        _batteryDriveUnit.AutoSize = true;
        _batteryDriveUnit.Location = new Point(310, 257);
        _batteryDriveUnit.Margin = new Padding(4, 5, 4, 5);
        _batteryDriveUnit.Name = "_batteryDriveUnit";
        _batteryDriveUnit.Size = new Size(0, 32);
        _batteryDriveUnit.TabIndex = 24;
        // 
        // _sourceCaption
        // 
        _sourceCaption.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _sourceCaption.AutoSize = true;
        _sourceCaption.Location = new Point(4, 299);
        _sourceCaption.Margin = new Padding(4, 5, 4, 5);
        _sourceCaption.Name = "_sourceCaption";
        _sourceCaption.Size = new Size(250, 32);
        _sourceCaption.TabIndex = 25;
        _sourceCaption.Text = "Fuel data source";
        // 
        // _sourceValue
        // 
        _sourceValue.Anchor = AnchorStyles.Right;
        _sourceValue.AutoSize = true;
        _sourceValue.Location = new Point(262, 299);
        _sourceValue.Margin = new Padding(4, 5, 4, 5);
        _sourceValue.Name = "_sourceValue";
        _sourceValue.Size = new Size(40, 32);
        _sourceValue.TabIndex = 26;
        _sourceValue.Text = "---";
        _sourceValue.TextAlign = ContentAlignment.MiddleRight;
        // 
        // _carProfileCaption
        // 
        _carProfileCaption.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _carProfileCaption.AutoSize = true;
        _summaryLayout.SetColumnSpan(_carProfileCaption, 3);
        _carProfileCaption.Location = new Point(4, 356);
        _carProfileCaption.Margin = new Padding(4, 20, 4, 0);
        _carProfileCaption.Name = "_carProfileCaption";
        _carProfileCaption.Size = new Size(375, 32);
        _carProfileCaption.TabIndex = 27;
        _carProfileCaption.Text = "Car profile";
        // 
        // _carProfileValue
        // 
        _carProfileValue.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _carProfileValue.AutoEllipsis = true;
        _carProfileValue.AutoSize = true;
        _summaryLayout.SetColumnSpan(_carProfileValue, 3);
        _carProfileValue.Location = new Point(20, 388);
        _carProfileValue.Margin = new Padding(20, 0, 4, 5);
        _carProfileValue.Name = "_carProfileValue";
        _carProfileValue.Size = new Size(359, 32);
        _carProfileValue.TabIndex = 28;
        _carProfileValue.Text = "---";
        // 
        // _vinCaption
        // 
        _vinCaption.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _vinCaption.AutoSize = true;
        _summaryLayout.SetColumnSpan(_vinCaption, 3);
        _vinCaption.Location = new Point(4, 430);
        _vinCaption.Margin = new Padding(4, 5, 4, 0);
        _vinCaption.Name = "_vinCaption";
        _vinCaption.Size = new Size(375, 32);
        _vinCaption.TabIndex = 29;
        _vinCaption.Text = "VIN";
        // 
        // _vinValue
        // 
        _vinValue.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _vinValue.AutoEllipsis = true;
        _vinValue.AutoSize = true;
        _summaryLayout.SetColumnSpan(_vinValue, 3);
        _vinValue.Location = new Point(20, 462);
        _vinValue.Margin = new Padding(20, 0, 4, 5);
        _vinValue.Name = "_vinValue";
        _vinValue.Size = new Size(359, 32);
        _vinValue.TabIndex = 30;
        _vinValue.Text = "---";
        // 
        // _folderCaption
        // 
        _folderCaption.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _folderCaption.AutoSize = true;
        _summaryLayout.SetColumnSpan(_folderCaption, 3);
        _folderCaption.Location = new Point(4, 504);
        _folderCaption.Margin = new Padding(4, 5, 4, 0);
        _folderCaption.Name = "_folderCaption";
        _folderCaption.Size = new Size(375, 32);
        _folderCaption.TabIndex = 31;
        _folderCaption.Text = "Shared fuel folder";
        // 
        // _folderValue
        // 
        _folderValue.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _folderValue.AutoEllipsis = true;
        _folderValue.AutoSize = true;
        _summaryLayout.SetColumnSpan(_folderValue, 3);
        _folderValue.Location = new Point(20, 536);
        _folderValue.Margin = new Padding(20, 0, 4, 5);
        _folderValue.Name = "_folderValue";
        _folderValue.Size = new Size(359, 32);
        _folderValue.TabIndex = 32;
        _folderValue.Text = "---";
        // 
        // _histogram
        // 
        _histogram.AccessibleName = "Consumption histogram";
        _histogram.Dock = DockStyle.Fill;
        _histogram.Location = new Point(4, 5);
        _histogram.Margin = new Padding(0);
        _histogram.Name = "_histogram";
        _histogram.Size = new Size(557, 640);
        _histogram.TabIndex = 0;
        // 
        // ConsumptionTabView
        // 
        AccessibleName = "Consumption";
        AutoScaleMode = AutoScaleMode.Inherit;
        Controls.Add(_split);
        Margin = new Padding(4, 5, 4, 5);
        Name = "ConsumptionTabView";
        Size = new Size(974, 650);
        _summaryLayout.ResumeLayout(false);
        _summaryLayout.PerformLayout();
        _split.Panel1.ResumeLayout(false);
        _split.Panel1.PerformLayout();
        _split.Panel2.ResumeLayout(false);
        ((System.ComponentModel.ISupportInitialize)_split).EndInit();
        _split.ResumeLayout(false);
        ResumeLayout(false);
    }

    private System.ComponentModel.IContainer components = null;
    private SplitContainer _split;
    private TableLayoutPanel _summaryLayout;
    private Label _liveEconomyCaption;
    private Label _liveEconomyValue;
    private Label _liveEconomyUnit;
    private Label _liveEconomySource;
    private Label _fuelInTankCaption;
    private Label _fuelInTankValue;
    private Label _fuelInTankUnit;
    private Label _tankCapacityCaption;
    private Label _tankCapacityValue;
    private Label _tankCapacityUnit;
    private Label _fuelUsedCaption;
    private Label _fuelUsedValue;
    private Label _fuelUsedUnit;
    private Label _distanceCaption;
    private Label _distanceValue;
    private Label _distanceUnit;
    private Label _economyCaption;
    private Label _economyValue;
    private Label _economyUnit;
    private Label _sportinessCaption;
    private Label _sportinessValue;
    private Label _sportinessUnit;
    private Label _batteryDriveCaption;
    private Label _batteryDriveValue;
    private Label _batteryDriveUnit;
    private Label _sourceCaption;
    private Label _sourceValue;
    private Label _carProfileCaption;
    private Label _carProfileValue;
    private Label _vinCaption;
    private Label _vinValue;
    private Label _folderCaption;
    private Label _folderValue;
    private ConsumptionHistogram _histogram;
}
