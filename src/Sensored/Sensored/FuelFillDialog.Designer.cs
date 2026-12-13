#nullable disable

namespace Sensored;

partial class FuelFillDialog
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
        _layout = new TableLayoutPanel();
        _contentViewport = new Panel();
        _messageLabel = new Label();
        _amountLabel = new Label();
        _amountUpDown = new NumericUpDown();
        _beforeLabel = new Label();
        _beforeUpDown = new NumericUpDown();
        _afterLabel = new Label();
        _afterUpDown = new NumericUpDown();
        _startedAtLabel = new Label();
        _startedAtPicker = new DateTimePicker();
        _unitButton = new Button();
        _capacityLabel = new Label();
        _waitForPeakCheckBox = new CheckBox();
        _footerPanel = new TableLayoutPanel();
        _footerSpacer = new Label();
        _buttonPanel = new TableLayoutPanel();
        _cancelButton = new Button();
        _okButton = new Button();
        components = new System.ComponentModel.Container();
        _layout.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)_amountUpDown).BeginInit();
        ((System.ComponentModel.ISupportInitialize)_beforeUpDown).BeginInit();
        ((System.ComponentModel.ISupportInitialize)_afterUpDown).BeginInit();
        _footerPanel.SuspendLayout();
        _buttonPanel.SuspendLayout();
        SuspendLayout();
        //
        // _layout
        //
        _layout.AutoSize = true;
        _layout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _layout.ColumnCount = 3;
        _layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        _layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _layout.Controls.Add(_messageLabel, 0, 0);
        _layout.Controls.Add(_beforeLabel, 0, 1);
        _layout.Controls.Add(_beforeUpDown, 1, 1);
        _layout.Controls.Add(_afterLabel, 0, 2);
        _layout.Controls.Add(_afterUpDown, 1, 2);
        _layout.Controls.Add(_startedAtLabel, 0, 3);
        _layout.Controls.Add(_startedAtPicker, 1, 3);
        _layout.Controls.Add(_amountLabel, 0, 4);
        _layout.Controls.Add(_amountUpDown, 1, 4);
        _layout.Controls.Add(_unitButton, 2, 4);
        _layout.Controls.Add(_waitForPeakCheckBox, 0, 5);
        _layout.Controls.Add(_capacityLabel, 0, 6);
        _layout.Dock = DockStyle.Top;
        _layout.Location = new Point(12, 12);
        _layout.Name = "_layout";
        _layout.RowCount = 7;
        _layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _layout.SetColumnSpan(_messageLabel, 3);
        _layout.SetColumnSpan(_capacityLabel, 3);
        _layout.SetColumnSpan(_waitForPeakCheckBox, 3);
        _layout.SetColumnSpan(_startedAtPicker, 2);
        _layout.Size = new Size(416, 182);
        _layout.TabIndex = 0;
        //
        // _messageLabel
        //
        _messageLabel.AutoSize = true;
        _messageLabel.Location = new Point(3, 3);
        _messageLabel.Margin = new Padding(3, 3, 3, 12);
        _messageLabel.Dock = DockStyle.Fill;
        _messageLabel.Name = "_messageLabel";
        _messageLabel.Size = new Size(240, 15);
        _messageLabel.TabIndex = 0;
        _messageLabel.Text = "A tank fill was detected. How much fuel did you fill?";
        //
        // _beforeLabel
        //
        _beforeLabel.AutoSize = true;
        _beforeLabel.Anchor = AnchorStyles.Left;
        _beforeLabel.Name = "_beforeLabel";
        _beforeLabel.Text = "&Starting level (%)";
        _beforeLabel.TabIndex = 1;
        //
        // _beforeUpDown
        //
        _beforeUpDown.AutoSize = false;
        _beforeUpDown.AccessibleName = "Fuel level before filling in percent";
        _beforeUpDown.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _beforeUpDown.DecimalPlaces = 1;
        _beforeUpDown.Maximum = new decimal(new int[] { 100, 0, 0, 0 });
        _beforeUpDown.Name = "_beforeUpDown";
        _beforeUpDown.Size = new Size(200, 23);
        _beforeUpDown.TextAlign = HorizontalAlignment.Right;
        _beforeUpDown.TabIndex = 2;
        _beforeUpDown.ValueChanged += OnAmountChanged;
        //
        // _afterLabel
        //
        _afterLabel.AutoSize = true;
        _afterLabel.Anchor = AnchorStyles.Left;
        _afterLabel.Name = "_afterLabel";
        _afterLabel.Text = "&Peak level (%)";
        _afterLabel.TabIndex = 3;
        //
        // _afterUpDown
        //
        _afterUpDown.AutoSize = false;
        _afterUpDown.AccessibleName = "Peak fuel level after filling in percent";
        _afterUpDown.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _afterUpDown.DecimalPlaces = 1;
        _afterUpDown.Maximum = new decimal(new int[] { 100, 0, 0, 0 });
        _afterUpDown.Name = "_afterUpDown";
        _afterUpDown.Size = new Size(200, 23);
        _afterUpDown.TextAlign = HorizontalAlignment.Right;
        _afterUpDown.TabIndex = 4;
        _afterUpDown.ValueChanged += OnAmountChanged;
        //
        // _startedAtLabel
        //
        _startedAtLabel.AutoSize = true;
        _startedAtLabel.Anchor = AnchorStyles.Left;
        _startedAtLabel.Name = "_startedAtLabel";
        _startedAtLabel.Text = "Fill &started (local)";
        _startedAtLabel.TabIndex = 5;
        //
        // _startedAtPicker
        //
        _startedAtPicker.AccessibleName = "Fill start date and local time";
        _startedAtPicker.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _startedAtPicker.CustomFormat = "yyyy-MM-dd HH:mm";
        _startedAtPicker.Format = DateTimePickerFormat.Custom;
        _startedAtPicker.Name = "_startedAtPicker";
        _startedAtPicker.Size = new Size(250, 23);
        _startedAtPicker.TabIndex = 6;
        //
        // _amountLabel
        //
        _amountLabel.Anchor = AnchorStyles.Left;
        _amountLabel.AutoSize = true;
        _amountLabel.Location = new Point(3, 41);
        _amountLabel.Name = "_amountLabel";
        _amountLabel.Size = new Size(77, 15);
        _amountLabel.TabIndex = 7;
        _amountLabel.Text = "&Filled amount";
        //
        // _amountUpDown
        //
        _amountUpDown.AccessibleName = "Filled amount";
        _amountUpDown.AutoSize = false;
        _amountUpDown.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _amountUpDown.DecimalPlaces = 1;
        _amountUpDown.Increment = new decimal(new int[] { 1, 0, 0, 65536 });
        _amountUpDown.Location = new Point(86, 37);
        _amountUpDown.Maximum = new decimal(new int[] { 9999, 0, 0, 65536 });
        _amountUpDown.Name = "_amountUpDown";
        _amountUpDown.Size = new Size(240, 23);
        _amountUpDown.TabIndex = 8;
        _amountUpDown.TextAlign = HorizontalAlignment.Right;
        _amountUpDown.ValueChanged += OnAmountChanged;
        //
        // _unitButton
        //
        _unitButton.AccessibleName = "Volume unit";
        _unitButton.Anchor = AnchorStyles.Left;
        _unitButton.AutoSize = true;
        _unitButton.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _unitButton.Location = new Point(332, 36);
        _unitButton.MinimumSize = new Size(64, 0);
        _unitButton.Name = "_unitButton";
        _unitButton.Size = new Size(64, 25);
        _unitButton.TabIndex = 9;
        _unitButton.Text = "L";
        _unitButton.UseVisualStyleBackColor = true;
        _unitButton.Click += OnUnitButtonClick;
        //
        // _capacityLabel
        //
        _capacityLabel.AutoSize = true;
        _capacityLabel.Location = new Point(3, 76);
        _capacityLabel.Margin = new Padding(3, 12, 3, 12);
        _capacityLabel.Dock = DockStyle.Fill;
        _capacityLabel.Name = "_capacityLabel";
        _capacityLabel.Size = new Size(160, 15);
        _capacityLabel.TabIndex = 10;
        _capacityLabel.Text = "Implied tank capacity: ---";
        //
        // _waitForPeakCheckBox
        //
        _waitForPeakCheckBox.AutoSize = true;
        _waitForPeakCheckBox.Anchor = AnchorStyles.Left;
        _waitForPeakCheckBox.Dock = DockStyle.Fill;
        _waitForPeakCheckBox.Name = "_waitForPeakCheckBox";
        _waitForPeakCheckBox.TabIndex = 10;
        _waitForPeakCheckBox.Text = "Save now; wait for the\nfuel gauge to settle";
        _waitForPeakCheckBox.UseVisualStyleBackColor = true;
        _waitForPeakCheckBox.CheckedChanged += OnAmountChanged;
        //
        // _footerPanel
        //
        _footerPanel.AutoSize = true;
        _footerPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _footerPanel.ColumnCount = 2;
        _footerPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        _footerPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _footerPanel.Controls.Add(_footerSpacer, 1, 0);
        _footerPanel.Controls.Add(_buttonPanel, 1, 1);
        _footerPanel.Dock = DockStyle.Bottom;
        _footerPanel.Padding = new Padding(12, 12, 12, 12);
        _footerPanel.Name = "_footerPanel";
        _footerPanel.RowCount = 2;
        _footerPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _footerPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _footerPanel.TabIndex = 11;
        //
        // _footerSpacer
        //
        _footerSpacer.AutoSize = true;
        _footerSpacer.Dock = DockStyle.Fill;
        _footerSpacer.Margin = new Padding(0, 5, 0, 5);
        _footerSpacer.Name = "_footerSpacer";
        //
        // _buttonPanel
        //
        _buttonPanel.AutoSize = true;
        _buttonPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _buttonPanel.ColumnCount = 2;
        _buttonPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        _buttonPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        _buttonPanel.Controls.Add(_okButton, 0, 0);
        _buttonPanel.Controls.Add(_cancelButton, 1, 0);
        _buttonPanel.Dock = DockStyle.Fill;
        _buttonPanel.RowCount = 1;
        _buttonPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _buttonPanel.Location = new Point(236, 106);
        _buttonPanel.Name = "_buttonPanel";
        _buttonPanel.Size = new Size(177, 31);
        _buttonPanel.TabIndex = 0;
        //
        // _cancelButton
        //
        _cancelButton.AutoSize = true;
        _cancelButton.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _cancelButton.Dock = DockStyle.Fill;
        _cancelButton.Margin = new Padding(3, 0, 3, 0);
        _cancelButton.DialogResult = DialogResult.Cancel;
        _cancelButton.Location = new Point(93, 3);
        _cancelButton.MinimumSize = new Size(80, 0);
        _cancelButton.Name = "_cancelButton";
        _cancelButton.Size = new Size(81, 25);
        _cancelButton.TabIndex = 1;
        _cancelButton.Text = "Not now";
        _cancelButton.UseVisualStyleBackColor = true;
        //
        // _okButton
        //
        _okButton.AutoSize = true;
        _okButton.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _okButton.Dock = DockStyle.Fill;
        _okButton.Margin = new Padding(3, 0, 3, 0);
        _okButton.Enabled = false;
        _okButton.DialogResult = DialogResult.OK;
        _okButton.Location = new Point(3, 3);
        _okButton.MinimumSize = new Size(80, 0);
        _okButton.Name = "_okButton";
        _okButton.Size = new Size(84, 25);
        _okButton.TabIndex = 0;
        _okButton.Text = "Report";
        _okButton.UseVisualStyleBackColor = true;
        //
        // FuelFillDialog
        //
        AcceptButton = _okButton;
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        _contentViewport.AutoScroll = true;
        _contentViewport.Dock = DockStyle.Fill;
        _contentViewport.Name = "_contentViewport";
        _contentViewport.Padding = new Padding(12);
        _contentViewport.Controls.Add(_layout);
        AutoScroll = false;
        AutoSize = false;
        CancelButton = _cancelButton;
        ClientSize = new Size(440, 206);
        Controls.Add(_contentViewport);
        Controls.Add(_footerPanel);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        Name = "FuelFillDialog";
        Padding = new Padding(0);
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Text = "Tank fill";
        _layout.ResumeLayout(false);
        _layout.PerformLayout();
        ((System.ComponentModel.ISupportInitialize)_amountUpDown).EndInit();
        ((System.ComponentModel.ISupportInitialize)_beforeUpDown).EndInit();
        ((System.ComponentModel.ISupportInitialize)_afterUpDown).EndInit();
        _buttonPanel.ResumeLayout(false);
        _buttonPanel.PerformLayout();
        _footerPanel.ResumeLayout(false);
        _footerPanel.PerformLayout();
        ResumeLayout(false);
        PerformLayout();
    }

    private TableLayoutPanel _layout;
    private Panel _contentViewport;
    private Label _messageLabel;
    private Label _amountLabel;
    private NumericUpDown _amountUpDown;
    private Label _beforeLabel;
    private NumericUpDown _beforeUpDown;
    private Label _afterLabel;
    private NumericUpDown _afterUpDown;
    private Label _startedAtLabel;
    private DateTimePicker _startedAtPicker;
    private Button _unitButton;
    private Label _capacityLabel;
    private CheckBox _waitForPeakCheckBox;
    private TableLayoutPanel _footerPanel;
    private Label _footerSpacer;
    private TableLayoutPanel _buttonPanel;
    private Button _cancelButton;
    private Button _okButton;
}
