using Xunit;

namespace CrystalLayout.Tests;

public class ParticipantTests
{
    [Theory]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void RejectsInvalidDimensions(float value)
    {
        var leaf = new TestLeaf("Leaf", (2, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => leaf.Participant.Suggest((value, 2)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LayoutProposition(leaf.Participant, (2, value), "Invalid"));
        Assert.Throws<ArgumentOutOfRangeException>(() => new StripLayout(value));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LayoutGroup(new StripLayout(),
            [new LayoutChild(leaf.Participant, new LayoutMargins(0, 0, value, 0))]));
    }

    [Fact]
    public void DelegateFiltersInfeasibleCandidatesAndKeepsEqualSizeIdentities()
    {
        var participant = new LayoutParticipant(
            (owner, _, _) =>
            [
                new(owner, (5, 5), "oversize"),
                new(owner, (1, 1), "horizontal", LayoutOrientation.Horizontal),
                new(owner, (1, 1), "vertical", LayoutOrientation.Vertical),
                new(owner, (1, 1), "neutral"),
                new(owner, (0, 0), "empty")
            ], (_, _) => { });

        Assert.Equal(["horizontal", "vertical", "neutral", "empty"], Names(LayoutOrientation.Either));
        Assert.Equal(["horizontal", "neutral", "empty"], Names(LayoutOrientation.Horizontal));
        Assert.Equal(["vertical", "neutral", "empty"], Names(LayoutOrientation.Vertical));
        Assert.Throws<ArgumentOutOfRangeException>(() => participant.Suggest((1, 1), (LayoutOrientation)10));

        string[] Names(LayoutOrientation orientation) =>
            participant.Suggest((1, 1), orientation).Select(p => p.Presentation).ToArray();
    }

    [Fact]
    public void ArrangeChecksOwnerRevisionAndCoordinates()
    {
        var leaf = new TestLeaf("Leaf", (2.25f, 3.5f));
        var other = new TestLeaf("Other", (2.25f, 3.5f));
        var plan = Assert.Single(leaf.Participant.Suggest((5, 5)));
        Assert.Throws<ArgumentException>(() => other.Participant.Arrange(plan, (0, 0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => leaf.Participant.Arrange(plan, (float.NaN, 0)));

        new LayoutPlacement(plan, (-5.5f, 12.25f)).Arrange();
        Assert.Equal((-5.5f, 12.25f), leaf.LastLocation);
        Assert.Same(plan, leaf.LastProposition);
        Assert.Equal(1, leaf.Suggestions);
        leaf.Participant.Invalidate();
        Assert.Throws<InvalidOperationException>(() => leaf.Participant.Arrange(plan, (0, 0)));

        var huge = new TestLeaf("Huge", (float.MaxValue, 1));
        var hugePlan = Assert.Single(huge.Participant.Suggest((float.MaxValue, 1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => huge.Participant.Arrange(hugePlan, (float.MaxValue, 0)));
        Assert.Equal((double)float.MaxValue * 2, new LayoutProposition(huge.Participant, (float.MaxValue, 2), "").Area);
    }

    [Fact]
    public void PropositionsSnapshotChildrenAndValidateLocalEnvelope()
    {
        var leaf = new TestLeaf("Leaf", (2, 3));
        var child = Assert.Single(leaf.Participant.Suggest((2, 3)));
        var parent = new LayoutGroup(new StripLayout(), []);
        LayoutSlot[] source = [new(child, (1, 1))];
        var plan = new LayoutProposition(parent, (3, 4), "Custom", children: source);
        source[0] = new(child, (0, 0));

        Assert.Equal((1f, 1f), Assert.Single(plan.Children).Offset);
        Assert.Throws<NotSupportedException>(() => ((IList<LayoutSlot>)plan.Children)[0] = source[0]);
        Assert.Throws<ArgumentException>(() => new LayoutProposition(parent, (2, 3), "Outside",
            children: [new(child, (1, 0))]));
        Assert.Throws<ArgumentException>(() => new LayoutProposition(parent, (2, 3), "Negative",
            children: [new(child, (-1, 0))]));
    }

    [Fact]
    public void AGroupCanUseAnExternalStrategyAndFiltersItsOutput()
    {
        var strategy = new CustomStrategy();
        var leaf = new TestLeaf("Leaf", (5, 1));
        LayoutChild[] original = [new(leaf.Participant)];
        var group = new LayoutGroup(strategy, original);
        original[0] = new(new TestLeaf("Other", (1, 1)).Participant);

        var plan = Assert.Single(group.Suggest((5, 2), LayoutOrientation.Vertical));
        Assert.Equal("External plan", plan.Presentation);
        Assert.Same(leaf.Participant, plan.Children[0].Proposition.Participant);
        new LayoutPlacement(plan, (7, 8)).Arrange();
        Assert.Equal((7f, 9f), leaf.LastLocation);
        Assert.Equal(1, leaf.Suggestions);
    }

    private sealed class CustomStrategy : ILayoutStrategy
    {
        public IEnumerable<LayoutProposition> Compose(ILayoutParticipant owner, IReadOnlyList<LayoutChild> children,
            (float Width, float Height) available, LayoutOrientation orientation)
        {
            yield return new(owner, (1, 1), "Wrong direction", LayoutOrientation.Horizontal);
            yield return new(owner, (available.Width + 1, available.Height), "Too wide", orientation);
            var leaf = children[0].Participant.Suggest(available).Single();
            yield return new(owner, (5, 2), "External plan", orientation, [new(leaf, (0, 1))]);
        }
    }
}

internal sealed class TestLeaf
{
    private readonly string name;
    private readonly (float Width, float Height)[] sizes;
    public TestLeaf(string name, params (float Width, float Height)[] sizes)
    {
        this.name = name;
        this.sizes = sizes;
        Participant = new LayoutParticipant(Suggest, Arrange);
    }

    public LayoutParticipant Participant { get; }
    public int Suggestions { get; private set; }
    public int Arrangements { get; private set; }
    public (float X, float Y) LastLocation { get; private set; }
    public LayoutProposition? LastProposition { get; private set; }
    public LayoutOrientation LastOrientation { get; private set; }

    private IEnumerable<LayoutProposition> Suggest(LayoutParticipant self, (float Width, float Height) offer,
        LayoutOrientation orientation)
    {
        Suggestions++;
        LastOrientation = orientation;
        for (int i = 0; i < sizes.Length; i++) yield return new(self, sizes[i], $"{name} {i}");
    }

    private void Arrange(LayoutProposition plan, (float X, float Y) location)
    {
        Arrangements++;
        LastProposition = plan;
        LastLocation = location;
    }
}
