#nullable disable

namespace Sensored;

partial class ObdRawDataForm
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
        _rawView = new TabViews.ObdRawTabView();
        SuspendLayout();
        //
        // _rawView
        //
        _rawView.AccessibleName = "Raw OBD2 messages";
        _rawView.Dock = DockStyle.Fill;
        _rawView.Location = new Point(0, 0);
        _rawView.Name = "_rawView";
        _rawView.Size = new Size(900, 600);
        _rawView.TabIndex = 0;
        //
        // ObdRawDataForm
        //
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(900, 600);
        Controls.Add(_rawView);
        MinimumSize = new Size(500, 300);
        Name = "ObdRawDataForm";
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Text = "OBD2 Raw Data Recording";
        ResumeLayout(false);
    }

    private TabViews.ObdRawTabView _rawView;
}
