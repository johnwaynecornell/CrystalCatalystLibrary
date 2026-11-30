using System.Text.Json;
using Xunit;
using static SlideScramble.PortableLensCell;

namespace SlideScramble.Tests;

public class ShufflePopTests
{
    [Theory]
    [InlineData(Star, Square, Circle, Triangle)]
    [InlineData(Square, Triangle, Star, Circle)]
    [InlineData(Triangle, Circle, Square, Star)]
    [InlineData(Circle, Star, Triangle, Square)]
    [InlineData(Triangle, Square, Circle, Star)]
    [InlineData(Square, Star, Triangle, Circle)]
    [InlineData(Star, Circle, Square, Triangle)]
    [InlineData(Circle, Triangle, Star, Square)]
    public void PopProducesTheCanonicalCycleAtInteriorAndWrappedAnchors(
        PortableLensCell popStart, PortableLensCell popTarget, PortableLensCell canonicalStart,
        PortableLensCell stationary)
    {
        foreach (var (anchorX, anchorY) in new[] { (0, 0), (3, 0), (0, 2), (3, 2) })
        {
            var lens = AcceptedLens(anchorX, anchorY);
            var grid = new Grid(4, 3, 32);
            var rules = PuzzleRuleSet.CreateShuffleLogic();
            var controller = new SessionRecordingController(grid, rules);
            var before = OperationBoardSnapshot.FromGrid(grid);

            var request = Complete(lens, popStart, popTarget, shufflePop: true);
            var intent = Assert.IsType<ShuffleOperationIntent>(request.Intent);
            Assert.Equal(new ShuffleOperationIntent(anchorX, anchorY, canonicalStart, popStart), intent);

            var expected = before.Cells;
            var first = LensGestureOperationMapper.BoardPosition(canonicalStart, (anchorX, anchorY), 4, 3);
            var second = LensGestureOperationMapper.BoardPosition(popStart, (anchorX, anchorY), 4, 3);
            var third = LensGestureOperationMapper.BoardPosition(popTarget, (anchorX, anchorY), 4, 3);
            expected[second.Y, second.X] = before.TileAt(first.X, first.Y);
            expected[third.Y, third.X] = before.TileAt(second.X, second.Y);
            expected[first.Y, first.X] = before.TileAt(third.X, third.Y);

            var plan = Evaluate(before, intent, rules);
            Assert.Equal(1, plan.MoveCost);
            var animation = new OperationAnimationPlan(before, plan);
            Assert.Equal(3, animation.LogicalMotions.Count);
            var fixedCell = LensGestureOperationMapper.BoardPosition(stationary, (anchorX, anchorY), 4, 3);
            Assert.DoesNotContain(animation.LogicalMotions,
                m => (m.SourceX, m.SourceY) == fixedCell);

            controller.ApplyOperation(plan, intent.ToRecordingParameters());
            Assert.Equal(expected, OperationBoardSnapshot.FromGrid(grid).Cells);
            Assert.Equal(PortableLensInteractionPhase.Accepted, lens.Phase);
            Assert.False(lens.HasPendingGesture);

            var inverse = Assert.IsType<ShuffleOperationIntent>(
                Complete(lens, popStart, canonicalStart, shufflePop: true).Intent);
            Assert.Equal(ShuffleOperation.InvertGesture(intent), inverse);
            controller.ApplyOperation(Evaluate(OperationBoardSnapshot.FromGrid(grid), inverse, rules),
                inverse.ToRecordingParameters());
            Assert.Equal(before.Cells, OperationBoardSnapshot.FromGrid(grid).Cells);

            Assert.Equal(Complete(lens, popStart, popTarget, shufflePop: false, control: true),
                Complete(lens, popStart, popTarget, shufflePop: true, control: true));
        }
    }

    [Fact]
    public void RejectedPopLeavesTheAcceptedLensReadyForAnotherGesture()
    {
        var lens = AcceptedLens(3, 2);
        Assert.True(lens.BeginGesture(Star, control: false));
        Assert.Null(lens.CompleteGesture(Triangle, shufflePop: true));
        Assert.False(lens.HasPendingGesture);
        Assert.Equal(PortableLensInteractionPhase.Accepted, lens.Phase);

        Assert.True(lens.BeginGesture(Star, control: false));
        Assert.True(lens.TryGetGestureTarget(0, 3, out var target, out _, out int wrapY));
        Assert.Equal(Square, target);
        Assert.Equal(-3, wrapY);
        var intent = Assert.IsType<ShuffleOperationIntent>(lens.CompleteGesture(target, shufflePop: true)?.Intent);
        var board = OperationBoardSnapshot.FromGrid(new Grid(4, 3, 32));
        var rules = PuzzleRuleSet.CreateShuffleLogic();
        var rejection = new OperationRuleEvaluator(rules.Registry).EvaluateUiRequest(board, intent, rules,
            new HashSet<string>());
        Assert.False(rejection.IsAccepted);
        Assert.False(string.IsNullOrWhiteSpace(rejection.RejectionReason));
        Assert.Equal(PortableLensInteractionPhase.Accepted, lens.Phase);
        Assert.False(lens.HasPendingGesture);
    }

    [Fact]
    public void PopAndCanonicalInputProduceIdenticalRecordingsAndStandardPlayback()
    {
        var rules = PuzzleRuleSet.CreateShuffleLogic();
        var lens = AcceptedLens(3, 2);
        string Record(LensGestureRequest request)
        {
            var grid = new Grid(4, 3, 32);
            var controller = new SessionRecordingController(grid, rules);
            var intent = Assert.IsType<ShuffleOperationIntent>(request.Intent);
            controller.StartRecording();
            controller.ApplyOperation(Evaluate(OperationBoardSnapshot.FromGrid(grid), intent, rules),
                intent.ToRecordingParameters());
            return controller.StopRecording().ToJson();
        }

        string pop = Record(Complete(lens, Star, Square, shufflePop: true));
        Assert.Equal(Record(Complete(lens, Circle, Star, shufflePop: false)), pop);
        var recording = SessionRecording.FromJson(pop);
        var operation = Assert.Single(recording.Operations);
        var canonical = new ShuffleOperationIntent(3, 2, Circle, Star);
        Assert.True(JsonElement.DeepEquals(canonical.ToRecordingParameters(), operation.Parameters));
        Assert.Equal(1, operation.MoveCost);
        Assert.Equal(4, operation.PrimitiveMoves.Count);

        var replayGrid = new Grid(4, 3, 32);
        var replay = new SessionRecordingController(replayGrid, rules);
        replay.LoadPlayback(recording);
        var step = Assert.IsType<RecordedOperationPlaybackStep>(replay.GetPlaybackOperationStep(forward: true));
        var playbackPlan = step.CreateAnimationPlan(OperationBoardSnapshot.FromGrid(replayGrid));
        var timeline = new OperationAnimationTimeline(playbackPlan, OperationAnimationStyle.Logical);
        Assert.False(timeline.IsShufflePop);
        Assert.Equal(OperationAnimationTimeline.LogicalDurationSeconds, timeline.DurationSeconds);
        replay.CommitPlaybackOperationStep(step);

        replay.LoadPlayback(recording.Reverse());
        step = Assert.IsType<RecordedOperationPlaybackStep>(replay.GetPlaybackOperationStep(forward: true));
        replay.CommitPlaybackOperationStep(step);
        Assert.Equal(recording.InitialCells, OperationBoardSnapshot.FromGrid(replayGrid).Cells);
    }

    [Fact]
    public void PopTimelineCompressesReleasesAndSettlesBeforeCommitting()
    {
        var board = OperationBoardSnapshot.FromGrid(new Grid(4, 3, 32));
        var plan = Evaluate(board, new ShuffleOperationIntent(3, 2, Circle, Star), PuzzleRuleSet.CreateShuffleLogic());
        var visualPlan = new OperationAnimationPlan(board, plan);
        var timeline = new OperationAnimationTimeline(visualPlan, OperationAnimationStyle.Logical, shufflePop: true);
        double release = OperationAnimationTimeline.PopAnticipationSeconds;
        double settle = release + OperationAnimationTimeline.PopTravelSeconds;

        Assert.Equal(0f, timeline.GetFrame(release / 2).Progress);
        Assert.False(timeline.IsPopReleased);
        Assert.InRange(timeline.PopScale, 0.9f, 0.99f);
        Assert.Equal(0f, timeline.GetFrame(release).Progress);
        Assert.True(timeline.IsPopReleased);
        Assert.InRange(timeline.GetFrame((release + settle) / 2).Progress, 0.49f, 0.51f);
        Assert.Equal(1f, timeline.GetFrame((settle + timeline.DurationSeconds) / 2).Progress);
        Assert.InRange(timeline.PopScale, 1.01f, 1.05f);
        Assert.False(timeline.TryCommit(() => throw new InvalidOperationException()));
        Assert.True(timeline.GetFrame(timeline.DurationSeconds).IsComplete);
        Assert.Equal(1f, timeline.PopScale);
        int commits = 0;
        Assert.True(timeline.TryCommit(() => commits++));
        Assert.False(timeline.TryCommit(() => commits++));
        Assert.Equal(1, commits);

        var cancelled = new OperationAnimationTimeline(visualPlan, OperationAnimationStyle.Logical, shufflePop: true);
        cancelled.GetFrame(release / 2);
        Assert.True(cancelled.Cancel());
        Assert.False(cancelled.IsPopReleased);
        Assert.False(cancelled.TryCommit(() => throw new InvalidOperationException()));
    }

    [Fact]
    public void PrimitivePopShowsEveryRotationBetweenCompressionAndBounce()
    {
        var board = OperationBoardSnapshot.FromGrid(new Grid(4, 3, 32));
        var plan = Evaluate(board, new ShuffleOperationIntent(3, 2, Circle, Star), PuzzleRuleSet.CreateShuffleLogic());
        var visualPlan = new OperationAnimationPlan(board, plan);
        var timeline = new OperationAnimationTimeline(visualPlan, OperationAnimationStyle.Primitive, shufflePop: true);
        double release = OperationAnimationTimeline.PopAnticipationSeconds;
        double step = OperationAnimationTimeline.PrimitiveStepDurationSeconds;

        Assert.Equal(0f, timeline.GetFrame(release / 2).Progress);
        Assert.Equal(OperationAnimationStyle.Logical, timeline.FrameStyle);
        Assert.False(timeline.IsPopReleased);

        for (int i = 0; i < visualPlan.PrimitiveCount; i++)
        {
            var frame = timeline.GetFrame(release + step * (i + 0.5));
            Assert.Equal(OperationAnimationStyle.Primitive, timeline.FrameStyle);
            Assert.True(timeline.IsPopReleased);
            Assert.Equal(i, frame.PrimitiveIndex);
            Assert.InRange(frame.Progress, 0.49f, 0.51f);
            Assert.False(frame.IsComplete);
        }

        double settle = release + step * visualPlan.PrimitiveCount;
        Assert.Equal(1f, timeline.GetFrame((settle + timeline.DurationSeconds) / 2).Progress);
        Assert.Equal(OperationAnimationStyle.Logical, timeline.FrameStyle);
        Assert.True(timeline.PopScale > 1);
        Assert.True(timeline.GetFrame(timeline.DurationSeconds).IsComplete);
    }

    private static PortableLensInteractionController AcceptedLens(int x, int y)
    {
        var lens = new PortableLensInteractionController();
        Assert.True(lens.BeginPlacement(4, 3, x, y));
        Assert.True(lens.AcceptPosition());
        return lens;
    }

    private static LensGestureRequest Complete(PortableLensInteractionController lens, PortableLensCell start,
        PortableLensCell target, bool shufflePop, bool control = false)
    {
        Assert.True(lens.BeginGesture(start, control));
        return Assert.IsType<LensGestureRequest>(lens.CompleteGesture(target, shufflePop));
    }

    private static OperationPlan Evaluate(OperationBoardSnapshot board, ShuffleOperationIntent intent, PuzzleRuleSet rules)
    {
        var result = new OperationRuleEvaluator(rules.Registry).EvaluateUiRequest(board, intent, rules);
        Assert.True(result.IsAccepted, result.RejectionReason);
        return Assert.IsType<OperationPlan>(result.Plan);
    }
}
