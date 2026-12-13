namespace Sensored.Tests;

/// <summary>
///  Verifies the modeless evaluation status dialog layout, ledger groups and command state.
/// </summary>
[Collection(nameof(SensoredUiTestCollection))]
public sealed class EvaluationStatusDialogTests
{
    [Fact]
    public void StatusDialogFitsAndGroupsAPreparedLedger()
        => D2DTestEnvironment.RunOnSta(() =>
        {
            string root = Path.Combine(Path.GetTempPath(), "sensored-eval-ui-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                EvaluationPaths paths = new(root);
                string folder = Path.Combine(root, "recordings");
                Directory.CreateDirectory(folder);
                EvaluationLedger ledger = EvaluationLedger.Load(paths);
                ledger.Update(Entry("done-drive", folder, EvaluationRecordingState.Completed, bytes: 1_000));
                ledger.Update(Entry("active-drive", folder, EvaluationRecordingState.InProgress, bytes: 2_000));
                ledger.Update(Entry("queued-drive", folder, EvaluationRecordingState.Pending, bytes: 3_000));
                ledger.Update(Entry("failed-drive", folder, EvaluationRecordingState.Failed, bytes: 4_000, error: "disk full"));
                ledger.Update(Entry("partial-drive", folder, EvaluationRecordingState.Incomplete, bytes: 5_000));
                ledger.Save();

                using EvaluationStatusDialog dialog = new()
                {
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(-20_000, -20_000)
                };
                dialog.Show();
                dialog.ClientSize = new Size(900, 700);
                Rectangle area = Screen.FromControl(dialog).WorkingArea;
                dialog.Location = new Point(area.Left + 20, area.Top + 20);
                Rectangle chosenBounds = dialog.Bounds;
                dialog.LoadLedger(paths);
                dialog.ApplyStatus(Sample(EvaluationState.Evaluating, error: null));

                Assert.Equal(chosenBounds, dialog.Bounds);
                AssertFits(dialog, scalePercent: 100);
                Assert.Equal(400, dialog.ProgressValue);
                Assert.Contains("2 s → 4 s", dialog.HoldText, StringComparison.Ordinal);
                dialog.Scale(new SizeF(2f, 2f));
                dialog.PerformLayout();
                AssertFits(dialog, scalePercent: 200);
                Assert.Equal(
                    ["Processed", "In progress", "To do", "Failed", "Incomplete"],
                    dialog.RecordingGroups());
                Assert.Equal("Processed", dialog.GroupOf("done-drive"));
                Assert.Equal("In progress", dialog.GroupOf("active-drive"));
                Assert.Equal("To do", dialog.GroupOf("queued-drive"));
                Assert.Equal("Failed", dialog.GroupOf("failed-drive"));
                Assert.Equal("Incomplete", dialog.GroupOf("partial-drive"));
                Assert.Contains(dialog.RecordingNames(), static name => name == "failed-drive");
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        });

    [Theory]
    [InlineData(nameof(EvaluationState.Idle), true, false, false, false)]
    [InlineData(nameof(EvaluationState.Evaluating), false, true, false, true)]
    [InlineData(nameof(EvaluationState.Scanning), false, true, false, true)]
    [InlineData(nameof(EvaluationState.Paused), true, false, true, true)]
    [InlineData(nameof(EvaluationState.Faulted), true, false, false, false)]
    [InlineData(nameof(EvaluationState.Stopping), false, false, false, false)]
    public void CommandsFollowEvaluationState(
        string stateName,
        bool evaluateNow,
        bool pause,
        bool resume,
        bool cancel)
        => D2DTestEnvironment.RunOnSta(() =>
        {
            EvaluationState state = Enum.Parse<EvaluationState>(stateName);
            using EvaluationStatusDialog dialog = new();
            dialog.ApplyStatus(Sample(
                state,
                error: state == EvaluationState.Faulted ? "disk full" : null));

            Assert.Equal(evaluateNow, dialog.EvaluateNowEnabled);
            Assert.Equal(pause, dialog.PauseEnabled);
            Assert.Equal(resume, dialog.ResumeEnabled);
            Assert.Equal(cancel, dialog.CancelEnabled);
            Assert.True(dialog.CloseEnabled);
            Assert.Equal(state != EvaluationState.Stopping, dialog.ThrottleEnabled);
            if (state == EvaluationState.Faulted)
            {
                Assert.Contains("disk full", dialog.SummaryText, StringComparison.Ordinal);
            }
        });

    [Fact]
    public void ConfidenceCaptionNamesCalibratedEvidence()
    {
        Assert.Contains(
            "(experimental rule score)",
            RoadLearningQuizDialog.ConfidenceCaption(72, model: null),
            StringComparison.Ordinal);

        RoadLearnedModel model = new(
            ModelVersion: "road-rules-v2",
            EvaluatedSeconds: 120,
            Conditions:
            [
                new RoadConditionEvidence(
                    RoadCondition.RoughRoad,
                    Detections: 2,
                    StableDetections: 1,
                    Recordings: 1,
                    Confirmed: 3,
                    Rejected: 1)
            ])
        {
            EvaluatedRecordings = 4
        };

        Assert.Equal(
            "My guess - Confidence 80 %: (rule score calibrated by 8 evaluated drives/labels)",
            RoadLearningQuizDialog.ConfidenceCaption(80, model));
    }

    private static EvaluationLedgerEntry Entry(
        string name,
        string folder,
        EvaluationRecordingState state,
        long bytes,
        string? error = null)
        => new(
            Name: name,
            FolderPath: folder,
            Fingerprint: new string('a', 64),
            EvaluatorVersion: EvaluationLedger.EvaluatorVersion,
            ChunkParts: 4,
            State: state,
            PartCount: 8,
            Bytes: bytes,
            ChunksDone: state == EvaluationRecordingState.Completed ? 2 : 1,
            ChunkCount: 2,
            Attempts: 1,
            LastError: error,
            CompletedAt: state == EvaluationRecordingState.Completed
                ? DateTimeOffset.Parse("2026-07-01T10:00:00Z")
                : null,
            SourceMissing: false);

    private static EvaluationStatus Sample(EvaluationState state, string? error)
        => new(
            State: state,
            PauseReason: EvaluationPauseReason.None,
            CurrentRecording: "drive",
            CurrentChunk: 2,
            CurrentChunkCount: 8,
            CurrentPart: "part-0001",
            RecordingsTotal: 5,
            RecordingsCompleted: 1,
            RecordingsPending: 2,
            RecordingsFailed: 1,
            RecordingsIncomplete: 1,
            BytesProcessed: 40,
            BytesTotal: 100,
            DutyCyclePercent: 25,
            Priority: EvaluationPriority.Idle,
            ModelGeneration: 3,
            ModelPublishedAt: DateTimeOffset.Parse("2026-07-01T12:00:00Z"),
            GravityHoldSecondsBaseline: 2,
            GravityHoldSecondsLearned: 4,
            GravityClosureLegs: 6,
            RoadDetections: 9,
            RoadLabeledAnswers: 7,
            LastCheckpointAt: DateTimeOffset.Parse("2026-07-01T12:30:00Z"),
            RecoveredInterruptions: 1,
            LastError: error,
            UpdatedAt: DateTimeOffset.Parse("2026-07-01T12:31:00Z"));

    private static void AssertFits(EvaluationStatusDialog dialog, int scalePercent)
    {
        dialog.PerformLayout();
        Assert.True(dialog.ClientSize.Width > 0, $"Client width at {scalePercent}%.");
        Assert.True(dialog.ListSize.Width > 0 && dialog.ListSize.Height > 0, $"Recording list at {scalePercent}%.");
        Assert.All(
            dialog.CommandSizes,
            size => Assert.True(size.Width > 0 && size.Height > 0, $"Command button at {scalePercent}%."));
        Assert.Contains("Learned so far", dialog.LearnedText, StringComparison.Ordinal);
        AssertContained(dialog);
    }

    private static void AssertContained(Control parent)
    {
        Rectangle available = parent is ScrollableControl { AutoScroll: true } viewport
            ? viewport.DisplayRectangle
            : parent.ClientRectangle;
        foreach (Control child in parent.Controls)
        {
            Assert.True(child.Width > 0 && child.Height > 0, child.Name);
            Assert.True(
                child.Bounds.Right <= available.Right + 2
                    && child.Bounds.Bottom <= available.Bottom + 2,
                $"{child.Name} {child.Bounds} exceeds {parent.Name} {available}.");
            AssertContained(child);
        }
    }
}
