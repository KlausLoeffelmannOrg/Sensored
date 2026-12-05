using System.ComponentModel;
using WarpToolkit.Sensors.Fusion;

namespace Sensored;

public partial class MainForm
{
    private BackgroundEvaluationController? _evaluation;
    private LearnedModel? _learnedModel;
    private DateTimeOffset _evaluationIdleSince = DateTimeOffset.UtcNow;
    private bool _evaluationWasBusy;

    partial void OnBackgroundEvaluationInitialized();

    private EvaluationPaths BackgroundEvaluationPaths()
        => new(_automation is { } automation
            ? Path.Combine(automation.DirectoryPath, "learning")
            : EvaluationPaths.Root);

    private void InitializeBackgroundEvaluation()
    {
        if (_evaluation is not null || LicenseManager.UsageMode == LicenseUsageMode.Designtime)
        {
            return;
        }

        try
        {
            BackgroundEvaluationOptions options = _options.Evaluation;
            _evaluation = new(
                paths: BackgroundEvaluationPaths(),
                recordingsRoot: _options.RecordingRootFolder,
                labelsRoot: _automation?.LabelsPath ?? RoadLearningRoot,
                dutyCyclePercent: options.ThrottlePercent,
                priority: options.Priority);
            _evaluation.ModelPublished += OnEvaluationModelPublished;
            LoadLearnedModel();
            UpdateBackgroundEvaluationConditions();
            OnBackgroundEvaluationInitialized();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _log.Warning($"Background evaluation unavailable: {exception.Message}");
        }
    }

    /// <summary>
    ///  Loads one durable generation for future live sessions without modifying an active engine.
    /// </summary>
    private void LoadLearnedModel()
    {
        try
        {
            _learnedModel = LearnedModelStore.TryLoad(BackgroundEvaluationPaths().Model);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _learnedModel = null;
            _log.Warning($"Could not load learned model: {exception.Message}");
        }
    }

    private async void OnEvaluationModelPublished(object? sender, int generation)
    {
        if (!IsHandleCreated || IsDisposed)
        {
            return;
        }

        try
        {
            await InvokeAsync(() =>
            {
                if (!_shutdownStarted && ReferenceEquals(sender, _evaluation)
                    && (_learnedModel?.Generation ?? 0) < generation)
                {
                    LoadLearnedModel();
                }
            });
        }
        catch (Exception exception) when (exception is InvalidOperationException or OperationCanceledException)
        {
            // A queued notification may outlive the form's handle.
        }
    }

    private void UpdateBackgroundEvaluationConditions()
    {
        if (_evaluation is not { } evaluation || _shutdownStarted)
        {
            return;
        }

        DateTimeOffset now = DateTimeOffset.UtcNow;
        bool busy = _lease is not null || _replayPlayer is not null || _transitioning;
        if (_evaluationWasBusy && !busy)
        {
            _evaluationIdleSince = now;
        }

        _evaluationWasBusy = busy;
        BackgroundEvaluationOptions options = _options.Evaluation;
        evaluation.UpdateConditions(new(
            Automatic: options.Automatic,
            RequireAcPower: options.RequireAcPower,
            IdleMinutes: options.IdleMinutes,
            DrivingOrReplay: busy,
            OnAcPower: SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Online,
            IdleSince: _evaluationIdleSince,
            Now: now));
    }

    private void RearmBackgroundEvaluation()
    {
        _evaluationIdleSince = DateTimeOffset.UtcNow;
        UpdateBackgroundEvaluationConditions();
    }

    private async Task ApplyBackgroundEvaluationOptionsAsync(DemoOptions previous)
    {
        if (_evaluation is not { } evaluation)
        {
            return;
        }

        try
        {
            if (!string.Equals(previous.RecordingRootFolder, _options.RecordingRootFolder, StringComparison.OrdinalIgnoreCase))
            {
                await evaluation.SetRecordingsRootAsync(_options.RecordingRootFolder);
                RearmBackgroundEvaluation();
            }

            if (previous.Evaluation.ThrottlePercent != _options.Evaluation.ThrottlePercent
                || previous.Evaluation.Priority != _options.Evaluation.Priority)
            {
                await evaluation.SetThrottleAsync(_options.Evaluation.ThrottlePercent, _options.Evaluation.Priority);
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or OperationCanceledException)
        {
            _log.Warning($"Learning settings were saved but could not be applied to the worker: {exception.Message}");
        }

        UpdateBackgroundEvaluationConditions();
    }

    private async Task DisposeBackgroundEvaluationAsync()
    {
        if (_evaluation is not { } evaluation)
        {
            return;
        }

        _evaluation = null;
        evaluation.StatusChanged -= OnEvaluationStatusChanged;
        evaluation.ModelPublished -= OnEvaluationModelPublished;
        try
        {
            await evaluation.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException
            or UnauthorizedAccessException or Win32Exception)
        {
            _log.Warning($"Could not close the evaluation worker cleanly: {exception.Message}");
        }
    }

    private void LogLearnedGravity(IFusionEngine engine, LearnedModel? learned)
    {
        if (engine is LearnedGravityFusionEngine && learned is not null)
        {
            _log.Information(FormattableString.Invariant(
                $"Learned gyro hold active: generation {learned.Generation}, hold ≈ {learned.Gravity.LearnedHoldSeconds:0} s (baseline {learned.Gravity.BaselineHoldSeconds:0} s)."));
            return;
        }

        string reason = !_options.Evaluation.ApplyLearnedModel
            ? "disabled in options"
            : _options.VehicleMount is null
                ? "vehicle mount not configured"
                : learned?.Gravity.Reason ?? "no valid learned model";
        _log.Information($"Learned gyro hold not active: {reason}.");
    }
}
