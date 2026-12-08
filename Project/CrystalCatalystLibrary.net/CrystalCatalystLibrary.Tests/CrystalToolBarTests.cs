using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using CrystalSkia.net;
using SkiaSharp;
using Xunit;

namespace CrystalCatalystLibrary.Tests;

public class CrystalToolBarTests
{
    [Fact]
    public void RelayoutKeepsElementIdentityAndSupportsStripsAndWrap()
    {
        using var bar = new CrystalToolBar(new StripLayout(2));
        var a = bar.AddSpace(12);
        var b = bar.AddSpace(12);
        var c = bar.AddSpace(12);

        var horizontal = bar.Layout.Suggest((50, 50), LayoutOrientation.Horizontal).First();
        var vertical = bar.Layout.Suggest((50, 50), LayoutOrientation.Vertical).First();
        Assert.Equal((40f, 12f), horizontal.Size);
        Assert.Equal((12f, 40f), vertical.Size);
        Assert.Empty(bar.Layout.Suggest((26, 50), LayoutOrientation.Horizontal));

        int changes = 0;
        bar.Host.LayoutChanged += () => changes++;
        bar.Strategy = new FlowLayout(2, 3);
        Assert.False(horizontal.IsCurrent);
        var wrapped = bar.Layout.Suggest((26, 50), LayoutOrientation.Horizontal).First();
        Assert.Equal((26f, 27f), wrapped.Size);
        Assert.Same(a, bar[0]);
        Assert.Same(b, bar[1]);
        Assert.Same(c, bar[2]);

        Assert.True(bar.Remove(b));
        bar.Insert(0, b);
        Assert.Same(b, bar[0]);
        Assert.False(wrapped.IsCurrent);
        bar.Clear();
        Assert.Equal(4, changes);
        Assert.Equal(0, bar.Count);
        Assert.Equal((0f, 0f), bar.Layout.Suggest((50, 50)).First().Size);
    }

    [Fact]
    public void NestedButtonsStayBorrowedAndRemovalCancelsCapture()
    {
        using var label = new CrystalText("Run", new AnsiSkiaRenderer());
        using var run = new CrystalButton(label);
        using var spareLabel = new CrystalText("Stop", new AnsiSkiaRenderer());
        using var stop = new CrystalButton(spareLabel);
        using var bar = new CrystalToolBar(new StripLayout());
        using var group = new CrystalToolBar(new StripLayout());
        group.Add(run, useSharedStyle: true);
        group.Add(stop);
        bar.Add(group.Host);

        var plan = bar.Layout.Suggest((200, 90), LayoutOrientation.Horizontal).First();
        bar.Layout.Arrange(plan, (13, 17));
        Assert.Equal(new PointF(13, 17), bar.Host.Bounds.Location);
        bar.Host.SetFocus(true);
        Assert.Same(run, bar.Host.FocusedLeaf);
        int activations = 0;
        run.Activated += _ => activations++;
        bar.Host.KeyDown(KeyCode.Space, false, false);
        bar.Host.KeyUp(KeyCode.Space);
        Assert.Equal(1, activations);
        Assert.True(bar.Host.MoveFocus(false));
        Assert.Same(stop, bar.Host.FocusedLeaf);

        int redraws = 0;
        bar.Host.RedrawRequested += () => redraws++;
        group.Style = group.Style with { Background = SKColors.Red };
        bar.Host.Background = SKColors.Black;
        Assert.Equal(2, redraws);
        Assert.Same(plan, bar.Host.Accepted);
        Assert.Equal(SKColors.Red, run.Background);
        Assert.Equal(CrystalButtonStyle.Default.Background, stop.Background);

        var point = new PointF(run.Bounds.X + group.Host.Bounds.X + 1, run.Bounds.Y + group.Host.Bounds.Y + 1);
        bar.Host.PointerDown(point, CrystalMouseButton.Left);
        Assert.True(run.IsPressed);
        Assert.True(group.Remove(run.Layout));
        Assert.False(run.IsPressed);
        bar.Host.PointerUp(point, CrystalMouseButton.Left);
        Assert.Equal(1, activations);
        run.Background = SKColors.Green;
        Assert.Equal(2, redraws);
        group.Insert(0, run);
        bar.Dispose();
        bar.Dispose();
        group.Dispose();
        Assert.NotEmpty(run.Layout.Suggest((150, 80)));
    }
}
