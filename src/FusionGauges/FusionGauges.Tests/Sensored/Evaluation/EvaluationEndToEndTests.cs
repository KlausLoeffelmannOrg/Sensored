using WarpToolkit.Sensors;
using WarpToolkit.Sensors.Fusion;
using WarpToolkit.WinForms.AppServices;

namespace Sensored.Tests;

/// <summary>
///  Evaluates raw journal fixtures in a manually triggered worker and uses the model on a new drive.
/// </summary>
[Collection(EvaluationWorkerProcessCollection.Name)]
public sealed class EvaluationEndToEndTests : IDisposable
{
    private readonly string _root = Path.Combine(AppContext.BaseDirectory, "EvaluationTests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task ManuallyPublishedEvidenceExtendsTheNextDriveAndCalibratesItsRoadQuiz()
    {
        using CancellationTokenSource deadline = EvaluationWorkerProcessTests.CreateDeadline();
        CancellationToken token = deadline.Token;
        EvaluationPaths paths = new(Path.Combine(_root, "learning"));
        string sources = Path.Combine(_root, "recordings");
        string labels = Path.Combine(_root, "labels");
        await RecordingEvaluatorTests.WriteEvidenceDriveAsync(Path.Combine(sources, "first"));
        await RecordingEvaluatorTests.WriteEvidenceDriveAsync(Path.Combine(sources, "second"));
        await WriteLabelsAsync(labels);

        await using BackgroundEvaluationController controller = new(
            paths, sources, labels, dutyCyclePercent: 100, priority: EvaluationPriority.BelowNormal,
            executablePath: Path.Combine(AppContext.BaseDirectory, "Sensored.exe"));
        TaskCompletionSource<int> published = new(TaskCreationOptions.RunContinuationsAsynchronously);
        controller.ModelPublished += (_, generation) =>
        {
            if (generation >= 2)
            {
                published.TrySetResult(generation);
            }
        };
        DateTimeOffset now = SyntheticRecording.Origin;
        controller.UpdateConditions(new(
            Automatic: false, RequireAcPower: true, IdleMinutes: 5, DrivingOrReplay: false,
            OnAcPower: false, IdleSince: now, Now: now));
        await controller.StartAsync(manual: true);
        int publishedGeneration = await published.Task.WaitAsync(token);
        while (controller.Status.State != EvaluationState.NotRunning || controller.Status.RecordingsCompleted != 2)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), token);
        }

        LearnedModel model = Assert.IsType<LearnedModel>(LearnedModelStore.TryLoad(paths.Model));
        Assert.Equal(publishedGeneration, model.Generation);
        Assert.True(model.Gravity.Applicable);
        Assert.True(model.Gravity.ClosureLegs >= 20);
        DemoOptions options = DemoOptions.Default with { VehicleMount = EvaluationGravityHoldTests.Mount };
        IFusionEngine baseline = options.CreateFusionEngine(isReplay: false);
        IFusionEngine live = options.CreateFusionEngine(isReplay: false, learned: model);
        Assert.IsType<LearnedGravityFusionEngine>(live);
        (double standard, double learned) = MeasureSupport(baseline, live);
        Assert.InRange(standard, 20, 26);
        Assert.True(learned >= 3 * standard, $"Expected ≥3× live hold, got {standard:F1}s → {learned:F1}s.");
        Assert.True(learned >= 120, $"Learned hold lasted only {learned:F1}s.");

        RoadConditionEvidence evidence = Assert.Single(model.Road.Conditions,
            static item => item.Condition == RoadCondition.HighwayDriving);
        Assert.Equal(12, evidence.Confirmed);
        Assert.Equal(1, evidence.Rejected);
        RoadLearningQuestion baselineQuestion = AskHighwayQuestion(new("fresh live session"));
        RoadLearningQuestion calibrated = AskHighwayQuestion(new("fresh live session", model.Road));
        Assert.Equal(baselineQuestion.Condition, calibrated.Condition);
        Assert.Equal(baselineQuestion.Confidence, calibrated.RuleConfidence);
        Assert.True(calibrated.Confidence > baselineQuestion.Confidence);
        Assert.Equal(model.Generation, calibrated.LearnedModelGeneration);
    }

    [Fact]
    public void OnlyLiveMountedApplicableAndEnabledFusionUsesLearnedHold()
    {
        LearnedModel model = new(
            LearnedModel.SchemaName, LearnedModel.CurrentVersion, 1, SyntheticRecording.Origin,
            EvaluationLedger.EvaluatorVersion, "", new(2, 100), EvaluationGravityHoldTests.Model(),
            new(RoadLearningSession.ModelVersion, 0, []));
        DemoOptions options = DemoOptions.Default with { VehicleMount = EvaluationGravityHoldTests.Mount };

        Assert.IsType<LearnedGravityFusionEngine>(options.CreateFusionEngine(isReplay: false, learned: model));
        Assert.IsNotType<LearnedGravityFusionEngine>(options.CreateFusionEngine(isReplay: true, learned: model));
        Assert.IsNotType<LearnedGravityFusionEngine>(options.CreateFusionEngine(isReplay: false));
        Assert.IsNotType<LearnedGravityFusionEngine>(DemoOptions.Default.CreateFusionEngine(isReplay: false, learned: model));
        Assert.IsNotType<LearnedGravityFusionEngine>(options.CreateFusionEngine(
            isReplay: false, learned: model with { Gravity = model.Gravity with { Applicable = false } }));
        DemoOptions disabled = options with { Evaluation = options.Evaluation with { ApplyLearnedModel = false } };
        Assert.IsNotType<LearnedGravityFusionEngine>(disabled.CreateFusionEngine(isReplay: false, learned: model));
    }

    [Fact]
    public void EvaluationSettingsRoundTripAndInvalidBoundsAreClamped()
    {
        string path = Path.Combine(_root, "settings.json");
        BackgroundEvaluationOptions expected = new()
        {
            Automatic = true,
            RequireAcPower = false,
            IdleMinutes = 13,
            ThrottlePercent = 67,
            Priority = EvaluationPriority.BelowNormal,
            ApplyLearnedModel = false
        };
        using (WinFormsUserSettingsService settings = new(new()
        {
            SettingsFileProvider = () => new FileInfo(path)
        }))
        {
            DemoSettings.Save(settings, DemoOptions.Default with { Evaluation = expected });
            settings.Flush();
        }

        using WinFormsUserSettingsService restarted = new(new()
        {
            SettingsFileProvider = () => new FileInfo(path)
        });
        Assert.Equal(expected, DemoSettings.Load(restarted, DemoOptions.Default).Evaluation);
        restarted.Set(DemoSettings.EvaluationIdleMinutesKey, -30);
        restarted.Set(DemoSettings.EvaluationThrottlePercentKey, 1000);
        restarted.Set(DemoSettings.EvaluationPriorityKey, (EvaluationPriority)99);
        BackgroundEvaluationOptions clamped = DemoSettings.Load(restarted, DemoOptions.Default).Evaluation;
        Assert.Equal(1, clamped.IdleMinutes);
        Assert.Equal(100, clamped.ThrottlePercent);
        Assert.Equal(EvaluationPriority.Idle, clamped.Priority);
        restarted.Set(DemoSettings.EvaluationIdleMinutesKey, 300);
        restarted.Set(DemoSettings.EvaluationThrottlePercentKey, -60);
        clamped = DemoSettings.Load(restarted, DemoOptions.Default).Evaluation;
        Assert.Equal(120, clamped.IdleMinutes);
        Assert.Equal(5, clamped.ThrottlePercent);
    }

    private static async Task WriteLabelsAsync(string root)
    {
        RoadLearningSession session = new("labels");
        using RoadLearningJournal journal = new(root, session.Id);
        RoadLearningQuestion template = AskHighwayQuestion(session);
        for (int label = 0; label < 13; label++)
        {
            RoadLearningQuestion question = template with { Id = Guid.NewGuid() };
            await journal.AnswerAsync(question, level: label == 12 ? 0 : 1, now: template.End);
        }
    }

    private static RoadLearningQuestion AskHighwayQuestion(RoadLearningSession session)
    {
        for (int second = 0; second <= 36; second++)
        {
            RoadLearningSample sample = EvaluationRoadLearnedModelTests.Sample(second);
            session.Observe(sample);
            if (session.TryQuestion(sample.ReceivedAt, recordingPath: null) is { } question)
            {
                Assert.Equal(RoadCondition.HighwayDriving, question.Condition);
                return question;
            }
        }

        throw new InvalidOperationException("No highway question was generated.");
    }

    private static (double Baseline, double Learned) MeasureSupport(IFusionEngine baseline, IFusionEngine learned)
    {
        const int Departure = 6;
        DateTimeOffset movingStart = SyntheticRecording.Origin.AddSeconds(Departure);
        double lastBaseline = 0;
        double lastLearned = 0;
        foreach (SensorEnvelope input in SyntheticRecording.Drive(movingSeconds: 148, stoppedSeconds: Departure))
        {
            double elapsed = (input.SourceTimestamp - movingStart).TotalSeconds;
            if (elapsed >= 148)
            {
                break;
            }

            if (baseline.Process(input) is { IsAttitudeSupported: true })
            {
                lastBaseline = elapsed;
            }

            if (learned.Process(input) is { IsAttitudeSupported: true })
            {
                lastLearned = elapsed;
            }
        }

        return (lastBaseline, lastLearned);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
