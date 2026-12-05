using System.Text.Json;
using WarpToolkit.Sensors;

namespace Sensored.Tests;

/// <summary>
///  Verifies calibration changes question confidence and timing without changing the rules.
/// </summary>
public sealed class EvaluationRoadLearnedModelTests
{
    private static readonly SensorEnvelope s_gps = SyntheticRecording.Drive(1).First();

    [Fact]
    public void ConfirmedAndRejectedLabelsMoveConfidenceInOppositeDirectionsAsEvidenceGrows()
    {
        const int Baseline = 45;
        RoadCondition condition = RoadCondition.HighwayDriving;
        int confirmedFew = CreateModel(confirmed: 4, rejected: 0).Calibrate(condition, Baseline);
        int confirmedMany = CreateModel(confirmed: 30, rejected: 0).Calibrate(condition, Baseline);
        int rejectedFew = CreateModel(confirmed: 0, rejected: 4).Calibrate(condition, Baseline);
        int rejectedMany = CreateModel(confirmed: 0, rejected: 30).Calibrate(condition, Baseline);

        Assert.True(confirmedMany > confirmedFew && confirmedFew > Baseline);
        Assert.True(rejectedMany < rejectedFew && rejectedFew < Baseline);
        Assert.Equal(Baseline, CreateModel(30, 0).Calibrate(RoadCondition.Stopped, Baseline));
    }

    [Fact]
    public void FrequentlyRejectedConditionMustHoldForFourSecondsBeforePrompting()
    {
        RoadLearningSession baseline = new("test");
        RoadLearningSession learned = new("test", CreateModel(confirmed: 4, rejected: 10));
        RoadLearningQuestion? baseQuestion = null;
        RoadLearningQuestion? learnedQuestion = null;
        for (int second = 0; second <= 36; second++)
        {
            RoadLearningSample sample = Sample(second);
            baseline.Observe(sample);
            learned.Observe(sample);
            baseQuestion ??= baseline.TryQuestion(sample.ReceivedAt, recordingPath: null);
            learnedQuestion ??= learned.TryQuestion(sample.ReceivedAt, recordingPath: null);
        }

        Assert.NotNull(baseQuestion);
        Assert.NotNull(learnedQuestion);
        Assert.Equal(RoadCondition.HighwayDriving, baseQuestion.Condition);
        Assert.Equal(baseQuestion.Condition, learnedQuestion.Condition);
        Assert.Equal(TimeSpan.FromSeconds(2), learnedQuestion.End - baseQuestion.End);
        Assert.Equal(baseQuestion.Confidence, learnedQuestion.RuleConfidence);
        Assert.Equal(7, learnedQuestion.LearnedModelGeneration);
        Assert.True(learnedQuestion.Confidence < baseQuestion.Confidence);
    }

    [Fact]
    public void PeekDoesNotStartHoldSuppressFutureQuestionsOrChangeLegacyAnswerShape()
    {
        RoadLearningSession session = new("test");
        for (int second = 0; second <= 32; second++)
        {
            session.Observe(Sample(second));
        }

        Assert.Equal(RoadCondition.HighwayDriving, session.Peek(At(32))?.Condition);
        session.Observe(Sample(33));
        session.Observe(Sample(34));
        DateTimeOffset now = At(34);
        Assert.Equal(RoadCondition.HighwayDriving, session.Peek(now)?.Condition);
        Assert.Null(session.TryQuestion(now, recordingPath: null));
        session.Observe(Sample(35));
        session.Observe(Sample(36));
        RoadLearningQuestion? question = session.TryQuestion(At(36), recordingPath: "test");
        Assert.NotNull(question);
        Assert.Equal(question.Confidence, session.Peek(At(36))?.Confidence);
        Assert.Null(session.TryQuestion(At(36), recordingPath: "test"));

        RoadLearningAnswer answer = new(1, question, 1, At(36));
        string payload = JsonSerializer.Serialize(answer, AtomicFile.JsonOptions);
        Assert.DoesNotContain("RuleConfidence", payload);
        Assert.DoesNotContain("LearnedModelGeneration", payload);
        RoadLearningAnswer? legacy = JsonSerializer.Deserialize<RoadLearningAnswer>(payload, AtomicFile.JsonOptions);
        Assert.Equal(question.Id, legacy?.Question.Id);
        Assert.Null(legacy!.Question.RuleConfidence);
        Assert.Null(legacy.Question.LearnedModelGeneration);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReplayCountsOneStableRunAcrossRepeatedObservations(bool highway)
    {
        RoadReplayEvaluator evaluator = new();
        for (int second = 0; second <= 50; second++)
        {
            double phase = second % 10;
            double speed = highway ? 30 : phase switch
            {
                < 4 => 1.5 * phase,
                < 7 => 6 - 2 * (phase - 4),
                _ => 0
            };
            evaluator.Observe(Gps(second, speed));
            evaluator.Observe(Gps(second, speed));
        }

        RoadCondition expected = highway ? RoadCondition.HighwayDriving : RoadCondition.StopAndGo;
        RoadReplayDetection detection = Assert.Single(evaluator.GetDetections(), item => item.Condition == expected);
        Assert.Equal(1, detection.Detections);
        Assert.Equal(1, detection.StableDetections);
        Assert.Equal(51, evaluator.EvaluatedSeconds);
    }

    internal static RoadLearningSample Sample(int second)
        => RoadLearningSampleFactory.FromInput(Gps(second, speed: 30), epoch: 0, estimate: null)!;

    private static DateTimeOffset At(int second)
        => SyntheticRecording.Origin.AddSeconds(second);

    private static SensorEnvelope Gps(int second, double speed)
    {
        DateTimeOffset time = At(second);

        return s_gps with
        {
            Sequence = second,
            ArrivalTimestamp = time,
            SourceTimestamp = time,
            Geolocation = s_gps.Geolocation!.Value with
            {
                SpeedMetersPerSecond = speed,
                CourseDegrees = double.NaN,
                SourceTimestamp = time,
                CoordinateTimestamp = time
            }
        };
    }

    private static RoadLearnedModel CreateModel(int confirmed, int rejected)
        => new(RoadLearningSession.ModelVersion, 0, [new(RoadCondition.HighwayDriving, 0, 0, 0, confirmed, rejected)])
        {
            Generation = 7
        };
}
