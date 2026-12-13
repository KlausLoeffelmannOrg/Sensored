#nullable disable

namespace Sensored;

partial class RoadLearningEvidenceDialog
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
        _viewport = new Panel();
        _layout = new TableLayoutPanel();
        _heading = new Label();
        _table = new DataGridView();
        _sourceColumn = new DataGridViewTextBoxColumn();
        _sensorsColumn = new DataGridViewTextBoxColumn();
        _samplesColumn = new DataGridViewTextBoxColumn();
        _speedColumn = new DataGridViewTextBoxColumn();
        _accelerationColumn = new DataGridViewTextBoxColumn();
        _rpmColumn = new DataGridViewTextBoxColumn();
        _vibrationColumn = new DataGridViewTextBoxColumn();
        _pitchColumn = new DataGridViewTextBoxColumn();
        _gyroColumn = new DataGridViewTextBoxColumn();
        _evidenceColumn = new DataGridViewTextBoxColumn();
        _reasonColumn = new DataGridViewTextBoxColumn();
        _closeButton = new Button();
        components = new System.ComponentModel.Container();
        SuspendLayout();
        _viewport.SuspendLayout();
        _layout.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)_table).BeginInit();
        _viewport.AutoScroll = true;
        _viewport.Dock = DockStyle.Fill;
        _viewport.Controls.Add(_layout);
        _layout.AutoSize = true;
        _layout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _layout.Dock = DockStyle.Fill;
        _layout.Padding = new Padding(12);
        _layout.ColumnCount = 1;
        _layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        _layout.RowCount = 2;
        _layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        _layout.Controls.Add(_heading, 0, 0);
        _layout.Controls.Add(_table, 0, 1);
        _heading.AutoSize = true;
        _heading.Dock = DockStyle.Fill;
        _heading.Margin = new Padding(3, 3, 3, 12);
        _heading.Text = "Frozen evidence";
        _table.Name = "_table";
        _table.AccessibleName = "Frozen road-learning evidence";
        _table.Dock = DockStyle.Fill;
        _table.ReadOnly = true;
        _table.AllowUserToAddRows = false;
        _table.AllowUserToDeleteRows = false;
        _table.RowHeadersVisible = false;
        _table.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.AllCells;
        _table.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
        _table.Columns.AddRange(new DataGridViewColumn[] {
            _sourceColumn, _sensorsColumn, _samplesColumn, _speedColumn,
            _accelerationColumn, _rpmColumn, _vibrationColumn, _pitchColumn,
            _gyroColumn, _evidenceColumn, _reasonColumn });
        _sourceColumn.HeaderText = "Source";
        _sensorsColumn.HeaderText = "Sensors";
        _samplesColumn.HeaderText = "Samples";
        _speedColumn.HeaderText = "Speed m/s";
        _accelerationColumn.HeaderText = "Accel m/s2";
        _rpmColumn.HeaderText = "RPM";
        _vibrationColumn.HeaderText = "Vibration g SD";
        _pitchColumn.HeaderText = "Pitch deg";
        _gyroColumn.HeaderText = "Gyro deg/s";
        _evidenceColumn.HeaderText = "Evidence %";
        _reasonColumn.HeaderText = "Reason";
        _closeButton.AutoSize = true;
        _closeButton.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _closeButton.Dock = DockStyle.Bottom;
        _closeButton.Padding = new Padding(12, 6, 12, 6);
        _closeButton.Text = "Close";
        _closeButton.DialogResult = DialogResult.Cancel;
        AcceptButton = _closeButton;
        CancelButton = _closeButton;
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(1150, 480);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        Text = "Frozen guess evidence - question dismissed";
        Controls.Add(_viewport);
        Controls.Add(_closeButton);
        ((System.ComponentModel.ISupportInitialize)_table).EndInit();
        _layout.ResumeLayout(false);
        _layout.PerformLayout();
        _viewport.ResumeLayout(false);
        ResumeLayout(false);
        PerformLayout();
    }

    private Panel _viewport;
    private TableLayoutPanel _layout;
    private Label _heading;
    private DataGridView _table;
    private DataGridViewTextBoxColumn _sourceColumn;
    private DataGridViewTextBoxColumn _sensorsColumn;
    private DataGridViewTextBoxColumn _samplesColumn;
    private DataGridViewTextBoxColumn _speedColumn;
    private DataGridViewTextBoxColumn _accelerationColumn;
    private DataGridViewTextBoxColumn _rpmColumn;
    private DataGridViewTextBoxColumn _vibrationColumn;
    private DataGridViewTextBoxColumn _pitchColumn;
    private DataGridViewTextBoxColumn _gyroColumn;
    private DataGridViewTextBoxColumn _evidenceColumn;
    private DataGridViewTextBoxColumn _reasonColumn;
    private Button _closeButton;
}
