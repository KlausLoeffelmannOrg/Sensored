using WarpToolkit.WinForms.ToolStrips;

namespace Sensored;

/// <summary>
///  Edits when recordings are evaluated and whether the learned model is applied live.
/// </summary>
internal sealed partial class OptionsDialog
{
    private readonly CheckBox _evaluateAutomaticallyCheckBox = new()
    {
        Name = "_evaluateAutomaticallyCheckBox",
        Text = "Evaluate recordings automatically while not driving",
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(3),
        UseVisualStyleBackColor = true
    };

    private readonly CheckBox _evaluationAcPowerCheckBox = new()
    {
        Name = "_evaluationAcPowerCheckBox",
        Text = "Only on AC power",
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(3),
        UseVisualStyleBackColor = true
    };

    private readonly Label _evaluationIdleLabel = new()
    {
        Name = "_evaluationIdleLabel",
        Text = "Start after idle (minutes)",
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(3)
    };

    private readonly NumericUpDown _evaluationIdleMinutes = new()
    {
        Name = "_evaluationIdleMinutes",
        Minimum = 1,
        Maximum = 120,
        Increment = 1,
        DecimalPlaces = 0,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(3),
        AutoSize = false,
        Height = 23,
        Width = 96
    };

    private readonly Label _evaluationThrottleLabel = new()
    {
        Name = "_evaluationThrottleLabel",
        Text = "CPU throttle (%)",
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(3)
    };

    private readonly NumericUpDown _evaluationThrottlePercent = new()
    {
        Name = "_evaluationThrottlePercent",
        Minimum = 5,
        Maximum = 100,
        Increment = 5,
        DecimalPlaces = 0,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(3),
        AutoSize = false,
        Height = 23,
        Width = 96
    };

    private readonly Label _evaluationPriorityLabel = new()
    {
        Name = "_evaluationPriorityLabel",
        Text = "Process priority",
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(3)
    };

    private readonly ComboBox _evaluationPriorityComboBox = new()
    {
        Name = "_evaluationPriorityComboBox",
        DropDownStyle = ComboBoxStyle.DropDownList,
        Anchor = AnchorStyles.Left | AnchorStyles.Right,
        Margin = new Padding(3)
    };

    private readonly CheckBox _applyLearnedModelCheckBox = new()
    {
        Name = "_applyLearnedModelCheckBox",
        Text = "Apply learned results to live fusion and road quiz",
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(3),
        UseVisualStyleBackColor = true
    };

    private readonly Label _evaluationExplanationLabel = new()
    {
        Name = "_evaluationExplanationLabel",
        AutoSize = true,
        Anchor = AnchorStyles.Left | AnchorStyles.Right,
        Margin = new Padding(3),
        Text = "Sensored can read finalized recordings while the app is open and publish a learned gyro-drift bound "
            + "plus calibrated road-quiz confidence. It does not store gravity, a vehicle mount, or accelerometer bias, "
            + "and replay stays unchanged. Automatic evaluation waits until the car is idle, pauses while driving, "
            + "and can stay off battery power."
    };

    private readonly Button _openEvaluationStatusButton = new()
    {
        Name = "_openEvaluationStatusButton",
        Text = "Open status…",
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(3),
        UseVisualStyleBackColor = true
    };

    private readonly SymbolToolStripButton _learningSectionButton = new("Learning")
    {
        Name = "_learningSectionButton",
        CheckOnClick = true
    };

    /// <summary>
    ///  Raised when the user wants the evaluation status window without closing options.
    /// </summary>
    internal event EventHandler? EvaluationStatusRequested;

    private void BuildLearningPage()
    {
        TabPage page = new()
        {
            Name = "_learningPage",
            Text = "Learning",
            AutoScroll = true,
            UseVisualStyleBackColor = true
        };
        TableLayoutPanel layout = new()
        {
            Name = "_learningLayout",
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            Dock = DockStyle.Top,
            Padding = new Padding(12),
            Margin = new Padding(3)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        layout.RowCount = 8;
        for (int row = 0; row < layout.RowCount; row++)
        {
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }

        layout.Controls.Add(_evaluateAutomaticallyCheckBox, 0, 0);
        layout.SetColumnSpan(_evaluateAutomaticallyCheckBox, 2);
        layout.Controls.Add(_evaluationAcPowerCheckBox, 0, 1);
        layout.SetColumnSpan(_evaluationAcPowerCheckBox, 2);
        layout.Controls.Add(_evaluationIdleLabel, 0, 2);
        layout.Controls.Add(_evaluationIdleMinutes, 1, 2);
        layout.Controls.Add(_evaluationThrottleLabel, 0, 3);
        layout.Controls.Add(_evaluationThrottlePercent, 1, 3);
        layout.Controls.Add(_evaluationPriorityLabel, 0, 4);
        layout.Controls.Add(_evaluationPriorityComboBox, 1, 4);
        layout.Controls.Add(_applyLearnedModelCheckBox, 0, 5);
        layout.SetColumnSpan(_applyLearnedModelCheckBox, 2);
        layout.Controls.Add(_evaluationExplanationLabel, 0, 6);
        layout.SetColumnSpan(_evaluationExplanationLabel, 2);
        layout.Controls.Add(_openEvaluationStatusButton, 0, 7);
        page.Controls.Add(layout);
        page.Resize += (_, _) => FitLearningCaptions(page);
        _tabControl.TabPages.Add(page);
        FitLearningCaptions(page);

        PriorityChoice[] priorities =
        [
            new(Caption: "Idle", Priority: EvaluationPriority.Idle),
            new(Caption: "Below normal", Priority: EvaluationPriority.BelowNormal)
        ];
        _evaluationPriorityComboBox.DisplayMember = nameof(PriorityChoice.Caption);
        _evaluationPriorityComboBox.DataSource = priorities;
        BackgroundEvaluationOptions evaluation = _options.Evaluation;
        _evaluateAutomaticallyCheckBox.Checked = evaluation.Automatic;
        _evaluationAcPowerCheckBox.Checked = evaluation.RequireAcPower;
        _evaluationIdleMinutes.Value = Math.Clamp(evaluation.IdleMinutes, 1, 120);
        _evaluationThrottlePercent.Value = Math.Clamp(evaluation.ThrottlePercent, 5, 100);
        _evaluationPriorityComboBox.SelectedItem = priorities.First(choice => choice.Priority == evaluation.Priority);
        _applyLearnedModelCheckBox.Checked = evaluation.ApplyLearnedModel;
        _evaluateAutomaticallyCheckBox.CheckedChanged += OnEvaluateAutomaticallyChanged;
        _openEvaluationStatusButton.Click += OnOpenEvaluationStatusClick;
        OnEvaluateAutomaticallyChanged(this, EventArgs.Empty);

        _learningSectionButton.Symbol = SensorDemoSymbols.Learning;
        _learningSectionButton.ToolTipText = "Background evaluation and learned-model options";
        _learningSectionButton.Click += (_, _) => _tabControl.SelectedTab = page;
        _sectionToolStrip.Items.Add(_learningSectionButton);
        _tabControl.SelectedIndexChanged += (_, _) =>
            _learningSectionButton.Checked = ReferenceEquals(_tabControl.SelectedTab, page);
    }

    private void FitLearningCaptions(TabPage page)
    {
        int width = Math.Max(160, page.ClientSize.Width - page.Controls[0].Padding.Horizontal - 24);
        Size limit = new(width, 0);
        if (_evaluationExplanationLabel.MaximumSize != limit)
        {
            _evaluationExplanationLabel.MaximumSize = limit;
            _evaluateAutomaticallyCheckBox.MaximumSize = limit;
            _evaluationAcPowerCheckBox.MaximumSize = limit;
            _applyLearnedModelCheckBox.MaximumSize = limit;
        }
    }

    private void OnEvaluateAutomaticallyChanged(object? sender, EventArgs e)
    {
        bool automatic = _evaluateAutomaticallyCheckBox.Checked;
        _evaluationAcPowerCheckBox.Enabled = automatic;
        _evaluationIdleLabel.Enabled = automatic;
        _evaluationIdleMinutes.Enabled = automatic;
    }

    private void OnOpenEvaluationStatusClick(object? sender, EventArgs e)
        => EvaluationStatusRequested?.Invoke(this, EventArgs.Empty);

    private BackgroundEvaluationOptions ReadLearningOptions()
        => new()
        {
            Automatic = _evaluateAutomaticallyCheckBox.Checked,
            RequireAcPower = _evaluationAcPowerCheckBox.Checked,
            IdleMinutes = (int)_evaluationIdleMinutes.Value,
            ThrottlePercent = (int)_evaluationThrottlePercent.Value,
            Priority = _evaluationPriorityComboBox.SelectedItem is PriorityChoice choice
                ? choice.Priority
                : EvaluationPriority.Idle,
            ApplyLearnedModel = _applyLearnedModelCheckBox.Checked
        };

    /// <summary>Pairs a priority caption with the saved worker priority.</summary>
    private sealed record PriorityChoice(string Caption, EvaluationPriority Priority);
}
