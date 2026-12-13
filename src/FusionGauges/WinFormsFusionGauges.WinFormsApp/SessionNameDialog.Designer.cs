namespace WinFormsFusionGauges.WinFormsApp;

partial class SessionNameDialog
{
    private System.ComponentModel.IContainer components = null;

    protected override void Dispose(bool disposing)
    {
        if (disposing && components is not null)
        {
            components.Dispose();
        }

        base.Dispose(disposing);
    }

    private void InitializeComponent()
    {
        _layout = new TableLayoutPanel();
        _contentViewport = new Panel();
        _name = new TextBox();
        _hint = new Label();
        _ok = new Button();
        _cancel = new Button();
        _buttons = new FlowLayoutPanel();
        _layout.SuspendLayout();
        _buttons.SuspendLayout();
        SuspendLayout();
        _layout.Dock = DockStyle.Top;
        _layout.AutoSize = true;
        _layout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _layout.ColumnCount = 1;
        _layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        _layout.RowCount = 2;
        _layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _layout.Controls.Add(_hint, 0, 0);
        _layout.Controls.Add(_name, 0, 1);
        _hint.Text = "Session prefix - enter only while parked";
        _hint.AutoSize = true;
        _hint.Margin = new Padding(12);
        _name.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _name.Margin = new Padding(12);
        _name.AccessibleName = "Recording session prefix";
        _buttons.AutoSize = true;
        _buttons.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _buttons.Dock = DockStyle.Bottom;
        _buttons.FlowDirection = FlowDirection.RightToLeft;
        _buttons.Padding = new Padding(12);
        _buttons.Controls.Add(_cancel);
        _buttons.Controls.Add(_ok);
        _ok.Text = "Record";
        _ok.AutoSize = true;
        _ok.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _ok.MinimumSize = new Size(140, 48);
        _ok.Margin = new Padding(8);
        _ok.Click += OnAccept;
        _cancel.Text = "Cancel";
        _cancel.AutoSize = true;
        _cancel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _cancel.MinimumSize = new Size(140, 48);
        _cancel.Margin = new Padding(8);
        _cancel.DialogResult = DialogResult.Cancel;
        AcceptButton = _ok;
        CancelButton = _cancel;
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(520, 220);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        Text = "New recording";
        _contentViewport.AutoScroll = true;
        _contentViewport.Dock = DockStyle.Fill;
        _contentViewport.Controls.Add(_layout);
        Controls.Add(_contentViewport);
        Controls.Add(_buttons);
        _layout.ResumeLayout(false);
        _layout.PerformLayout();
        _buttons.ResumeLayout(false);
        _buttons.PerformLayout();
        ResumeLayout(false);
    }

    private TableLayoutPanel _layout;
    private Panel _contentViewport;
    private TextBox _name;
    private Label _hint;
    private Button _ok;
    private Button _cancel;
    private FlowLayoutPanel _buttons;
}
