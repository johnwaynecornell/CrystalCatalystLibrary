using Xunit;

namespace CrystalLayout.Tests;

public sealed class LinearCollectionLayoutTests
{
    [Fact]
    public void VerticalCollectionPreservesExactPropositionsInsideFullWidthAllocations()
    {
        LayoutProposition? committed = null;
        (float X, float Y) committedAt = default;
        var image = LayoutFulfillment.AspectRatio(6, (plan, at) => (committed, committedAt) = (plan, at));
        var label = new LayoutOfferParticipant((owner, offer, orientation) =>
        {
            Assert.Null(offer.Height);
            Assert.Equal(LayoutOrientation.Horizontal, orientation);
            return [new(owner, (65, 20), "Compact", orientation)];
        });
        var collection = new LinearCollectionLayout(LayoutOrientation.Vertical, spacing: 4);
        var arranged = collection.Arrange([
            new(LayoutFulfillment.FixedHeight(32)),
            new(image, new(3, 5, 3, 7)),
            new(label, new(8, 2, 4, 3), LayoutAlignment.End, Orientation: LayoutOrientation.Horizontal)
        ], 186);

        Assert.Equal((186f, 107f), arranged.ContentSize);
        Assert.Equal(new CollectionBounds(0, 0, 186, 32), arranged[0].Bounds);
        Assert.Equal(new CollectionBounds(0, 36, 186, 78), arranged[1].Bounds);
        Assert.Equal((180f, 30f), arranged[1].Proposition!.Size);
        Assert.Equal(new CollectionBounds(0, 82, 186, 107), arranged[2].Bounds);
        Assert.Equal((117f, 84f), arranged[2].Accepted!.Value.Location);
        Assert.Equal(LayoutOrientation.Horizontal, arranged[2].Proposition!.Orientation);
        Assert.Equal(CollectionFulfillment.Fulfilled, arranged[2].Fulfillment);
        arranged[1].Accepted!.Value.Arrange();
        Assert.Same(arranged[1].Proposition, committed);
        Assert.Equal((3f, 41f), committedAt);
        Assert.True(arranged.IsCurrent);
    }

    [Fact]
    public void HorizontalCollectionUsesHeightAndCrossAlignment()
    {
        var collection = new LinearCollectionLayout(LayoutOrientation.Horizontal, spacing: 3);
        var arranged = collection.Arrange([
            new(LayoutFulfillment.FixedWidth(20), new(2, 3, 4, 7)),
            new(LayoutFulfillment.FixedSize((30, 16)), CrossAlignment: LayoutAlignment.Center),
            new(LayoutFulfillment.AspectRatio(2))
        ], 60);
        Assert.Equal((182f, 60f), arranged.ContentSize);
        Assert.Equal(new CollectionBounds(0, 0, 26, 60), arranged[0].Bounds);
        Assert.Equal((20f, 50f), arranged[0].Proposition!.Size);
        Assert.Equal((29f, 22f), arranged[1].Accepted!.Value.Location);
        Assert.Equal((120f, 60f), arranged[2].Proposition!.Size);
        Assert.Equal(2, arranged.FindItem((70, 5))!.Index);
        Assert.Equal(new[] { 0, 1 }, arranged.Intersecting(new(24, 10, 30, 15)).Select(p => p.Index));
        Assert.Null(arranged.FindItem((26, 2)));
    }

    [Fact]
    public void FailuresRetainIdentityAndExplicitFallbackWithoutFabricatingPropositions()
    {
        var minimum = LayoutFulfillment.FixedSize((30, 10));
        var bounded = new LayoutParticipant((owner, offer, _) => [new(owner, offer, "Bounded")], (_, _) => { });
        var collection = new LinearCollectionLayout(LayoutOrientation.Vertical, spacing: 2, unfulfilledExtent: 5);
        var arranged = collection.Arrange([
            new(bounded), new(minimum), new(LayoutFulfillment.FixedHeight(1), new(15, 0, 15, 0)),
            new(LayoutFulfillment.FixedHeight(8))
        ], 20);

        Assert.Equal((20f, 29f), arranged.ContentSize);
        Assert.Equal(CollectionFulfillment.UnsupportedOffer, arranged[0].Fulfillment);
        Assert.Equal(CollectionFulfillment.NoFeasibleProposition, arranged[1].Fulfillment);
        Assert.Equal(CollectionFulfillment.InsufficientCrossExtent, arranged[2].Fulfillment);
        Assert.All(arranged.Take(3), item => Assert.Null(item.Accepted));
        Assert.Same(minimum, arranged[1].Child.Participant);
        Assert.Same(arranged[1], arranged.FindItem((2, 7)));
        Assert.Equal(new[] { 0, 1, 2 }, arranged.Intersecting(new(0, 0, 2, 19)).Select(p => p.Index));
        Assert.True(arranged.IsCurrent);
        minimum.Invalidate();
        Assert.False(arranged.IsCurrent);
    }

    [Fact]
    public void SnapshotKeepsItsOrderAndWidthAndTracksRecursivePropositionValidity()
    {
        var leaf = LayoutFulfillment.FixedSize((10, 10));
        var inner = Assert.Single(leaf.SuggestOffer(default));
        var outer = new LayoutOfferParticipant((owner, _, _) => [new(owner, (10, 10), "Composition",
            children: [new(inner, default)])]);
        var aspect = LayoutFulfillment.AspectRatio(2);
        LayoutChild[] children = [new(outer), new(aspect)];
        var strategy = new LinearCollectionLayout(LayoutOrientation.Vertical);
        var first = strategy.Arrange(children, 40);
        Array.Reverse(children);
        var second = strategy.Arrange(children, 60);

        Assert.Same(outer, first[0].Child.Participant);
        Assert.Same(aspect, second[0].Child.Participant);
        Assert.Equal((40f, 30f), first.ContentSize);
        Assert.Equal((60f, 40f), second.ContentSize);
        Assert.True(first.IsCurrent);
        leaf.Invalidate();
        Assert.False(first.IsCurrent);
        Assert.False(second.IsCurrent);
    }

    [Fact]
    public void HalfOpenQueriesExcludeSpacingZeroAreaAndOutsideRegions()
    {
        var strategy = new LinearCollectionLayout(LayoutOrientation.Vertical, spacing: 3);
        var empty = strategy.Arrange([], 20);
        Assert.Equal((20f, 0f), empty.ContentSize);
        Assert.Empty(empty.Intersecting(new(-1, -1, 99, 99)));
        Assert.Null(empty.FindItem((0, 0)));
        var single = strategy.Arrange([new(LayoutFulfillment.FixedHeight(10))], 20);
        Assert.Equal((20f, 10f), single.ContentSize);

        var plan = strategy.Arrange([
            new(LayoutFulfillment.FixedHeight(10)), new(LayoutFulfillment.FixedWidth(7)),
            new(LayoutFulfillment.FixedHeight(10))
        ], 20);
        Assert.Equal((20f, 26f), plan.ContentSize);
        Assert.Equal(plan[0], plan.FindItem((0, 0)));
        Assert.Null(plan.FindItem((0, 10)));
        Assert.Null(plan.FindItem((0, 13)));
        Assert.Equal(plan[2], plan.FindItem((0, 16)));
        Assert.Null(plan.FindItem((20, 16)));
        Assert.Null(plan.FindItem((0, 26)));
        Assert.Empty(plan.Intersecting(new(1, 10, 20, 16)));
        Assert.Empty(plan.Intersecting(new(20, 0, 22, 29)));
        Assert.Empty(plan.Intersecting(new(3, 3, 3, 15)));
        Assert.Equal(new[] { 0, 2 }, plan.Intersecting(new(-4, 9, 2, 17)).Select(p => p.Index));
        Assert.Empty(strategy.Arrange([new(LayoutFulfillment.FixedHeight(10))], 0)
            .Intersecting(new(-5, -5, 5, 15)));
    }

    [Fact]
    public void LargeVariableCollectionSupportsQueriesWithoutRenegotiation()
    {
        int suggestions = 0;
        var children = Enumerable.Range(0, 20_000).Select(index => new LayoutChild(
            new LayoutOfferParticipant((owner, offer, _) =>
            {
                suggestions++;
                return [new(owner, (offer.Width!.Value, 1 + index % 3), "Row")];
            }))).ToArray();
        var layout = new LinearCollectionLayout(LayoutOrientation.Vertical, spacing: 1).Arrange(children, 50);
        var last = layout[^1];
        Assert.Equal(19_999, last.Index);
        Assert.Same(last, layout.FindItem((2, last.Bounds.Top)));
        Assert.Same(last, Assert.Single(layout.Intersecting(last.Bounds)));
        Assert.Equal(children.Length, suggestions);
    }

    [Fact]
    public void InvalidConfigurationAndContractViolationsAreNotConvertedToFallbacks()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new LinearCollectionLayout(LayoutOrientation.Either));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LinearCollectionLayout(LayoutOrientation.Vertical, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LinearCollectionLayout(LayoutOrientation.Horizontal,
            unfulfilledExtent: float.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CollectionBounds(0, 0, -1, 1));
        var strategy = new LinearCollectionLayout(LayoutOrientation.Vertical);
        Assert.Throws<ArgumentOutOfRangeException>(() => strategy.Arrange([], float.NaN));
        Assert.Throws<OverflowException>(() => strategy.Arrange([
            new(LayoutFulfillment.FixedHeight(float.MaxValue)), new(LayoutFulfillment.FixedHeight(1))
        ], 20));
        var wrongOwner = new LayoutOfferParticipant((_, offer, _) => LayoutFulfillment.FixedHeight(2).SuggestOffer(offer));
        Assert.Throws<ArgumentException>(() => strategy.Arrange([new(wrongOwner)], 20));
        var broken = new LayoutOfferParticipant((_, _, _) => throw new InvalidOperationException("Application defect"));
        Assert.Throws<InvalidOperationException>(() => strategy.Arrange([new(broken)], 20));
    }
}
