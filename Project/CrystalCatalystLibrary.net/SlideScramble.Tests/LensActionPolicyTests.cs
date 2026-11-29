using Xunit;

namespace SlideScramble.Tests;

public class LensActionPolicyTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void BoardCommandRejectionPreservesPlacementAndGesture(bool accept, bool beginGesture)
    {
        var lens = new PortableLensInteractionController();
        Assert.Null(Window.GetLensActionRejection(lens, "scrambling"));
        Assert.True(lens.BeginPlacement(6, 3, 5, 2));
        if (accept) Assert.True(lens.AcceptPosition());
        if (beginGesture) Assert.True(lens.BeginGesture(PortableLensCell.Circle, true, 10, 20));
        var phase = lens.Phase;

        // These checks run in the handlers shared by keyboard shortcuts and their menu entries.
        foreach (string action in new[] { "scrambling", "resetting the board", "resizing the grid", "opening Grid Setup" })
            Assert.Equal($"Press Esc to close the Portable Lens before {action}",
                Window.GetLensActionRejection(lens, action));

        Assert.Equal(phase, lens.Phase);
        Assert.Equal((5, 2), (lens.AnchorX, lens.AnchorY));
        Assert.Equal(beginGesture, lens.HasPendingGesture);
        if (beginGesture)
            Assert.Equal((10, 20), lens.GesturePointer);
    }

    [Fact]
    public void TransitionDismissalDropsPendingDragAndPreviousClick()
    {
        var lens = new PortableLensInteractionController();
        var clicks = new PortableLensDoubleClickTracker();
        Assert.True(lens.BeginPlacement(6, 3, 5, 2));
        Assert.True(lens.AcceptPosition());
        clicks.BeginPress(20, 30, 100);
        Assert.False(clicks.CompletePress(20, 30, 110));
        clicks.BeginPress(20, 30, 200);
        Assert.True(lens.BeginGesture(PortableLensCell.Circle, false));

        Window.DismissLens(lens, clicks);

        Assert.Equal(PortableLensInteractionPhase.Inactive, lens.Phase);
        Assert.False(lens.HasPendingGesture);
        Assert.Null(lens.CompleteGesture(PortableLensCell.Star));
        Assert.False(clicks.CompletePress(20, 30, 210));
        clicks.BeginPress(20, 30, 300);
        Assert.False(clicks.CompletePress(20, 30, 310));
    }

    [Fact]
    public void BlockedDragConsumesThePressWithoutBreakingStationaryDoubleClick()
    {
        var clicks = new PortableLensDoubleClickTracker();
        clicks.BeginPress(20, 30, 100);
        Assert.False(clicks.CancelMovedPress(20, 31));
        Assert.False(clicks.CompletePress(20, 30, 110));
        clicks.BeginPress(20, 30, 200);
        Assert.True(clicks.CancelMovedPress(20, 50));
        Assert.False(clicks.CancelMovedPress(20, 51));
        Assert.False(clicks.CompletePress(20, 30, 210));

        clicks.BeginPress(20, 30, 300);
        Assert.False(clicks.CompletePress(20, 30, 310));
        clicks.BeginPress(20, 30, 400);
        Assert.True(clicks.CompletePress(20, 30, 410));
    }
}
