using Xunit;

namespace CrystalLayout.Tests;

public class StripLayoutTests
{
    [Fact]
    public void EitherSharesChildNegotiationAndPreservesFractionalGeometry()
    {
        var a = new TestLeaf("A", (10.5f, 5.25f));
        var b = new TestLeaf("B", (8.125f, 9.5f));
        var group = new LayoutGroup(new StripLayout(1.25f),
        [
            new(a.Participant, new(1.5f, 2.25f, 0.5f, 0.25f), LayoutAlignment.Center),
            new(b.Participant, new(0.5f, 0.25f, 0.5f, 0.75f), LayoutAlignment.End, Orientation: LayoutOrientation.Horizontal)
        ]);
        var candidates = group.Suggest((40, 40)).ToArray();
        Assert.Equal([LayoutOrientation.Horizontal, LayoutOrientation.Vertical], candidates.Select(p => p.Orientation));
        Assert.Equal(1, a.Suggestions);
        Assert.Equal(1, b.Suggestions);
        Assert.Equal(LayoutOrientation.Either, a.LastOrientation);
        Assert.Equal(LayoutOrientation.Horizontal, b.LastOrientation);

        Assert.Equal((22.875f, 10.5f), candidates[0].Size);
        Assert.Equal((1.5f, 3.625f), candidates[0].Children[0].Offset);
        Assert.Equal((14.25f, 0.25f), candidates[0].Children[1].Offset);
        Assert.Equal((12.5f, 19.5f), candidates[1].Size);
        Assert.Equal((3.875f, 9.25f), candidates[1].Children[1].Offset);
    }

    [Theory]
    [InlineData(StripDistribution.Start, 25f, 0f, 15f)]
    [InlineData(StripDistribution.Center, 65f, 20f, 35f)]
    [InlineData(StripDistribution.End, 65f, 40f, 55f)]
    [InlineData(StripDistribution.Spread, 65f, 0f, 55f)]
    public void DistributionResolvesSurplusInEitherDirection(StripDistribution distribution, float extent, float first, float second)
    {
        var leaf = new TestLeaf("Leaf", (10, 10));
        var group = new LayoutGroup(new StripLayout(5, distribution), [new(leaf.Participant), new(leaf.Participant)]);
        var plans = group.Suggest((65, 65)).ToArray();
        Assert.Equal((extent, 10f), plans[0].Size);
        Assert.Equal((10f, extent), plans[1].Size);
        Assert.Equal([(first, 0f), (second, 0f)], plans[0].Children.Select(slot => slot.Offset));
        Assert.Equal([(0f, first), (0f, second)], plans[1].Children.Select(slot => slot.Offset));
    }

    [Fact]
    public void GroupAnchorsPreserveOrderAndRetryWithCompactChoices()
    {
        var start = new TestLeaf("Start", (35, 10));
        var center = new TestLeaf("Center", (48, 10), (20, 12));
        var end = new TestLeaf("End", (10, 10));
        var group = new LayoutGroup(new StripLayout(5, StripDistribution.Spread),
        [
            new(start.Participant, MainAlignment: LayoutAlignment.Start),
            new(center.Participant, MainAlignment: LayoutAlignment.Center),
            new(end.Participant, MainAlignment: LayoutAlignment.End)
        ]);
        var plan = Assert.Single(group.Suggest((100, 20), LayoutOrientation.Horizontal));
        Assert.Equal("Compact", plan.Presentation);
        Assert.Equal([0f, 52.5f, 90f], plan.Children.Select(slot => slot.Offset.X));
        Assert.Equal((100f, 12f), plan.Size);
        Assert.Empty(group.Suggest((74.75f, 20), LayoutOrientation.Horizontal));
    }

    [Theory]
    [InlineData(LayoutOrientation.Horizontal, 100f, 51.25f, 90f)]
    [InlineData(LayoutOrientation.Vertical, 100f, 51.25f, 90f)]
    [InlineData(LayoutOrientation.Vertical, 103f, 42f, 93f)]
    public void AsymmetricAnchorsCenterInTheRemainingInterval(LayoutOrientation direction,
        float main, float centerPosition, float endPosition)
    {
        bool horizontal = direction == LayoutOrientation.Horizontal;
        var a = new TestLeaf("Start", horizontal ? (37.5f, 10f) : (10f, 37.5f));
        var b = new TestLeaf("Center", horizontal ? (main == 100 ? 25 : 46.5f, 6) : (6, main == 100 ? 25 : 46.5f));
        var c = new TestLeaf("End", (10, 10));
        var group = new LayoutGroup(new StripLayout(4.5f),
        [
            new(a.Participant, CrossAlignment: LayoutAlignment.Center, MainAlignment: LayoutAlignment.Start),
            new(b.Participant, CrossAlignment: LayoutAlignment.Center, MainAlignment: LayoutAlignment.Center),
            new(c.Participant, CrossAlignment: LayoutAlignment.Center, MainAlignment: LayoutAlignment.End)
        ]);
        var plan = Assert.Single(group.Suggest(horizontal ? (main, 30) : (30, main), direction));
        Assert.Equal((0f, 0f), plan.Children[0].Offset);
        Assert.Equal(horizontal ? (centerPosition, 2f) : (2f, centerPosition), plan.Children[1].Offset);
        Assert.Equal(horizontal ? (endPosition, 0f) : (0f, endPosition), plan.Children[2].Offset);
    }

    [Fact]
    public void MissingGroupAnchorsAndReversedCuesHaveDeterministicBehavior()
    {
        var leaf = new TestLeaf("Item", (10, 10));
        var strip = new StripLayout(5);
        var centerOnly = new LayoutGroup(strip, [new(leaf.Participant, MainAlignment: LayoutAlignment.Center)]);
        var centered = Assert.Single(centerOnly.Suggest((50, 10), LayoutOrientation.Horizontal));
        Assert.Equal((20f, 0f), centered.Children[0].Offset);

        var anchored = new LayoutGroup(strip, [new(leaf.Participant), new(leaf.Participant, MainAlignment: LayoutAlignment.End)]);
        var plan = Assert.Single(anchored.Suggest((25, 10), LayoutOrientation.Horizontal));
        Assert.Equal([0f, 15f], plan.Children.Select(child => child.Offset.X));
        Assert.Empty(anchored.Suggest((24, 10), LayoutOrientation.Horizontal));

        var reversed = new LayoutGroup(strip, [new(leaf.Participant, MainAlignment: LayoutAlignment.End), new(leaf.Participant)]);
        Assert.Empty(reversed.Suggest((50, 50)));
    }

    [Fact]
    public void ConsecutiveGroupMembersKeepTheirMinimumGap()
    {
        var leaf = new TestLeaf("Leaf", (10, 2));
        var group = new LayoutGroup(new StripLayout(4),
        [
            new(leaf.Participant),
            new(leaf.Participant, MainAlignment: LayoutAlignment.Center),
            new(leaf.Participant, MainAlignment: LayoutAlignment.Center),
            new(leaf.Participant, MainAlignment: LayoutAlignment.End)
        ]);
        var plan = Assert.Single(group.Suggest((100, 20), LayoutOrientation.Horizontal));
        Assert.Equal([0f, 38f, 52f, 90f], plan.Children.Select(s => s.Offset.X));
    }

    [Fact]
    public void PackedCandidatesAreDeterministicAndNeverExceedTheOffer()
    {
        var adaptable = new TestLeaf("Adaptable", (25, 10), (10, 20), (20, 5));
        var fixedLeaf = new TestLeaf("Fixed", (10, 6));
        var group = new LayoutGroup(new StripLayout(5), [new(adaptable.Participant), new(fixedLeaf.Participant)]);
        var plans = group.Suggest((40, 30)).ToArray();
        Assert.Equal(["Preferred", "Compact", "Preferred", "Compact"], plans.Select(p => p.Presentation));
        Assert.Equal(Describe(plans), Describe(group.Suggest((40, 30))));
        var exact = Assert.Single(group.Suggest((25, 20), LayoutOrientation.Horizontal));
        Assert.Equal((25f, 20f), exact.Size);
        Assert.Equal("Adaptable 1", exact.Children[0].Proposition.Presentation);
        Assert.Empty(group.Suggest((24.99f, 20), LayoutOrientation.Horizontal));
        Assert.Empty(group.Suggest((100, 4), LayoutOrientation.Either));

        static string[] Describe(IEnumerable<LayoutProposition> candidates) =>
            candidates.Select(p => $"{p.Orientation} {p.Size} {p.Children[0].Proposition.Presentation}").ToArray();
    }

    [Fact]
    public void EmptyZeroAndSingleChildPlansHaveDefinedGeometry()
    {
        var strip = new StripLayout(8, StripDistribution.Spread);
        var empty = new LayoutGroup(strip, []);
        var emptyPlan = Assert.Single(empty.Suggest((0, 0), LayoutOrientation.Vertical));
        Assert.Equal((0f, 0f), emptyPlan.Size);
        Assert.Empty(emptyPlan.Children);
        empty.Arrange(emptyPlan, (-4, 0));

        var zero = new TestLeaf("Zero", (0, 0));
        var one = new LayoutGroup(strip, [new(zero.Participant)]);
        var plan = Assert.Single(one.Suggest((9, 7), LayoutOrientation.Horizontal));
        Assert.Equal((9f, 0f), plan.Size);
        Assert.Equal((4.5f, 0f), Assert.Single(plan.Children).Offset);
        Assert.Equal(0d, plan.ContentArea);
    }

    [Fact]
    public void NestedPlansRetainAreasAndRelocateWithoutRenegotiatingOrChangingEarlierPlacement()
    {
        var a = new TestLeaf("A", (4, 6));
        var b = new TestLeaf("B", (6, 2));
        var c = new TestLeaf("C", (3, 5));
        var inside = new LayoutGroup(new StripLayout(2), [new(a.Participant, new(1, 0, 1, 0)), new(b.Participant)]);
        var outside = new LayoutGroup(new StripLayout(1), [new(inside, new(2, 1, 2, 1),
            Orientation: LayoutOrientation.Horizontal), new(c.Participant)]);
        var accepted = Assert.Single(outside.Suggest((40, 40), LayoutOrientation.Vertical));
        Assert.Equal((18f, 14f), accepted.Size);
        Assert.Equal(252d, accepted.Area);
        Assert.Equal(387d, accepted.RecursiveArea);
        Assert.Equal(51d, accepted.ContentArea);

        outside.Arrange(accepted, (1.25f, -0.5f));
        Assert.Equal((4.25f, 0.5f), a.LastLocation);
        Assert.Equal((1.25f, 8.5f), c.LastLocation);
        Assert.Equal(1, a.Suggestions);
        Assert.Equal(1, b.Suggestions);
        Assert.Equal(1, c.Suggestions);
        var firstPresentation = a.LastProposition;
        Assert.Empty(outside.Suggest((2, 2)));
        Assert.Equal((4.25f, 0.5f), a.LastLocation);
        Assert.Equal(1, a.Arrangements);
        int suggestions = a.Suggestions + b.Suggestions + c.Suggestions;

        outside.Arrange(accepted, (-2.5f, 13.25f));
        outside.Arrange(accepted, (-2.5f, 13.25f));
        Assert.Equal((0.5f, 14.25f), a.LastLocation);
        Assert.Same(firstPresentation, a.LastProposition);
        Assert.Equal(3, a.Arrangements);
        Assert.Equal(suggestions, a.Suggestions + b.Suggestions + c.Suggestions);

        c.Participant.Invalidate();
        Assert.Throws<InvalidOperationException>(() => outside.Arrange(accepted, (0, 0)));
        Assert.Equal(3, a.Arrangements);
    }

    [Fact]
    public void EitherNegotiatesEachOccurrenceOnceAcrossMultipleLevels()
    {
        var leaf = new TestLeaf("Leaf", (6, 5), (3, 2));
        var strategy = new StripLayout(2);
        LayoutGroup current = new(strategy, [new(leaf.Participant), new(leaf.Participant)]);
        for (int i = 0; i < 4; i++) current = new LayoutGroup(strategy, [new(current), new(current)]);

        var plans = current.Suggest((2000, 2000)).ToArray();
        Assert.InRange(plans.Length, 2, 4);
        Assert.Equal(32, leaf.Suggestions);
        new LayoutPlacement(plans[0], (0.25f, 0.75f)).Arrange();
        Assert.Equal(32, leaf.Suggestions);
        Assert.Equal(32, leaf.Arrangements);
    }
}
