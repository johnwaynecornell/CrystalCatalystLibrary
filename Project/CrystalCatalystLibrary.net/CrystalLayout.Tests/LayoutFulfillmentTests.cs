using Xunit;

namespace CrystalLayout.Tests;

public sealed class LayoutFulfillmentTests
{
    [Theory]
    [InlineData(180f, null, 180f, 30f)]
    [InlineData(null, 30f, 180f, 30f)]
    [InlineData(200f, 25f, 150f, 25f)]
    [InlineData(120f, 25f, 120f, 20f)]
    [InlineData(0f, 25f, 0f, 0f)]
    [InlineData(null, 0f, 0f, 0f)]
    public void AspectRatioFillsTheLimitingDimension(float? width, float? height, float expectedWidth, float expectedHeight)
    {
        var shape = LayoutFulfillment.AspectRatio(6);
        var plan = Assert.Single(shape.SuggestOffer(new(width, height), LayoutOrientation.Vertical));
        Assert.Equal((expectedWidth, expectedHeight), plan.Size);
        Assert.Same(shape, plan.Participant);
        Assert.Equal(LayoutOrientation.Either, plan.Orientation);
    }

    [Fact]
    public void AspectRatioRejectsMissingOrUnrepresentableScale()
    {
        Assert.Empty(LayoutFulfillment.AspectRatio(6).SuggestOffer(default));
        Assert.Empty(LayoutFulfillment.AspectRatio(double.MaxValue).SuggestOffer(new(null, 2)));
        Assert.Empty(LayoutFulfillment.AspectRatio(double.Epsilon).SuggestOffer(new(2, null)));
        Assert.Empty(LayoutFulfillment.AspectRatio(.5).SuggestOffer(new(null, float.Epsilon)));
        Assert.Equal((float.MaxValue, float.MaxValue),
            Assert.Single(LayoutFulfillment.AspectRatio(1).Suggest((float.MaxValue, float.MaxValue))).Size);
        Assert.Throws<ArgumentOutOfRangeException>(() => LayoutFulfillment.AspectRatio(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => LayoutFulfillment.AspectRatio(double.NaN));
    }

    [Fact]
    public void FixedPoliciesRespectBoundsAndRequireEnoughInformation()
    {
        var row = LayoutFulfillment.FixedHeight(32);
        var column = LayoutFulfillment.FixedWidth(50);
        var tile = LayoutFulfillment.FixedSize((50, 32));
        Assert.Equal((90f, 32f), Assert.Single(row.SuggestOffer(new(90, null))).Size);
        Assert.Equal((50f, 90f), Assert.Single(column.SuggestOffer(new(null, 90))).Size);
        Assert.Equal((50f, 32f), Assert.Single(tile.SuggestOffer(default)).Size);
        Assert.Equal((0f, 32f), Assert.Single(row.SuggestOffer(new(0, null))).Size);
        Assert.Empty(row.Suggest((90, 31)));
        Assert.Empty(column.Suggest((49, 90)));
        Assert.Empty(row.SuggestOffer(new(null, 90)));
        Assert.Empty(column.SuggestOffer(new(90, null)));
        Assert.Empty(tile.SuggestOffer(new(49, null)));
        Assert.Throws<ArgumentOutOfRangeException>(() => LayoutFulfillment.FixedHeight(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => LayoutFulfillment.FixedWidth(float.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => LayoutFulfillment.FixedSize((0, float.NaN)));
    }
}
