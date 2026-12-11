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
        _messageLabel = new Label();
        _amountLabel = new Label();
        _amountUpDown = new NumericUpDown();
        _unitButton = new Button();
        _capacityLabel = new Label();
        _buttonPanel = new FlowLayoutPanel();
        _cancelButton = new Button();
        _okButton = new Button();
        components = new System.ComponentModel.Container();
        _layout.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)_amountUpDown).BeginInit();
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
        _layout.Controls.Add(_amountLabel, 0, 1);
        _layout.Controls.Add(_amountUpDown, 1, 1);
        _layout.Controls.Add(_unitButton, 2, 1);
        _layout.Controls.Add(_capacityLabel, 0, 2);
        _layout.Controls.Add(_buttonPanel, 0, 3);
        _layout.Dock = DockStyle.Fill;
        _layout.Location = new Point(12, 12);
        _layout.Name = "_layout";
        _layout.RowCount = 4;
        _layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _layout.SetColumnSpan(_messageLabel, 3);
        _layout.SetColumnSpan(_capacityLabel, 3);
        _layout.SetColumnSpan(_buttonPanel, 3);
        _layout.Size = new Size(416, 182);
        _layout.TabIndex = 0;
        //
        // _messageLabel
        //
        _messageLabel.AutoSize = true;
        _messageLabel.Location = new Point(3, 3);
        _messageLabel.Margin = new Padding(3, 3, 3, 12);
        _messageLabel.MaximumSize = new Size(410, 0);
        _messageLabel.Name = "_messageLabel";
        _messageLabel.Size = new Size(240, 15);
        _messageLabel.TabIndex = 0;
        _messageLabel.Text = "A tank fill was detected. How much fuel did you fill?";
        //
        // _amountLabel
        //
        _amountLabel.Anchor = AnchorStyles.Left;
        _amountLabel.AutoSize = true;
        _amountLabel.Location = new Point(3, 41);
        _amountLabel.Name = "_amountLabel";
        _amountLabel.Size = new Size(77, 15);
        _amountLabel.TabIndex = 1;
        _amountLabel.Text = "&Filled amount";
        //
        // _amountUpDown
        //
        _amountUpDown.AccessibleName = "Filled amount";
        _amountUpDown.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _amountUpDown.DecimalPlaces = 1;
        _amountUpDown.Increment = new decimal(new int[] { 1, 0, 0, 65536 });
        _amountUpDown.Location = new Point(86, 37);
        _amountUpDown.Maximum = new decimal(new int[] { 9999, 0, 0, 65536 });
        _amountUpDown.Name = "_amountUpDown";
        _amountUpDown.Size = new Size(240, 23);
        _amountUpDown.TabIndex = 2;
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
        _unitButton.TabIndex = 3;
        _unitButton.Text = "L";
        _unitButton.UseVisualStyleBackColor = true;
        _unitButton.Click += OnUnitButtonClick;
        //
        // _capacityLabel
        //
        _capacityLabel.AutoSize = true;
        _capacityLabel.Location = new Point(3, 76);
        _capacityLabel.Margin = new Padding(3, 12, 3, 12);
        _capacityLabel.MaximumSize = new Size(410, 0);
        _capacityLabel.Name = "_capacityLabel";
        _capacityLabel.Size = new Size(160, 15);
        _capacityLabel.TabIndex = 4;
        _capacityLabel.Text = "Implied tank capacity: ---";
        //
        // _buttonPanel
        //
        _buttonPanel.Anchor = AnchorStyles.Right;
        _buttonPanel.AutoSize = true;
        _buttonPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _buttonPanel.Controls.Add(_cancelButton);
        _buttonPanel.Controls.Add(_okButton);
        _buttonPanel.FlowDirection = FlowDirection.RightToLeft;
        _buttonPanel.Location = new Point(236, 106);
        _buttonPanel.Name = "_buttonPanel";
        _buttonPanel.Size = new Size(177, 31);
        _buttonPanel.TabIndex = 5;
        _buttonPanel.WrapContents = false;
        //
        // _cancelButton
        //
        _cancelButton.AutoSize = true;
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
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        CancelButton = _cancelButton;
        ClientSize = new Size(440, 206);
        Controls.Add(_layout);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        Name = "FuelFillDialog";
        Padding = new Padding(12);
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Text = "Tank fill";
        _layout.ResumeLayout(false);
        _layout.PerformLayout();
        ((System.ComponentModel.ISupportInitialize)_amountUpDown).EndInit();
        _buttonPanel.ResumeLayout(false);
        _buttonPanel.PerformLayout();
        ResumeLayout(false);
        PerformLayout();
    }

    private TableLayoutPanel _layout;
    private Label _messageLabel;
    private Label _amountLabel;
    private NumericUpDown _amountUpDown;
    private Button _unitButton;
    private Label _capacityLabel;
    private FlowLayoutPanel _buttonPanel;
    private Button _cancelButton;
    private Button _okButton;
}
