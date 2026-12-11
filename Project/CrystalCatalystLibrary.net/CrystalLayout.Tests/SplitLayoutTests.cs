using Xunit;

namespace CrystalLayout.Tests;

public class SplitLayoutTests
{
    [Theory]
    [InlineData(LayoutOrientation.Horizontal, 0.25f)]
    [InlineData(LayoutOrientation.Vertical, 0f)]
    [InlineData(LayoutOrientation.Vertical, 1f)]
    public void AllocationKeepsTheSeparatorOutsideBothPanes(LayoutOrientation direction, float ratio)
    {
        var group = Group(new SplitLayout(direction, ratio, 8), Flexible(), Flexible());
        var plan = Plan(group, (208, 208));
        Assert.Equal(ratio, plan.ActualRatio);
        float extent = ratio * 200;
        if (direction == LayoutOrientation.Horizontal)
        {
            Assert.Equal(new SplitRegion(0, 0, extent, 208), plan.RegionA);
            Assert.Equal(new SplitRegion(extent, 0, 8, 208), plan.Divider);
            Assert.Equal(new SplitRegion(extent + 8, 0, 200 - extent, 208), plan.RegionB);
        }
        else
        {
            Assert.Equal(new SplitRegion(0, 0, 208, extent), plan.RegionA);
            Assert.Equal(new SplitRegion(0, extent, 208, 8), plan.Divider);
            Assert.Equal(new SplitRegion(0, extent + 8, 208, 200 - extent), plan.RegionB);
        }
    }

    [Theory]
    [InlineData(65, 20, .65f)]
    [InlineData(20, 67, .33f)]
    public void ReciprocallyNegotiatesAndReturnsTowardRequestedRatio(int minimumA, int minimumB, float expected)
    {
        var strategy = new SplitLayout(LayoutOrientation.Horizontal, .4f, 10);
        var group = Group(strategy, Minimum(minimumA), Minimum(minimumB));
        Assert.InRange(Plan(group, (110, 30)).ActualRatio, expected - .002f, expected + .002f);
        Assert.Equal(.4f, strategy.Ratio);
        Assert.Equal(.4f, Plan(group, (260, 30)).ActualRatio);
        Assert.Empty(group.Suggest((minimumA + minimumB + 5, 30)));
    }

    [Fact]
    public void ExploresDiscontinuousOffersAndUsesFirstCompatibleAlternative()
    {
        var a = new LayoutParticipant((owner, offer, _) =>
            offer.Width is >= 72 and <= 76
                ? [new(owner, (100, 20), "Oversize"), new(owner, (42, 20), "Compact")]
                : [], (_, _) => { });
        var b = new LayoutParticipant((owner, offer, _) =>
            offer.Width is >= 23 and <= 29 ? [new(owner, (22, 20), "B")] : [], (_, _) => { });
        var group = Group(new SplitLayout(LayoutOrientation.Horizontal), a, b);
        var plan = Plan(group, (100, 30));
        Assert.InRange(plan.RegionA.Width, 72, 76);
        Assert.Equal("Compact", plan.Children[0].Proposition.Presentation);
        Assert.Equal(plan.Divider, Plan(group, (100, 30)).Divider);
    }

    [Fact]
    public void ArrangesTheExactAcceptedChildWithMarginsAndAlignment()
    {
        LayoutProposition? arranged = null;
        (float, float) location = default;
        var a = new LayoutParticipant((owner, _, _) => [new(owner, (20, 12), "A")],
            (plan, at) => (arranged, location) = (plan, at));
        var group = new LayoutGroup(new SplitLayout(LayoutOrientation.Horizontal, .5f, 10),
            [new(a, new(4, 2, 6, 4), LayoutAlignment.Center, LayoutAlignment.End), new(Flexible())]);
        var plan = Plan(group, (210, 40));
        Assert.Equal(100, plan.RegionA.Width);
        Assert.Equal(100, plan.Divider.X);
        Assert.Equal((20f, 12f), plan.Children[0].Proposition.Size);
        group.Arrange(plan, (3, 5));
        Assert.Same(plan.Children[0].Proposition, arranged);
        Assert.Equal((77f, 18f), location);
    }

    [Fact]
    public void InfeasibleExplorationIsBoundedAndPlansRemainIndependentAndNestable()
    {
        int attempts = 0;
        var impossible = new LayoutParticipant((_, _, _) => { attempts++; return []; }, (_, _) => { });
        Assert.Empty(Group(new SplitLayout(LayoutOrientation.Horizontal), impossible, Flexible()).Suggest((250, 100)));
        Assert.InRange(attempts, 2, 59);

        var leaf = Flexible();
        var inner = Group(new SplitLayout(LayoutOrientation.Vertical, .75f), leaf, Flexible());
        var outer = Group(new SplitLayout(LayoutOrientation.Horizontal), inner, Flexible());
        var first = Plan(outer, (200, 100));
        var second = Plan(outer, (100, 40));
        Assert.Equal(100, first.Divider.X);
        Assert.Equal(50, second.Divider.X);
        Assert.Equal(75, Assert.IsType<SplitLayoutProposition>(first.Children[0].Proposition).Divider.Y);
        outer.Arrange(first, (11, 22));
        leaf.Invalidate();
        Assert.False(first.IsCurrent);
        Assert.False(second.IsCurrent);
    }

    [Fact]
    public void ValidatesConfigurationAndRequiresTwoChildren()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SplitLayout(LayoutOrientation.Either));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SplitLayout(LayoutOrientation.Horizontal, float.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SplitLayout(LayoutOrientation.Horizontal, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SplitLayout(LayoutOrientation.Horizontal, 1.01f));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SplitLayout(LayoutOrientation.Horizontal, .5f, float.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SplitLayout(LayoutOrientation.Vertical, .5f, -1));
        var strategy = new SplitLayout(LayoutOrientation.Vertical);
        Assert.Throws<ArgumentException>(() => strategy.Compose(Flexible(), [], (10, 10), LayoutOrientation.Either));
        Assert.Empty(Group(strategy, Flexible(), Flexible()).Suggest((10, 10), LayoutOrientation.Horizontal));
    }

    private static LayoutParticipant Flexible() =>
        new((owner, offer, _) => [new(owner, offer, "Flexible")], (_, _) => { });

    private static LayoutParticipant Minimum(float minimum) =>
        new((owner, offer, _) => offer.Width >= minimum ? [new(owner, (minimum, offer.Height), "Minimum")] : [],
            (_, _) => { });

    private static LayoutGroup Group(SplitLayout strategy, ILayoutParticipant a, ILayoutParticipant b) =>
        new(strategy, [new(a), new(b)]);

    private static SplitLayoutProposition Plan(LayoutGroup group, (float Width, float Height) offer) =>
        Assert.IsType<SplitLayoutProposition>(Assert.Single(group.Suggest(offer)));
}
