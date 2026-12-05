using System.ComponentModel;
using WarpToolkit.Sensors.Fusion;
using WarpToolkit.WinForms.Drawing.Symbols;
using WarpToolkit.WinForms.ToolStrips;

namespace Sensored;

/// <summary>
///  Shows background-evaluation progress on the status strip and opens its status window.
/// </summary>
public partial class MainForm
{
    private const int EvaluationStatusCoalesceMilliseconds = 1000;

    private ContextMenuStrip? _evaluationStatusMenu;
    private SymbolToolStripMenuItem? _evaluateNowMenuItem;
    private SymbolToolStripMenuItem? _pauseEvaluationMenuItem;
    private SymbolToolStripMenuItem? _resumeEvaluationMenuItem;
    private System.Windows.Forms.Timer? _evaluationStatusTimer;
    private bool _evaluationStatusDirty;
    private int _evaluationStatusPosted;

    /// <summary>
    ///  Raised when the status item asks for the evaluation window. The window itself is U3.
    /// </summary>
    internal event EventHandler? EvaluationStatusOpenRequested;

    private void ShowEvaluationStatus()
    {
        Form owner = Application.OpenForms.OfType<Form>().LastOrDefault(dialog => dialog is OptionsDialog && dialog.Visible)
            ?? this;
        EvaluationStatusDialog.ShowFor(owner, _evaluation);
        if (owner is OptionsDialog)
        {
            owner.FormClosed -= OnEvaluationStatusOwnerClosed;
            owner.FormClosed += OnEvaluationStatusOwnerClosed;
        }
    }

    private void OnEvaluationStatusOwnerClosed(object? sender, FormClosedEventArgs e)
    {
        if (sender is Form owner)
        {
            owner.FormClosed -= OnEvaluationStatusOwnerClosed;
        }

        if (!IsDisposed)
        {
            EvaluationStatusDialog.ReassignOwner(this);
        }
    }

    private void SetupEvaluationStatus()
    {
        _evaluationStatusButton.Symbol = SensorDemoSymbols.Learning;
        _evaluationStatusButton.DisplayStyle = ToolStripItemDisplayStyle.ImageAndText;
        _evaluationStatusMenu = new ContextMenuStrip(components);
        _evaluateNowMenuItem = CreateEvaluationMenuItem(
            "Evaluate recordings now",
            SensorDemoSymbols.Learning,
            OnEvaluateRecordingsNowClick);
        _pauseEvaluationMenuItem = CreateEvaluationMenuItem(
            "Pause",
            SensorDemoSymbols.ReplayPause,
            OnPauseEvaluationClick);
        _resumeEvaluationMenuItem = CreateEvaluationMenuItem(
            "Resume",
            SensorDemoSymbols.ReplayResume,
            OnResumeEvaluationClick);
        SymbolToolStripMenuItem statusItem = CreateEvaluationMenuItem(
            "Status…",
            SensorDemoSymbols.Learning,
            OnEvaluationStatusClick);
        _evaluationStatusMenu.Items.AddRange(
        [
            _evaluateNowMenuItem,
            _pauseEvaluationMenuItem,
            _resumeEvaluationMenuItem,
            statusItem
        ]);
        _evaluationStatusMenu.Opening += OnEvaluationStatusMenuOpening;
        _evaluationStatusButton.MouseUp += OnEvaluationStatusMouseUp;
        _evaluationStatusTimer = new System.Windows.Forms.Timer(components)
        {
            Interval = EvaluationStatusCoalesceMilliseconds
        };
        _evaluationStatusTimer.Tick += OnEvaluationStatusTimerTick;
        ApplyEvaluationStatus(null);
    }

    private static EvaluationStatus IdleEvaluationStatus(BackgroundEvaluationOptions options)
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
            DutyCyclePercent: options.ThrottlePercent,
            Priority: options.Priority,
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

    partial void OnBackgroundEvaluationInitialized()
    {
        if (_evaluation is not { } evaluation)
        {
            return;
        }

        evaluation.StatusChanged += OnEvaluationStatusChanged;
        ApplyEvaluationStatus(evaluation.Status);
    }

    private void OnEvaluationStatusChanged(object? sender, EventArgs e)
    {
        if (IsDisposed || !IsHandleCreated || !ReferenceEquals(sender, _evaluation))
        {
            return;
        }

        if (Interlocked.Exchange(ref _evaluationStatusPosted, 1) == 1)
        {
            return;
        }

        try
        {
            BeginInvoke(QueueEvaluationStatusRefresh);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ObjectDisposedException)
        {
            Interlocked.Exchange(ref _evaluationStatusPosted, 0);
        }
    }

    private void QueueEvaluationStatusRefresh()
    {
        Interlocked.Exchange(ref _evaluationStatusPosted, 0);
        if (IsDisposed || _evaluationStatusTimer is not { } timer)
        {
            return;
        }

        if (timer.Enabled)
        {
            _evaluationStatusDirty = true;
            return;
        }

        ApplyEvaluationStatus(_evaluation?.Status);
        timer.Start();
    }

    private void OnEvaluationStatusTimerTick(object? sender, EventArgs e)
    {
        _evaluationStatusTimer?.Stop();
        if (!_evaluationStatusDirty)
        {
            return;
        }

        _evaluationStatusDirty = false;
        ApplyEvaluationStatus(_evaluation?.Status);
        _evaluationStatusTimer?.Start();
    }

    /// <summary>
    ///  Paints one evaluation snapshot, or the idle caption when evaluation is not running.
    /// </summary>
    internal void ApplyEvaluationStatus(EvaluationStatus? status)
    {
        if (IsDisposed || Disposing)
        {
            return;
        }

        bool stopping = _statusStopping || status?.State == EvaluationState.Stopping;
        _evaluationStatusButton.Available = !stopping;
        if (stopping)
        {
            FitStatusFields();
            return;
        }

        EvaluationStatus shown = status ?? IdleEvaluationStatus(_options.Evaluation);
        _evaluationStatusButton.Text = EvaluationStatusText.Short(shown);
        _evaluationStatusButton.ToolTipText = EvaluationStatusText.Tooltip(shown);
        _evaluationStatusButton.ForeColor = StatusColor(EvaluationQuality(shown));
        _evaluationStatusButton.AccessibleDescription = _evaluationStatusButton.ToolTipText;
        FitStatusFields();
    }

    private void OnEvaluationStatusMouseUp(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Right || _evaluationStatusMenu is not { } menu)
        {
            return;
        }

        menu.Show(Cursor.Position);
    }

    private void OnEvaluationStatusClick(object? sender, EventArgs e)
    {
        EvaluationStatusOpenRequested?.Invoke(this, EventArgs.Empty);
        ShowEvaluationStatus();
    }

    private async void OnEvaluateRecordingsNowClick(object? sender, EventArgs e)
    {
        try
        {
            await EvaluateRecordingsNowAsync();
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or OperationCanceledException)
        {
            _log.Warning($"Could not start background evaluation: {exception.Message}");
        }
    }

    private async Task EvaluateRecordingsNowAsync()
    {
        if (_evaluation is not { } evaluation)
        {
            return;
        }

        await evaluation.StartAsync(manual: true);
    }

    private async void OnPauseEvaluationClick(object? sender, EventArgs e)
    {
        try
        {
            if (_evaluation is { } evaluation)
            {
                await evaluation.PauseAsync(EvaluationPauseReason.User);
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or OperationCanceledException)
        {
            _log.Warning($"Could not pause background evaluation: {exception.Message}");
        }
    }

    private async void OnResumeEvaluationClick(object? sender, EventArgs e)
    {
        try
        {
            if (_evaluation is { } evaluation)
            {
                await evaluation.ResumeAsync();
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or OperationCanceledException)
        {
            _log.Warning($"Could not resume background evaluation: {exception.Message}");
        }
    }

    private void OnEvaluationStatusMenuOpening(object? sender, CancelEventArgs e)
    {
        EvaluationState state = _evaluation?.Status.State ?? EvaluationState.NotRunning;
        if (_evaluateNowMenuItem is not null)
        {
            _evaluateNowMenuItem.Enabled = _evaluation is not null && state != EvaluationState.Stopping;
        }

        if (_pauseEvaluationMenuItem is not null)
        {
            _pauseEvaluationMenuItem.Enabled = state is EvaluationState.Evaluating
                or EvaluationState.Scanning
                or EvaluationState.Starting;
        }

        if (_resumeEvaluationMenuItem is not null)
        {
            _resumeEvaluationMenuItem.Enabled = state == EvaluationState.Paused;
        }
    }

    private static SymbolToolStripMenuItem CreateEvaluationMenuItem(
        string text,
        SvgSymbol symbol,
        EventHandler click)
    {
        SymbolToolStripMenuItem item = new(text)
        {
            Symbol = symbol,
            DisplayStyle = ToolStripItemDisplayStyle.ImageAndText
        };
        item.Click += click;

        return item;
    }

    private static TabletFrameQuality EvaluationQuality(EvaluationStatus status)
        => status.State switch
        {
            EvaluationState.Evaluating => TabletFrameQuality.Green,
            EvaluationState.Idle or EvaluationState.NotRunning
                when status.ModelGeneration > 0
                    && status.RecordingsPending == 0
                    && status.RecordingsFailed == 0
                => TabletFrameQuality.Green,
            EvaluationState.Paused or EvaluationState.Scanning or EvaluationState.Starting
                => TabletFrameQuality.Yellow,
            EvaluationState.Faulted => TabletFrameQuality.Red,
            EvaluationState.Idle or EvaluationState.NotRunning when status.LastError is not null
                => TabletFrameQuality.Red,
            _ => TabletFrameQuality.Unavailable
        };
}
