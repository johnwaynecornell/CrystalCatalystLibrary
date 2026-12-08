using CrystalCatalystLibrary.net;
using CrystalLayout;
using CrystalSkia.net;
using CrystalToolBarDemo;
using SkiaSharp;
using Xunit;

namespace CrystalCatalystLibrary.Tests;

public class CrystalToolBarDemoTests
{
    [Fact]
    public void PanelSessionExercisesCommandsAndRendersAcrossLayoutChanges()
    {
        using var panel = new ToolBarDemoPanel();
        int frames = 0, requests = 0;
        using var session = new CrystalPanelSession(panel, false, new()
        {
            Margins = new(17, 21, 13, 15),
            Background = SKColors.Transparent,
            SelectProposition = plans => plans.FirstOrDefault(plan => plan.Orientation == LayoutOrientation.Vertical)
        }, () => requests++, frame =>
        {
            Assert.True(frame.Width > 0 && frame.Height > 0);
            Assert.Contains(frame.Pixels, pixel => pixel != SKColors.Transparent);
            frames++;
        });

        session.Resize(810, 430);
        session.Draw();
        var initial = Assert.IsType<LayoutProposition>(session.Accepted);
        Assert.Contains("2 selected", panel.Status);

        session.FocusRoot();
        Assert.Equal("Change layout", FocusedText());
        session.KeyDown(KeyCode.Tab);
        Assert.Equal("Change colors", FocusedText());
        session.Draw();
        int beforeColors = requests;
        session.KeyDown(KeyCode.Space);
        session.KeyUp(KeyCode.Space);
        session.Draw();
        Assert.Same(initial, session.Accepted);
        Assert.Equal(beforeColors + 1, requests);
        Assert.Equal("Change colors", FocusedText());

        Click(1, 0, 0);
        Assert.Contains("1 selected", panel.Status);
        Click(1, 2);
        Assert.Contains("0 selected", panel.Status);
        Click(1, 3);
        Assert.Contains("Idle", panel.Status);
        Click(1, 1);
        Assert.Contains("2 selected", panel.Status);
        Click(1, 3);
        Assert.Contains("Running (simulated)", panel.Status);
        Click(1, 4);
        Assert.Contains("Idle", panel.Status);

        Click(0, 2);
        Assert.Equal(6, Commands().Proposition.Children.Count);
        Click(1, 5);
        Assert.Contains("sample test categories", panel.Status);
        Click(0, 2);
        Assert.Equal(5, Commands().Proposition.Children.Count);

        Click(0, 0);
        Assert.Contains("Horizontal strip", panel.Status);
        int wideFrames = frames;
        session.Resize(355, 430);
        session.Draw();
        Assert.True(frames > wideFrames);
        Assert.NotNull(session.Accepted);
        Assert.Equal(LayoutOrientation.Horizontal, Commands().Proposition.Orientation);
        Click(0, 0);
        Assert.Contains("Vertical strip", panel.Status);
        Assert.Equal(LayoutOrientation.Vertical, Commands().Proposition.Orientation);
        Assert.Contains("2 selected", panel.Status);

        string? FocusedText() => (panel.Host.FocusedLeaf as CrystalButton)?.Text?.Text;

        LayoutPlacement Root() => new(Assert.IsType<LayoutProposition>(session.Accepted),
            (panel.Host.Bounds.X, panel.Host.Bounds.Y));

        LayoutPlacement Commands() => Toolbar(1);

        LayoutPlacement Toolbar(int index) => Child(Child(Child(Root(), 0), index), 0);

        void Click(int toolbar, int button, int? nestedButton = null)
        {
            var location = Child(Toolbar(toolbar), button);
            if (nestedButton is int nested) location = Child(Child(location, 0), nested);
            int x = (int)(location.Location.X + location.Proposition.Size.Width / 2);
            int y = (int)(location.Location.Y + location.Proposition.Size.Height / 2);
            session.PointerMove(x, y);
            session.PointerDown(x, y, CrystalMouseButton.Left);
            session.PointerUp(x, y, CrystalMouseButton.Left);
            session.Draw();
        }

        static LayoutPlacement Child(LayoutPlacement placement, int index)
        {
            var child = placement.Proposition.Children[index];
            return new(child.Proposition,
                (placement.Location.X + child.Offset.X, placement.Location.Y + child.Offset.Y));
        }
    }
}
