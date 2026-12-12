using Xunit;

namespace CrystalLayout.Tests;

public sealed class LayoutOfferTests
{
    [Theory]
    [InlineData(180f, 60f, 180f, 60f)]
    [InlineData(180f, null, 180f, 30f)]
    [InlineData(null, 60f, 90f, 60f)]
    [InlineData(null, null, 90f, 30f)]
    [InlineData(0f, null, 0f, 30f)]
    public void DelegatesReceiveTheActualOffer(float? width, float? height, float expectedWidth, float expectedHeight)
    {
        var participant = new LayoutOfferParticipant((owner, offer, orientation) =>
            [new(owner, (offer.Width ?? 90, offer.Height ?? 30), "Measured", orientation)]);
        var plan = Assert.Single(participant.SuggestOffer(new(width, height), LayoutOrientation.Horizontal));
        Assert.Equal((expectedWidth, expectedHeight), plan.Size);
        Assert.Same(participant, plan.Participant);
        Assert.Equal(LayoutOrientation.Horizontal, plan.Orientation);
    }

    [Fact]
    public void FiniteEntryPointAndCapabilityDiscoveryRemainIndependent()
    {
        ILayoutParticipant bounded = new LayoutParticipant((owner, offer, _) => [new(owner, offer, "Bounded")], (_, _) => { });
        Assert.False(bounded is ILayoutOfferParticipant);
        Assert.Equal((20f, 10f), Assert.Single(bounded.Suggest((20, 10))).Size);

        ILayoutParticipant partial = new LayoutOfferParticipant((owner, offer, _) =>
            offer.Width is float width ? [new(owner, (width, 12), "Fixed")] : []);
        Assert.Single(partial.Suggest((20, 12)));
        Assert.Empty(partial.Suggest((20, 11)));
        Assert.Empty(Assert.IsAssignableFrom<ILayoutOfferParticipant>(partial).SuggestOffer(new(null, 20)));
        Assert.Throws<ArgumentOutOfRangeException>(() => partial.Suggest((1, float.PositiveInfinity)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LayoutOffer(float.NaN, null));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LayoutOffer(null, -1));
    }

    [Fact]
    public void PlacementKeepsOwnershipAndDetectsRecursiveExpiry()
    {
        LayoutProposition? arranged = null;
        (float, float) location = default;
        var child = new LayoutOfferParticipant((owner, _, _) => [new(owner, (10, 10), "Child")],
            (plan, at) => (arranged, location) = (plan, at));
        var childPlan = Assert.Single(child.SuggestOffer(default));
        var parent = new LayoutOfferParticipant((owner, _, _) =>
            [new(owner, (11, 12), "Parent", children: [new(childPlan, (1, 2))])],
            (plan, at) => new LayoutPlacement(plan.Children[0].Proposition, (at.X + 1, at.Y + 2)).Arrange());
        var plan = Assert.Single(parent.SuggestOffer(default));
        new LayoutPlacement(plan, (-5, 4)).Arrange();
        Assert.Same(childPlan, arranged);
        Assert.Equal((-4f, 6f), location);
        Assert.Throws<ArgumentException>(() => child.Arrange(plan, default));
        child.Invalidate();
        Assert.False(plan.IsCurrent);
        Assert.Throws<InvalidOperationException>(() => parent.Arrange(plan, default));
        Assert.Throws<InvalidOperationException>(() => parent.SuggestOffer(default).ToArray());
    }

    [Fact]
    public void FiltersIncompatibleGeometryAndOrientationButRejectsWrongOwners()
    {
        var candidate = new LayoutOfferParticipant((owner, _, _) => [new(owner, (20, 30), "A", LayoutOrientation.Vertical)]);
        Assert.Empty(candidate.SuggestOffer(new(19, null)));
        Assert.Empty(candidate.SuggestOffer(new(null, 29)));
        Assert.Empty(candidate.SuggestOffer(default, LayoutOrientation.Horizontal));
        var wrongOwner = new LayoutOfferParticipant((_, _, _) => candidate.SuggestOffer(default));
        Assert.Throws<ArgumentException>(() => wrongOwner.SuggestOffer(default).ToArray());
        Assert.Throws<ArgumentOutOfRangeException>(() => candidate.SuggestOffer(default, (LayoutOrientation)50));
    }
}
