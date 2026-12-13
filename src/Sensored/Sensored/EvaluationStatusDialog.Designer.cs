#nullable disable

namespace Sensored;

partial class EvaluationStatusDialog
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
        components = new System.ComponentModel.Container();
        _rootLayout = new TableLayoutPanel();
        _contentViewport = new Panel();
        _summaryLabel = new Label();
        _progressBar = new ProgressBar();
        _currentLabel = new Label();
        _throttleLayout = new TableLayoutPanel();
        _throttleLabel = new Label();
        _throttlePercent = new NumericUpDown();
        _priorityLabel = new Label();
        _priorityComboBox = new ComboBox();
        _learnedGroup = new GroupBox();
        _learnedLayout = new TableLayoutPanel();
        _generationCaption = new Label();
        _generationValue = new Label();
        _publishedCaption = new Label();
        _publishedValue = new Label();
        _holdCaption = new Label();
        _holdValue = new Label();
        _closuresCaption = new Label();
        _closuresValue = new Label();
        _detectionsCaption = new Label();
        _detectionsValue = new Label();
        _answersCaption = new Label();
        _answersValue = new Label();
        _recoveredCaption = new Label();
        _recoveredValue = new Label();
        _checkpointCaption = new Label();
        _checkpointValue = new Label();
        _errorCaption = new Label();
        _errorValue = new Label();
        _recordingsList = new ListView();
        _nameColumn = new ColumnHeader();
        _sizeColumn = new ColumnHeader();
        _chunksColumn = new ColumnHeader();
        _completedColumn = new ColumnHeader();
        _errorColumn = new ColumnHeader();
        _buttonLayout = new TableLayoutPanel();
        _evaluateNowButton = new Button();
        _pauseButton = new Button();
        _resumeButton = new Button();
        _cancelButton = new Button();
        _closeButton = new Button();
        _rootLayout.SuspendLayout();
        _throttleLayout.SuspendLayout();
        _learnedGroup.SuspendLayout();
        _learnedLayout.SuspendLayout();
        _buttonLayout.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)_throttlePercent).BeginInit();
        SuspendLayout();
        // 
        // _rootLayout
        // 
        _rootLayout.ColumnCount = 1;
        _rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        _rootLayout.Controls.Add(_summaryLabel, 0, 0);
        _rootLayout.Controls.Add(_progressBar, 0, 1);
        _rootLayout.Controls.Add(_currentLabel, 0, 2);
        _rootLayout.Controls.Add(_throttleLayout, 0, 3);
        _rootLayout.Controls.Add(_learnedGroup, 0, 4);
        _rootLayout.Controls.Add(_recordingsList, 0, 5);
        _rootLayout.Dock = DockStyle.Fill;
        _rootLayout.AutoSize = true;
        _rootLayout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _rootLayout.Name = "_rootLayout";
        _rootLayout.Padding = new Padding(12);
        _rootLayout.RowCount = 6;
        _rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _rootLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        _rootLayout.TabIndex = 0;
        // 
        // _summaryLabel
        // 
        _summaryLabel.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _summaryLabel.AutoSize = true;
        _summaryLabel.Margin = new Padding(3);
        _summaryLabel.Name = "_summaryLabel";
        _summaryLabel.TabIndex = 0;
        _summaryLabel.Text = "Learning off";
        // 
        // _progressBar
        // 
        _progressBar.Dock = DockStyle.Fill;
        _progressBar.Margin = new Padding(3);
        _progressBar.Maximum = 1000;
        _progressBar.MinimumSize = new Size(120, 18);
        _progressBar.Name = "_progressBar";
        _progressBar.Size = new Size(640, 22);
        _progressBar.Style = ProgressBarStyle.Continuous;
        _progressBar.TabIndex = 1;
        // 
        // _currentLabel
        // 
        _currentLabel.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _currentLabel.AutoSize = true;
        _currentLabel.Margin = new Padding(3);
        _currentLabel.Name = "_currentLabel";
        _currentLabel.TabIndex = 2;
        _currentLabel.Text = "No recording in progress";
        // 
        // _throttleLayout
        // 
        _throttleLayout.AutoSize = true;
        _throttleLayout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _throttleLayout.ColumnCount = 4;
        _throttleLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _throttleLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _throttleLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _throttleLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        _throttleLayout.Controls.Add(_throttleLabel, 0, 0);
        _throttleLayout.Controls.Add(_throttlePercent, 1, 0);
        _throttleLayout.Controls.Add(_priorityLabel, 2, 0);
        _throttleLayout.Controls.Add(_priorityComboBox, 3, 0);
        _throttleLayout.Dock = DockStyle.Top;
        _throttleLayout.Margin = new Padding(0);
        _throttleLayout.Name = "_throttleLayout";
        _throttleLayout.RowCount = 1;
        _throttleLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _throttleLayout.TabIndex = 3;
        // 
        // _throttleLabel
        // 
        _throttleLabel.Anchor = AnchorStyles.Left;
        _throttleLabel.AutoSize = true;
        _throttleLabel.Margin = new Padding(3);
        _throttleLabel.Name = "_throttleLabel";
        _throttleLabel.Text = "CPU throttle (%)";
        // 
        // _throttlePercent
        // 
        _throttlePercent.Anchor = AnchorStyles.Left;
        _throttlePercent.Increment = new decimal(new int[] { 5, 0, 0, 0 });
        _throttlePercent.Margin = new Padding(3);
        _throttlePercent.Maximum = new decimal(new int[] { 100, 0, 0, 0 });
        _throttlePercent.Minimum = new decimal(new int[] { 5, 0, 0, 0 });
        _throttlePercent.Name = "_throttlePercent";
        _throttlePercent.Value = new decimal(new int[] { 25, 0, 0, 0 });
        _throttlePercent.Width = 90;
        _throttlePercent.Height = 23;
        _throttlePercent.AutoSize = false;
        _throttlePercent.ValueChanged += OnThrottleChanged;
        // 
        // _priorityLabel
        // 
        _priorityLabel.Anchor = AnchorStyles.Left;
        _priorityLabel.AutoSize = true;
        _priorityLabel.Margin = new Padding(3);
        _priorityLabel.Name = "_priorityLabel";
        _priorityLabel.Text = "Priority";
        // 
        // _priorityComboBox
        // 
        _priorityComboBox.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _priorityComboBox.DropDownStyle = ComboBoxStyle.DropDownList;
        _priorityComboBox.Items.AddRange(new object[] { "Idle", "Below normal" });
        _priorityComboBox.Margin = new Padding(3);
        _priorityComboBox.Name = "_priorityComboBox";
        _priorityComboBox.TabIndex = 4;
        _priorityComboBox.SelectedIndexChanged += OnPriorityChanged;
        // 
        // _learnedGroup
        // 
        _learnedGroup.AutoSize = true;
        _learnedGroup.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _learnedGroup.Controls.Add(_learnedLayout);
        _learnedGroup.Dock = DockStyle.Fill;
        _learnedGroup.Margin = new Padding(3);
        _learnedGroup.Name = "_learnedGroup";
        _learnedGroup.Padding = new Padding(8);
        _learnedGroup.TabIndex = 5;
        _learnedGroup.Text = "Learned so far";
        // 
        // _learnedLayout
        // 
        _learnedLayout.AutoSize = true;
        _learnedLayout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _learnedLayout.ColumnCount = 2;
        _learnedLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _learnedLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        _learnedLayout.Controls.Add(_generationCaption, 0, 0);
        _learnedLayout.Controls.Add(_generationValue, 1, 0);
        _learnedLayout.Controls.Add(_publishedCaption, 0, 1);
        _learnedLayout.Controls.Add(_publishedValue, 1, 1);
        _learnedLayout.Controls.Add(_holdCaption, 0, 2);
        _learnedLayout.Controls.Add(_holdValue, 1, 2);
        _learnedLayout.Controls.Add(_closuresCaption, 0, 3);
        _learnedLayout.Controls.Add(_closuresValue, 1, 3);
        _learnedLayout.Controls.Add(_detectionsCaption, 0, 4);
        _learnedLayout.Controls.Add(_detectionsValue, 1, 4);
        _learnedLayout.Controls.Add(_answersCaption, 0, 5);
        _learnedLayout.Controls.Add(_answersValue, 1, 5);
        _learnedLayout.Controls.Add(_recoveredCaption, 0, 6);
        _learnedLayout.Controls.Add(_recoveredValue, 1, 6);
        _learnedLayout.Controls.Add(_checkpointCaption, 0, 7);
        _learnedLayout.Controls.Add(_checkpointValue, 1, 7);
        _learnedLayout.Controls.Add(_errorCaption, 0, 8);
        _learnedLayout.Controls.Add(_errorValue, 1, 8);
        _learnedLayout.Dock = DockStyle.Fill;
        _learnedLayout.Name = "_learnedLayout";
        _learnedLayout.RowCount = 9;
        _learnedLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _learnedLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _learnedLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _learnedLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _learnedLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _learnedLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _learnedLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _learnedLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _learnedLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _generationCaption.Anchor = AnchorStyles.Left;
        _generationCaption.AutoSize = true;
        _generationCaption.Margin = new Padding(3);
        _generationCaption.Name = "_generationCaption";
        _generationCaption.Text = "Generation";
        _generationValue.Anchor = AnchorStyles.Left;
        _generationValue.AutoSize = true;
        _generationValue.Margin = new Padding(3);
        _generationValue.Name = "_generationValue";
        _generationValue.Text = "none";
        _publishedCaption.Anchor = AnchorStyles.Left;
        _publishedCaption.AutoSize = true;
        _publishedCaption.Margin = new Padding(3);
        _publishedCaption.Name = "_publishedCaption";
        _publishedCaption.Text = "Published";
        _publishedValue.Anchor = AnchorStyles.Left;
        _publishedValue.AutoSize = true;
        _publishedValue.Margin = new Padding(3);
        _publishedValue.Name = "_publishedValue";
        _publishedValue.Text = "none";
        _holdCaption.Anchor = AnchorStyles.Left;
        _holdCaption.AutoSize = true;
        _holdCaption.Margin = new Padding(3);
        _holdCaption.Name = "_holdCaption";
        _holdCaption.Text = "Gravity hold";
        _holdValue.Anchor = AnchorStyles.Left;
        _holdValue.AutoSize = true;
        _holdValue.Margin = new Padding(3);
        _holdValue.Name = "_holdValue";
        _holdValue.Text = "not learned";
        _closuresCaption.Anchor = AnchorStyles.Left;
        _closuresCaption.AutoSize = true;
        _closuresCaption.Margin = new Padding(3);
        _closuresCaption.Name = "_closuresCaption";
        _closuresCaption.Text = "Closure legs";
        _closuresValue.Anchor = AnchorStyles.Left;
        _closuresValue.AutoSize = true;
        _closuresValue.Margin = new Padding(3);
        _closuresValue.Name = "_closuresValue";
        _closuresValue.Text = "0";
        _detectionsCaption.Anchor = AnchorStyles.Left;
        _detectionsCaption.AutoSize = true;
        _detectionsCaption.Margin = new Padding(3);
        _detectionsCaption.Name = "_detectionsCaption";
        _detectionsCaption.Text = "Road detections";
        _detectionsValue.Anchor = AnchorStyles.Left;
        _detectionsValue.AutoSize = true;
        _detectionsValue.Margin = new Padding(3);
        _detectionsValue.Name = "_detectionsValue";
        _detectionsValue.Text = "0";
        _answersCaption.Anchor = AnchorStyles.Left;
        _answersCaption.AutoSize = true;
        _answersCaption.Margin = new Padding(3);
        _answersCaption.Name = "_answersCaption";
        _answersCaption.Text = "Labelled answers";
        _answersValue.Anchor = AnchorStyles.Left;
        _answersValue.AutoSize = true;
        _answersValue.Margin = new Padding(3);
        _answersValue.Name = "_answersValue";
        _answersValue.Text = "0";
        _recoveredCaption.Anchor = AnchorStyles.Left;
        _recoveredCaption.AutoSize = true;
        _recoveredCaption.Margin = new Padding(3);
        _recoveredCaption.Name = "_recoveredCaption";
        _recoveredCaption.Text = "Recovered interruptions";
        _recoveredValue.Anchor = AnchorStyles.Left;
        _recoveredValue.AutoSize = true;
        _recoveredValue.Margin = new Padding(3);
        _recoveredValue.Name = "_recoveredValue";
        _recoveredValue.Text = "0";
        _checkpointCaption.Anchor = AnchorStyles.Left;
        _checkpointCaption.AutoSize = true;
        _checkpointCaption.Margin = new Padding(3);
        _checkpointCaption.Name = "_checkpointCaption";
        _checkpointCaption.Text = "Last checkpoint";
        _checkpointValue.Anchor = AnchorStyles.Left;
        _checkpointValue.AutoSize = true;
        _checkpointValue.Margin = new Padding(3);
        _checkpointValue.Name = "_checkpointValue";
        _checkpointValue.Text = "none";
        _errorCaption.Anchor = AnchorStyles.Left;
        _errorCaption.AutoSize = true;
        _errorCaption.Margin = new Padding(3);
        _errorCaption.Name = "_errorCaption";
        _errorCaption.Text = "Last error";
        _errorValue.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _errorValue.AutoSize = true;
        _errorValue.Margin = new Padding(3);
        _errorValue.Name = "_errorValue";
        _errorValue.Text = "none";
        // 
        // _recordingsList
        // 
        _recordingsList.Columns.AddRange(new ColumnHeader[] { _nameColumn, _sizeColumn, _chunksColumn, _completedColumn, _errorColumn });
        _recordingsList.Dock = DockStyle.Fill;
        _recordingsList.FullRowSelect = true;
        _recordingsList.GridLines = true;
        _recordingsList.Margin = new Padding(3);
        _recordingsList.Name = "_recordingsList";
        _recordingsList.TabIndex = 6;
        _recordingsList.UseCompatibleStateImageBehavior = false;
        _recordingsList.View = View.Details;
        _nameColumn.Text = "Name";
        _nameColumn.Width = 180;
        _sizeColumn.Text = "Size";
        _sizeColumn.Width = 80;
        _chunksColumn.Text = "Chunks";
        _chunksColumn.Width = 80;
        _completedColumn.Text = "Completed";
        _completedColumn.Width = 140;
        _errorColumn.Text = "Error";
        _errorColumn.Width = 180;
        // 
        // _buttonLayout
        // 
        _buttonLayout.AutoSize = true;
        _buttonLayout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _buttonLayout.ColumnCount = 5;
        _buttonLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
        _buttonLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
        _buttonLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
        _buttonLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
        _buttonLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
        _buttonLayout.Controls.Add(_evaluateNowButton, 0, 0);
        _buttonLayout.Controls.Add(_pauseButton, 1, 0);
        _buttonLayout.Controls.Add(_resumeButton, 2, 0);
        _buttonLayout.Controls.Add(_cancelButton, 3, 0);
        _buttonLayout.Controls.Add(_closeButton, 4, 0);
        _buttonLayout.Dock = DockStyle.Bottom;
        _buttonLayout.Padding = new Padding(12);
        _buttonLayout.Margin = new Padding(0, 6, 0, 0);
        _buttonLayout.Name = "_buttonLayout";
        _buttonLayout.RowCount = 1;
        _buttonLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _buttonLayout.TabIndex = 7;
        _evaluateNowButton.AutoSize = true;
        _evaluateNowButton.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _evaluateNowButton.Dock = DockStyle.Fill;
        _evaluateNowButton.Margin = new Padding(3);
        _evaluateNowButton.Name = "_evaluateNowButton";
        _evaluateNowButton.TabIndex = 0;
        _evaluateNowButton.Text = "Evaluate now";
        _evaluateNowButton.UseVisualStyleBackColor = true;
        _pauseButton.AutoSize = true;
        _pauseButton.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _pauseButton.Dock = DockStyle.Fill;
        _pauseButton.Margin = new Padding(3);
        _pauseButton.Name = "_pauseButton";
        _pauseButton.TabIndex = 1;
        _pauseButton.Text = "Pause";
        _pauseButton.UseVisualStyleBackColor = true;
        _resumeButton.AutoSize = true;
        _resumeButton.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _resumeButton.Dock = DockStyle.Fill;
        _resumeButton.Margin = new Padding(3);
        _resumeButton.Name = "_resumeButton";
        _resumeButton.TabIndex = 2;
        _resumeButton.Text = "Resume";
        _resumeButton.UseVisualStyleBackColor = true;
        _cancelButton.AutoSize = true;
        _cancelButton.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _cancelButton.Dock = DockStyle.Fill;
        _cancelButton.Margin = new Padding(3);
        _cancelButton.Name = "_cancelButton";
        _cancelButton.TabIndex = 3;
        _cancelButton.Text = "Cancel";
        _cancelButton.UseVisualStyleBackColor = true;
        _closeButton.AutoSize = true;
        _closeButton.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _closeButton.Dock = DockStyle.Fill;
        _closeButton.Margin = new Padding(3);
        _closeButton.Name = "_closeButton";
        _closeButton.TabIndex = 4;
        _closeButton.Text = "Close";
        _closeButton.UseVisualStyleBackColor = true;
        _evaluateNowButton.Click += OnEvaluateNowClick;
        _pauseButton.Click += OnPauseClick;
        _resumeButton.Click += OnResumeClick;
        _cancelButton.Click += OnCancelClick;
        _closeButton.Click += OnCloseClick;
        // 
        // EvaluationStatusDialog
        // 
        AutoScaleMode = AutoScaleMode.Font;
        _contentViewport.AutoScroll = true;
        _contentViewport.Dock = DockStyle.Fill;
        _contentViewport.Name = "_contentViewport";
        _contentViewport.Controls.Add(_rootLayout);
        AutoScroll = false;
        CancelButton = _closeButton;
        ClientSize = new Size(760, 640);
        Controls.Add(_contentViewport);
        Controls.Add(_buttonLayout);
        MinimumSize = new Size(640, 520);
        Name = "EvaluationStatusDialog";
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Text = "Learning status";
        _rootLayout.ResumeLayout(false);
        _rootLayout.PerformLayout();
        _throttleLayout.ResumeLayout(false);
        _throttleLayout.PerformLayout();
        _learnedLayout.ResumeLayout(false);
        _learnedLayout.PerformLayout();
        _learnedGroup.ResumeLayout(false);
        _learnedGroup.PerformLayout();
        _buttonLayout.ResumeLayout(false);
        _buttonLayout.PerformLayout();
        ((System.ComponentModel.ISupportInitialize)_throttlePercent).EndInit();
        ResumeLayout(false);
    }

    private TableLayoutPanel _rootLayout;
    private Panel _contentViewport;
    private Label _summaryLabel;
    private ProgressBar _progressBar;
    private Label _currentLabel;
    private TableLayoutPanel _throttleLayout;
    private Label _throttleLabel;
    private NumericUpDown _throttlePercent;
    private Label _priorityLabel;
    private ComboBox _priorityComboBox;
    private GroupBox _learnedGroup;
    private TableLayoutPanel _learnedLayout;
    private Label _generationCaption;
    private Label _generationValue;
    private Label _publishedCaption;
    private Label _publishedValue;
    private Label _holdCaption;
    private Label _holdValue;
    private Label _closuresCaption;
    private Label _closuresValue;
    private Label _detectionsCaption;
    private Label _detectionsValue;
    private Label _answersCaption;
    private Label _answersValue;
    private Label _recoveredCaption;
    private Label _recoveredValue;
    private Label _checkpointCaption;
    private Label _checkpointValue;
    private Label _errorCaption;
    private Label _errorValue;
    private ListView _recordingsList;
    private ColumnHeader _nameColumn;
    private ColumnHeader _sizeColumn;
    private ColumnHeader _chunksColumn;
    private ColumnHeader _completedColumn;
    private ColumnHeader _errorColumn;
    private TableLayoutPanel _buttonLayout;
    private Button _evaluateNowButton;
    private Button _pauseButton;
    private Button _resumeButton;
    private Button _cancelButton;
    private Button _closeButton;
}
