using Xunit;

namespace CrystalLayout.Tests;

public class FlowLayoutTests
{
    [Theory]
    [InlineData(LayoutOrientation.Horizontal)]
    [InlineData(LayoutOrientation.Vertical)]
    public void AdvertisesDistinctOrderedWrapsWithoutRenegotiating(LayoutOrientation direction)
    {
        var leaves = Enumerable.Range(0, 6).Select(i => new TestLeaf($"Item {i}", (10, 10))).ToArray();
        var group = new LayoutGroup(new FlowLayout(2, 2), leaves.Select(leaf => new LayoutChild(leaf.Participant)));
        var plans = group.Suggest((70, 70), direction).ToArray();
        Assert.Equal(new[] { (70f, 10f), (34f, 22f), (22f, 34f), (10f, 70f) },
            plans.Select(p => direction == LayoutOrientation.Horizontal ? p.Size : (p.Size.Height, p.Size.Width)));
        Assert.All(leaves, leaf => Assert.Equal(1, leaf.Suggestions));
        foreach (var plan in plans)
        {
            Assert.Equal(direction, plan.Orientation);
            Assert.Equal(leaves.Select(leaf => leaf.Participant), plan.Children.Select(slot => slot.Proposition.Participant));
            Assert.Equal(600, plan.ContentArea);
            Assert.Equal(plan.Area + 600, plan.RecursiveArea);
            Assert.Equal(600 / plan.Area, plan.PackingDensity);
            CheckGeometry(plan, (70, 70));
        }

        var twoRuns = plans[1];
        Assert.Equal(direction == LayoutOrientation.Horizontal ? (0f, 12f) : (12f, 0f), twoRuns.Children[3].Offset);
        var repeated = group.Suggest((70, 70), direction).ToArray();
        Assert.Equal(plans.Select(p => p.Size), repeated.Select(p => p.Size));
        for (int i = 0; i < plans.Length; i++)
            Assert.Equal(plans[i].Children.Select(c => c.Offset), repeated[i].Children.Select(c => c.Offset));
    }

    [Fact]
    public void RowsUseMarginsAndFractionalSpacingWithMixedCrossCues()
    {
        var a = new TestLeaf("A", (10.5f, 4));
        var b = new TestLeaf("B", (4, 8));
        var c = new TestLeaf("C", (11.5f, 3));
        var group = new LayoutGroup(new FlowLayout(1.5f, 2.25f),
        [
            new(a.Participant, new(1, 0.5f, 0.5f, 0.5f)),
            new(b.Participant, new(0.5f, 0, 1, 0.5f), LayoutAlignment.Start),
            new(c.Participant, CrossAlignment: LayoutAlignment.End)
        ]);
        var plan = group.Suggest((20, 20), LayoutOrientation.Horizontal).First();
        Assert.Equal((19f, 13.75f), plan.Size);
        Assert.Equal([(1f, 2.25f), (14f, 0f), (0f, 10.75f)], plan.Children.Select(c => c.Offset));
        CheckGeometry(plan, (20, 20));
    }

    [Fact]
    public void VerticalFlowCentersHeterogeneousItemsInEachColumnByDefault()
    {
        var narrow = new TestLeaf("Narrow", (4, 8));
        var wide = new TestLeaf("Wide", (10, 6));
        var right = new TestLeaf("Next", (7, 8));
        var group = new LayoutGroup(new FlowLayout(2, 3), [new(narrow.Participant), new(wide.Participant), new(right.Participant)]);
        var plan = group.Suggest((20, 16), LayoutOrientation.Vertical).First();
        Assert.Equal((20f, 16f), plan.Size);
        Assert.Equal([(3f, 0f), (0f, 10f), (13f, 0f)], plan.Children.Select(c => c.Offset));
        CheckGeometry(plan, (20, 16));
    }

    [Theory]
    [InlineData(StripDistribution.Start, 0f)]
    [InlineData(StripDistribution.Center, 6f)]
    [InlineData(StripDistribution.End, 12f)]
    [InlineData(StripDistribution.Spread, 6f)]
    public void ShortRowsDistributeWithinTheLongestPackedRow(StripDistribution distribution, float lastX)
    {
        var leaf = new TestLeaf("Square", (10, 10));
        var group = new LayoutGroup(new FlowLayout(2, 3, distribution),
            [new(leaf.Participant), new(leaf.Participant), new(leaf.Participant)]);
        var plan = group.Suggest((23, 23), LayoutOrientation.Horizontal).First();
        Assert.Equal((22f, 23f), plan.Size);
        Assert.Equal((lastX, 13f), plan.Children[2].Offset);
    }

    [Fact]
    public void GroupsOverrideDistributionOnlyInTheirOwnRun()
    {
        var leaf = new TestLeaf("Square", (10, 10));
        var group = new LayoutGroup(new FlowLayout(2, 3, StripDistribution.End),
            [new(leaf.Participant), new(leaf.Participant), new(leaf.Participant),
                new(leaf.Participant, MainAlignment: LayoutAlignment.Center)]);
        var plan = group.Suggest((34, 23), LayoutOrientation.Horizontal).First();
        Assert.Equal((12f, 13f), plan.Children[3].Offset);
    }

    [Fact]
    public void CompactFlowCanFitWhenPreferredRunsAreTooTall()
    {
        var leaf = new TestLeaf("Adaptable", (10, 8), (6, 5));
        var group = new LayoutGroup(new FlowLayout(1, 1), [new(leaf.Participant), new(leaf.Participant), new(leaf.Participant)]);
        var plan = Assert.Single(group.Suggest((20, 8), LayoutOrientation.Horizontal));
        Assert.StartsWith("Compact", plan.Presentation);
        Assert.Equal((20f, 5f), plan.Size);
        Assert.All(plan.Children, slot => Assert.Equal("Adaptable 1", slot.Proposition.Presentation));
        Assert.Empty(group.Suggest((19.75f, 8), LayoutOrientation.Horizontal));
    }

    [Fact]
    public void NestedFlowCanRelocateAndRetainsTheSelectedChildOccurrences()
    {
        var a = new TestLeaf("A", (6, 5));
        var b = new TestLeaf("B", (6, 4));
        var c = new TestLeaf("C", (7, 6));
        var nested = new LayoutGroup(new StripLayout(1),
            [new(a.Participant, CrossAlignment: LayoutAlignment.Center), new(b.Participant)]);
        var group = new LayoutGroup(new FlowLayout(2, 1.5f),
            [new(nested, Orientation: LayoutOrientation.Vertical), new(c.Participant)]);
        var plan = group.Suggest((10, 20), LayoutOrientation.Horizontal).First();
        Assert.Equal((7f, 17.5f), plan.Size);
        Assert.Equal((0f, 11.5f), plan.Children[1].Offset);
        Assert.Equal(2, plan.Children.Count);
        Assert.Equal(LayoutOrientation.Vertical, plan.Children[0].Proposition.Orientation);

        new LayoutPlacement(plan, (1.25f, -3.5f)).Arrange();
        Assert.Equal((1.25f, 8f), c.LastLocation);
        var selected = a.LastProposition;
        int arrangements = a.Arrangements;
        Assert.Empty(group.Suggest((0, 0)));
        Assert.Equal(arrangements, a.Arrangements);
        int suggestions = a.Suggestions + b.Suggestions + c.Suggestions;
        new LayoutPlacement(plan, (-1.75f, 2.25f)).Arrange();
        Assert.Equal((-1.75f, 13.75f), c.LastLocation);
        Assert.Same(selected, a.LastProposition);
        Assert.Equal(suggestions, a.Suggestions + b.Suggestions + c.Suggestions);
    }

    [Fact]
    public void EmptyAndSingleItemFlowUseTheirPackedEnvelopes()
    {
        Assert.Equal(2, new LayoutGroup(new FlowLayout(3, 4), []).Suggest((0, 0)).Count());
        var leaf = new TestLeaf("Single", (0, 6));
        var group = new LayoutGroup(new FlowLayout(3, 4, StripDistribution.Spread), [new(leaf.Participant)]);
        var plan = Assert.Single(group.Suggest((10, 6), LayoutOrientation.Horizontal));
        Assert.Equal((0f, 6f), plan.Size);
        Assert.Equal((0f, 0f), plan.Children[0].Offset);
        Assert.Equal(0, plan.PackingDensity);
        Assert.Empty(group.Suggest((10, 5.9f)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FlowLayout(runSpacing: float.NaN));
    }

    private static void CheckGeometry(LayoutProposition plan, (float Width, float Height) offer)
    {
        Assert.InRange(plan.Size.Width, 0, offer.Width);
        Assert.InRange(plan.Size.Height, 0, offer.Height);
        for (int i = 0; i < plan.Children.Count; i++)
        {
            var a = plan.Children[i];
            Assert.InRange(a.Offset.X + a.Proposition.Size.Width, 0, plan.Size.Width);
            Assert.InRange(a.Offset.Y + a.Proposition.Size.Height, 0, plan.Size.Height);
            for (int j = i + 1; j < plan.Children.Count; j++)
            {
                var b = plan.Children[j];
                Assert.True(a.Offset.X + a.Proposition.Size.Width <= b.Offset.X ||
                    b.Offset.X + b.Proposition.Size.Width <= a.Offset.X ||
                    a.Offset.Y + a.Proposition.Size.Height <= b.Offset.Y ||
                    b.Offset.Y + b.Proposition.Size.Height <= a.Offset.Y);
            }
        }
    }
}
