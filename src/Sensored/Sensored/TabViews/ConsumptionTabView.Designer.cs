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
        DataGridViewCellStyle dataGridViewCellStyle1 = new DataGridViewCellStyle();
        DataGridViewCellStyle dataGridViewCellStyle2 = new DataGridViewCellStyle();
        DataGridViewCellStyle dataGridViewCellStyle3 = new DataGridViewCellStyle();
        _layout = new TableLayoutPanel();
        _summaryGrid = new DataGridView();
        _captionColumn = new DataGridViewTextBoxColumn();
        _valueColumn = new DataGridViewTextBoxColumn();
        _unitColumn = new DataGridViewTextBoxColumn();
        _histogram = new ConsumptionHistogram();
        components = new System.ComponentModel.Container();
        _layout.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)_summaryGrid).BeginInit();
        SuspendLayout();
        // 
        // _layout
        // 
        _layout.ColumnCount = 2;
        _layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38F));
        _layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62F));
        _layout.Controls.Add(_summaryGrid, 0, 0);
        _layout.Controls.Add(_histogram, 1, 0);
        _layout.Dock = DockStyle.Fill;
        _layout.Location = new Point(0, 0);
        _layout.Margin = new Padding(4, 5, 4, 5);
        _layout.Name = "_layout";
        _layout.RowCount = 1;
        _layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        _layout.Size = new Size(974, 650);
        _layout.TabIndex = 0;
        // 
        // _summaryGrid
        // 
        _summaryGrid.AccessibleName = "Consumption summary";
        _summaryGrid.AllowUserToAddRows = false;
        _summaryGrid.AllowUserToDeleteRows = false;
        _summaryGrid.AllowUserToResizeColumns = false;
        _summaryGrid.AllowUserToResizeRows = false;
        _summaryGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _summaryGrid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
        _summaryGrid.BackgroundColor = SystemColors.Window;
        _summaryGrid.BorderStyle = BorderStyle.None;
        _summaryGrid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        _summaryGrid.ColumnHeadersVisible = false;
        _summaryGrid.Columns.AddRange(new DataGridViewColumn[] { _captionColumn, _valueColumn, _unitColumn });
        _summaryGrid.Dock = DockStyle.Fill;
        _summaryGrid.GridColor = SystemColors.ControlLight;
        _summaryGrid.Location = new Point(4, 5);
        _summaryGrid.Margin = new Padding(4, 5, 4, 5);
        _summaryGrid.MultiSelect = false;
        _summaryGrid.Name = "_summaryGrid";
        _summaryGrid.ReadOnly = true;
        _summaryGrid.RowHeadersVisible = false;
        _summaryGrid.RowHeadersWidth = 62;
        _summaryGrid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _summaryGrid.Size = new Size(362, 640);
        _summaryGrid.StandardTab = true;
        _summaryGrid.TabIndex = 0;
        // 
        // _captionColumn
        // 
        dataGridViewCellStyle1.Alignment = DataGridViewContentAlignment.MiddleLeft;
        _captionColumn.DefaultCellStyle = dataGridViewCellStyle1;
        _captionColumn.FillWeight = 55F;
        _captionColumn.HeaderText = "Measure";
        _captionColumn.MinimumWidth = 8;
        _captionColumn.Name = "_captionColumn";
        _captionColumn.ReadOnly = true;
        _captionColumn.SortMode = DataGridViewColumnSortMode.NotSortable;
        // 
        // _valueColumn
        // 
        dataGridViewCellStyle2.Alignment = DataGridViewContentAlignment.MiddleRight;
        _valueColumn.DefaultCellStyle = dataGridViewCellStyle2;
        _valueColumn.FillWeight = 25F;
        _valueColumn.HeaderText = "Value";
        _valueColumn.MinimumWidth = 8;
        _valueColumn.Name = "_valueColumn";
        _valueColumn.ReadOnly = true;
        _valueColumn.SortMode = DataGridViewColumnSortMode.NotSortable;
        // 
        // _unitColumn
        // 
        dataGridViewCellStyle3.Alignment = DataGridViewContentAlignment.MiddleLeft;
        _unitColumn.DefaultCellStyle = dataGridViewCellStyle3;
        _unitColumn.FillWeight = 20F;
        _unitColumn.HeaderText = "Unit";
        _unitColumn.MinimumWidth = 8;
        _unitColumn.Name = "_unitColumn";
        _unitColumn.ReadOnly = true;
        _unitColumn.SortMode = DataGridViewColumnSortMode.NotSortable;
        // 
        // _histogram
        // 
        _histogram.AccessibleName = "Consumption histogram";
        _histogram.Dock = DockStyle.Fill;
        _histogram.Location = new Point(374, 5);
        _histogram.Margin = new Padding(4, 5, 4, 5);
        _histogram.Name = "_histogram";
        _histogram.Size = new Size(596, 640);
        _histogram.TabIndex = 1;
        // 
        // ConsumptionTabView
        // 
        AccessibleName = "Consumption";
        AutoScaleMode = AutoScaleMode.Inherit;
        Controls.Add(_layout);
        Margin = new Padding(4, 5, 4, 5);
        Name = "ConsumptionTabView";
        Size = new Size(974, 650);
        _layout.ResumeLayout(false);
        ((System.ComponentModel.ISupportInitialize)_summaryGrid).EndInit();
        ResumeLayout(false);
    }

    private System.ComponentModel.IContainer components;
    private TableLayoutPanel _layout;
    private DataGridView _summaryGrid;
    private DataGridViewTextBoxColumn _captionColumn;
    private DataGridViewTextBoxColumn _valueColumn;
    private DataGridViewTextBoxColumn _unitColumn;
    private ConsumptionHistogram _histogram;
}
