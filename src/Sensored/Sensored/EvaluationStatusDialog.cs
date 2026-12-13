using System.ComponentModel;
using System.Globalization;

namespace Sensored;

/// <summary>
///  Modeless window for background-evaluation progress, learned evidence, and the work ledger.
/// </summary>
internal sealed partial class EvaluationStatusDialog : Form
{
    private static EvaluationStatusDialog? _instance;

    private readonly ListViewGroup _processedGroup = new("Processed") { Name = "Processed" };
    private readonly ListViewGroup _inProgressGroup = new("In progress") { Name = "In progress" };
    private readonly ListViewGroup _pendingGroup = new("To do") { Name = "To do" };
    private readonly ListViewGroup _failedGroup = new("Failed") { Name = "Failed" };
    private readonly ListViewGroup _incompleteGroup = new("Incomplete") { Name = "Incomplete" };
    private readonly System.Windows.Forms.Timer _refreshTimer;
    private readonly UiSupport.DialogLayout _dialogLayout;
    private BackgroundEvaluationController? _controller;
    private bool _applying;
    private bool _refreshDirty;
    private int _refreshPosted;
    private string _listKey = string.Empty;

    /// <summary>
    ///  Initializes a new instance of the <see cref="EvaluationStatusDialog"/> class.
    /// </summary>
    public EvaluationStatusDialog()
    {
        InitializeComponent();
        _dialogLayout = UiSupport.DialogLayout.Attach(this, _rootLayout, _buttonLayout);
        _priorityComboBox.SelectedIndex = 0;
        _recordingsList.Groups.AddRange(
        [
            _processedGroup,
            _inProgressGroup,
            _pendingGroup,
            _failedGroup,
            _incompleteGroup
        ]);
        _recordingsList.ShowGroups = true;
        _refreshTimer = new System.Windows.Forms.Timer(components) { Interval = 1000 };
        _refreshTimer.Tick += OnRefreshTick;
        Resize += (_, _) => FitSummary();
        FitSummary();
    }

    /// <summary>
    ///  Opens or focuses the single status window and binds it to the current controller.
    /// </summary>
    internal static EvaluationStatusDialog ShowFor(Form owner, BackgroundEvaluationController? controller)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (_instance is { IsDisposed: false } existing)
        {
            existing.Bind(controller);
            if (!existing.Visible)
            {
                existing.Show(owner);
            }

            existing.Activate();
            return existing;
        }

        EvaluationStatusDialog dialog = new()
        {
            Owner = owner
        };
        _instance = dialog;
        dialog.FormClosed += (_, _) =>
        {
            if (ReferenceEquals(_instance, dialog))
            {
                _instance = null;
            }
        };
        dialog.Bind(controller);
        dialog.Show(owner);
        return dialog;
    }

    /// <summary>
    ///  Moves a visible status window onto a surviving owner after a modal options dialog closes.
    /// </summary>
    internal static void ReassignOwner(Form owner)
    {
        if (_instance is { IsDisposed: false, Visible: true } dialog && dialog.Owner != owner)
        {
            dialog.Owner = owner;
        }
    }

    /// <summary>
    ///  The open status window, if one still exists.
    /// </summary>
    internal static EvaluationStatusDialog? Current
        => _instance is { IsDisposed: false } dialog ? dialog : null;

    /// <summary>
    ///  Closes the single instance when the dashboard is disposed.
    /// </summary>
    internal static void CloseInstance()
    {
        if (_instance is { IsDisposed: false } dialog)
        {
            dialog.Close();
        }
    }

    /// <summary>
    ///  Shows one snapshot and, when supplied, replaces the ledger rows.
    /// </summary>
    internal void ApplyStatus(EvaluationStatus status, IReadOnlyList<EvaluationRecordingInfo>? recordings = null)
    {
        _applying = true;
        try
        {
            _summaryLabel.Text = EvaluationStatusText.Summary(status);
            string partText = status.CurrentPart is { } part ? $" · {part}" : string.Empty;
            _currentLabel.Text = status.CurrentRecording is { } recording
                ? string.Create(
                    CultureInfo.CurrentCulture,
                    $"{recording} · chunk {status.CurrentChunk}/{status.CurrentChunkCount}{partText}")
                : "No recording in progress";
            _progressBar.Value = status.BytesTotal <= 0
                ? 0
                : (int)Math.Clamp(1000d * status.BytesProcessed / status.BytesTotal, 0, 1000);
            _generationValue.Text = status.ModelGeneration > 0
                ? status.ModelGeneration.ToString(CultureInfo.CurrentCulture)
                : "none";
            _publishedValue.Text = status.ModelPublishedAt?.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) ?? "none";
            _holdValue.Text = status.GravityHoldSecondsBaseline is { } baseline
                && status.GravityHoldSecondsLearned is { } learned
                    ? string.Create(CultureInfo.CurrentCulture, $"{baseline:0} s → {learned:0} s")
                    : "not learned";
            _closuresValue.Text = status.GravityClosureLegs.ToString(CultureInfo.CurrentCulture);
            _detectionsValue.Text = status.RoadDetections.ToString(CultureInfo.CurrentCulture);
            _answersValue.Text = status.RoadLabeledAnswers.ToString(CultureInfo.CurrentCulture);
            _recoveredValue.Text = status.RecoveredInterruptions.ToString(CultureInfo.CurrentCulture);
            _checkpointValue.Text = status.LastCheckpointAt?.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) ?? "none";
            _errorValue.Text = string.IsNullOrWhiteSpace(status.LastError) ? "none" : status.LastError;
            int throttle = Math.Clamp(status.DutyCyclePercent, 5, 100);
            if (_throttlePercent.Value != throttle)
            {
                _throttlePercent.Value = throttle;
            }

            int priorityIndex = status.Priority == EvaluationPriority.BelowNormal ? 1 : 0;
            if (_priorityComboBox.SelectedIndex != priorityIndex)
            {
                _priorityComboBox.SelectedIndex = priorityIndex;
            }

            bool stopping = status.State == EvaluationState.Stopping;
            _throttlePercent.Enabled = !stopping;
            _priorityComboBox.Enabled = !stopping;
            _evaluateNowButton.Enabled = !stopping && status.State is EvaluationState.NotRunning
                or EvaluationState.Idle
                or EvaluationState.Paused
                or EvaluationState.Faulted;
            _pauseButton.Enabled = status.State is EvaluationState.Evaluating
                or EvaluationState.Scanning
                or EvaluationState.Starting;
            _resumeButton.Enabled = status.State == EvaluationState.Paused;
            _cancelButton.Enabled = status.State is EvaluationState.Evaluating
                or EvaluationState.Scanning
                or EvaluationState.Starting
                or EvaluationState.Paused;
            _closeButton.Enabled = true;
            FitSummary();
        }
        finally
        {
            _applying = false;
        }

        if (recordings is not null)
        {
            ShowRecordings(recordings);
        }

        _dialogLayout.Refresh();
    }

    /// <summary>
    ///  Loads ledger rows from a prepared data root, including when no worker is running.
    /// </summary>
    internal void LoadLedger(EvaluationPaths paths)
        => ShowRecordings(EvaluationLedger.Load(paths).ToInfos());

    private void Bind(BackgroundEvaluationController? controller)
    {
        if (!ReferenceEquals(_controller, controller))
        {
            if (_controller is not null)
            {
                _controller.StatusChanged -= OnStatusChanged;
            }

            _controller = controller;
            if (controller is not null)
            {
                controller.StatusChanged += OnStatusChanged;
            }
        }

        EvaluationStatus status = controller?.Status ?? IdleStatus();
        ApplyStatus(status, controller?.ReadRecordings());
    }

    private void OnStatusChanged(object? sender, EventArgs e)
    {
        if (IsDisposed || !IsHandleCreated || !ReferenceEquals(sender, _controller))
        {
            return;
        }

        if (Interlocked.Exchange(ref _refreshPosted, 1) == 1)
        {
            return;
        }

        try
        {
            BeginInvoke(QueueRefresh);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ObjectDisposedException)
        {
            Interlocked.Exchange(ref _refreshPosted, 0);
        }
    }

    private void QueueRefresh()
    {
        Interlocked.Exchange(ref _refreshPosted, 0);
        if (IsDisposed)
        {
            return;
        }

        if (_refreshTimer.Enabled)
        {
            _refreshDirty = true;
            return;
        }

        RefreshFromController(reloadList: true);
        _refreshTimer.Start();
    }

    private void OnRefreshTick(object? sender, EventArgs e)
    {
        _refreshTimer.Stop();
        if (!_refreshDirty || IsDisposed)
        {
            return;
        }

        _refreshDirty = false;
        RefreshFromController(reloadList: true);
        _refreshTimer.Start();
    }

    private void RefreshFromController(bool reloadList)
    {
        if (_controller is not { } controller)
        {
            return;
        }

        EvaluationStatus status = controller.Status;
        string key = string.Create(
            CultureInfo.InvariantCulture,
            $"{status.CurrentRecording}|{status.CurrentChunk}|{status.RecordingsCompleted}|{status.RecordingsPending}|{status.RecordingsFailed}|{status.RecordingsIncomplete}");
        bool listChanged = reloadList && !string.Equals(key, _listKey, StringComparison.Ordinal);
        ApplyStatus(status, listChanged ? controller.ReadRecordings() : null);
        if (listChanged)
        {
            _listKey = key;
        }
    }

    private void ShowRecordings(IReadOnlyList<EvaluationRecordingInfo> recordings)
    {
        _recordingsList.BeginUpdate();
        try
        {
            _recordingsList.Items.Clear();
            foreach (EvaluationRecordingInfo recording in recordings)
            {
                string error = recording.SourceMissing
                    ? "Recording folder is missing"
                    : recording.Error ?? string.Empty;
                ListViewItem item = new(
                [
                    recording.Name,
                    FormatBytes(recording.Bytes),
                    string.Create(CultureInfo.CurrentCulture, $"{recording.ChunksDone}/{recording.ChunkCount}"),
                    recording.CompletedAt?.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) ?? string.Empty,
                    error
                ])
                {
                    Group = GroupFor(recording.State),
                    Name = recording.Name
                };
                _recordingsList.Items.Add(item);
            }
        }
        finally
        {
            _recordingsList.EndUpdate();
        }
    }

    private ListViewGroup GroupFor(EvaluationRecordingState state)
        => state switch
        {
            EvaluationRecordingState.Completed => _processedGroup,
            EvaluationRecordingState.InProgress => _inProgressGroup,
            EvaluationRecordingState.Failed => _failedGroup,
            EvaluationRecordingState.Incomplete => _incompleteGroup,
            _ => _pendingGroup
        };

    private void FitSummary()
    {
        int width = Math.Max(160, ClientSize.Width - _rootLayout.Padding.Horizontal - 24);
        if (_summaryLabel.MaximumSize.Width != width)
        {
            _summaryLabel.MaximumSize = new Size(width, 0);
            _currentLabel.MaximumSize = new Size(width, 0);
            _errorValue.MaximumSize = new Size(Math.Max(80, width / 2), 0);
        }
    }

    private async void OnEvaluateNowClick(object? sender, EventArgs e)
    {
        try
        {
            if (_controller is { } controller)
            {
                await controller.StartAsync(manual: true);
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or OperationCanceledException)
        {
            Report(exception);
        }
    }

    private async void OnPauseClick(object? sender, EventArgs e)
    {
        try
        {
            if (_controller is { } controller)
            {
                await controller.PauseAsync(EvaluationPauseReason.User);
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or OperationCanceledException)
        {
            Report(exception);
        }
    }

    private async void OnResumeClick(object? sender, EventArgs e)
    {
        try
        {
            if (_controller is { } controller)
            {
                await controller.ResumeAsync();
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or OperationCanceledException)
        {
            Report(exception);
        }
    }

    private async void OnCancelClick(object? sender, EventArgs e)
    {
        try
        {
            if (_controller is { } controller)
            {
                await controller.CancelAsync();
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or OperationCanceledException)
        {
            Report(exception);
        }
    }

    private void OnCloseClick(object? sender, EventArgs e)
        => Close();

    private async void OnThrottleChanged(object? sender, EventArgs e)
    {
        if (_applying)
        {
            return;
        }

        try
        {
            await ApplyThrottleAsync();
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException
            or OperationCanceledException or ArgumentOutOfRangeException)
        {
            Report(exception);
        }
    }

    private async void OnPriorityChanged(object? sender, EventArgs e)
    {
        if (_applying)
        {
            return;
        }

        try
        {
            await ApplyThrottleAsync();
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException
            or OperationCanceledException or ArgumentOutOfRangeException)
        {
            Report(exception);
        }
    }

    private async Task ApplyThrottleAsync()
    {
        if (_controller is not { } controller || _priorityComboBox.SelectedIndex < 0)
        {
            return;
        }

        EvaluationPriority priority = _priorityComboBox.SelectedIndex == 1
            ? EvaluationPriority.BelowNormal
            : EvaluationPriority.Idle;
        await controller.SetThrottleAsync((int)_throttlePercent.Value, priority);
    }

    private void Report(Exception exception)
        => _errorValue.Text = exception.Message;

    private static EvaluationStatus IdleStatus()
        => new(
            State: EvaluationState.NotRunning,
            PauseReason: EvaluationPauseReason.None,
            CurrentRecording: null,
            CurrentChunk: 0,
            CurrentChunkCount: 0,
            CurrentPart: null,
            RecordingsTotal: 0,
            RecordingsCompleted: 0,
            RecordingsPending: 0,
            RecordingsFailed: 0,
            RecordingsIncomplete: 0,
            BytesProcessed: 0,
            BytesTotal: 0,
            DutyCyclePercent: 25,
            Priority: EvaluationPriority.Idle,
            ModelGeneration: 0,
            ModelPublishedAt: null,
            GravityHoldSecondsBaseline: null,
            GravityHoldSecondsLearned: null,
            GravityClosureLegs: 0,
            RoadDetections: 0,
            RoadLabeledAnswers: 0,
            LastCheckpointAt: null,
            RecoveredInterruptions: 0,
            LastError: null,
            UpdatedAt: DateTimeOffset.UtcNow);

    private static string FormatBytes(long bytes)
        => bytes < 1024
            ? string.Create(CultureInfo.CurrentCulture, $"{bytes} B")
            : bytes < 1024 * 1024
                ? string.Create(CultureInfo.CurrentCulture, $"{bytes / 1024d:0.0} KB")
                : string.Create(CultureInfo.CurrentCulture, $"{bytes / 1024d / 1024d:0.0} MB");

    internal bool EvaluateNowEnabled
        => _evaluateNowButton.Enabled;

    internal bool PauseEnabled
        => _pauseButton.Enabled;

    internal bool ResumeEnabled
        => _resumeButton.Enabled;

    internal bool CancelEnabled
        => _cancelButton.Enabled;

    internal bool CloseEnabled
        => _closeButton.Enabled;

    internal bool ThrottleEnabled
        => _throttlePercent.Enabled;

    internal string SummaryText
        => _summaryLabel.Text;

    internal string LearnedText
        => _learnedGroup.Text;

    internal string HoldText
        => _holdValue.Text;

    internal int ProgressValue
        => _progressBar.Value;

    internal Size ListSize
        => _recordingsList.Size;

    internal Size[] CommandSizes
        => [.. _buttonLayout.Controls.Cast<Control>().Select(static control => control.Size)];

    internal string[] RecordingGroups()
        =>
        [
            .. _recordingsList.Groups.Cast<ListViewGroup>()
                .Where(group => _recordingsList.Items.Cast<ListViewItem>().Any(item => item.Group == group))
                .Select(static group => group.Header)
        ];

    internal string[] RecordingNames()
        => [.. _recordingsList.Items.Cast<ListViewItem>().Select(static item => item.Text)];

    internal string? GroupOf(string name)
        => _recordingsList.Items.Cast<ListViewItem>().FirstOrDefault(item => item.Text == name)?.Group?.Header;
}
