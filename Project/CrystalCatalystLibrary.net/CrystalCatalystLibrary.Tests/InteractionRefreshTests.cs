using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalSkia.net;
using SkiaSharp;
using Xunit;

namespace CrystalCatalystLibrary.Tests;

public class InteractionRefreshTests
{
    [Fact]
    public void StationaryRefreshRepairsHoverAndClearsMovedOrIneligibleTargets()
    {
        var input = new CrystalInteraction();
        using var button = new CrystalButton { Bounds = new RectangleF(20, 30, 40, 50) };
        int activations = 0;
        button.Activated += _ => activations++;
        input.Add(button);
        input.PointerMove(25, 35);
        Assert.True(button.IsHovered);
        button.Enabled = false;
        button.Enabled = true;
        Assert.False(button.IsHovered);
        input.Refresh();
        Assert.True(button.IsHovered);

        input.PointerDown(25, 35, CrystalMouseButton.Left);
        button.Bounds = new RectangleF(21, 31, 40, 50);
        input.Refresh();
        Assert.True(button.IsHovered);
        Assert.False(button.IsPressed);
        input.PointerUp(25, 35, CrystalMouseButton.Left);
        Assert.Equal(0, activations);
        button.Bounds = new RectangleF(60, 30, 40, 50);
        input.Refresh();
        Assert.False(button.IsHovered);
        button.Bounds = new RectangleF(20, 30, 40, 50);
        input.Refresh();
        Assert.True(button.IsHovered);

        button.Enabled = false;
        input.Refresh();
        Assert.False(button.IsFocused || button.IsHovered);
        Assert.Null(input.Focused);
        button.Enabled = true;
        input.Refresh();
        Assert.True(button.IsHovered);
        input.PointerLeave();
        input.Refresh();
        Assert.False(button.IsHovered);

        input.PointerDown(25, 35, CrystalMouseButton.Left);
        button.Padding = new SizeF(20, 10);
        input.Refresh();
        Assert.Null(input.Focused);
        Assert.False(button.IsPressed || button.IsHovered);
        input.PointerUp(25, 35, CrystalMouseButton.Left);
        Assert.Equal(0, activations);

        button.Bounds = new RectangleF(20, 30, 40, 50);
        input.PointerDown(25, 35, CrystalMouseButton.Left);
        button.Dispose();
        input.Refresh();
        Assert.Null(input.Focused);
        Assert.False(button.IsPressed || button.IsHovered);
    }

    [Fact]
    public void NestedRoutersUseLocalOriginsAndPropagateExitCancellationAndFocusLoss()
    {
        var target = new Target { Bounds = new RectangleF(6, 7, 20, 20) };
        var deeper = new Composite(target) { Bounds = new RectangleF(10, 12, 40, 40) };
        var outer = new Composite(deeper) { Bounds = new RectangleF(80, 90, 60, 60) };
        var router = new CrystalInteraction();
        router.Add(outer);
        router.PointerMove(100, 114);
        Assert.Equal(new PointF(4, 5), target.Hover);
        router.PointerDown(100, 114, CrystalMouseButton.Left);
        Assert.Equal(new PointF(4, 5), target.Down);
        Assert.True(target.Focused);
        router.PointerMove(200, 220, insideSurface: false);
        Assert.Null(target.Hover);
        Assert.Equal(new PointF(104, 111), target.Move);
        router.Refresh();
        Assert.Null(target.Hover);
        router.CancelCapture();
        Assert.Equal(1, target.Cancellations);
        router.PointerUp(100, 114, CrystalMouseButton.Left);
        Assert.Equal(0, target.Releases);
        router.PointerDown(100, 114, CrystalMouseButton.Left);
        router.SetFocus(null);
        Assert.Equal(2, target.Cancellations);
        Assert.False(target.Focused);
        router.PointerLeave();
        router.Refresh();
        Assert.Null(target.Hover);
        Assert.True(router.Remove(outer));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PopupReleasesOldContentAndGatesDisabledInput(bool routed)
    {
        var first = new Target { Bounds = new RectangleF(0, 0, 100, 50) };
        var second = new Target { Bounds = first.Bounds };
        var popup = new CrystalPopupHost();
        var area = new RectangleF(25, 30, 300, 200);
        popup.Show(first, area);
        var input = new CrystalInteraction();
        input.Add(popup);
        var point = new PointF(popup.Bounds.X + 8, popup.Bounds.Y + 9);

        Down();
        Assert.True(first.Focused);
        Assert.Equal(new PointF(8, 9), first.Hover);
        popup.Show(second, area);
        Assert.False(first.Focused);
        Assert.Null(first.Hover);
        Assert.Equal(1, first.Cancellations);
        Up();
        Assert.Equal(0, second.Releases);
        Down();
        if (routed) input.KeyUp(KeyCode.Space); else popup.KeyUp(KeyCode.Space);
        Assert.Equal(1, second.KeyReleases);
        second.Enabled = false;
        popup.RefreshInteraction();
        if (routed) input.Refresh();
        Assert.Null(second.Hover);
        Assert.False(second.Focused);
        Up();
        Down();
        if (routed) input.KeyUp(KeyCode.Space); else popup.KeyUp(KeyCode.Space);
        Assert.Equal(1, second.KeyReleases);
        Assert.Equal(0, second.Releases);
        Assert.Equal(1, second.Cancellations);

        second.Enabled = true;
        Down();
        if (routed) input.SetFocus(null); else popup.SetFocus(false);
        Assert.Null(second.Hover);
        Assert.False(second.Focused);
        Assert.Equal(2, second.Cancellations);
        Down();
        popup.Accept("kept");
        Assert.Equal("kept", popup.Result?.ResultText);
        Assert.Null(second.Hover);
        Assert.False(second.Focused);
        Assert.Equal(3, second.Cancellations);

        popup.Show(second, area);
        Down();
        popup.Cancel();
        Assert.Equal(PopupResultType.Cancelled, popup.Result?.Type);
        popup.Show(second, area);
        Down();
        popup.Close();
        Assert.Equal(PopupResultType.Closed, popup.Result?.Type);
        Assert.Equal(5, second.Cancellations);
        Assert.Null(second.Hover);
        Assert.False(second.Focused);

        void Down()
        {
            if (routed) input.PointerDown(point.X, point.Y, CrystalMouseButton.Left);
            else popup.PointerDown(point, CrystalMouseButton.Left);
        }

        void Up()
        {
            if (routed) input.PointerUp(point.X, point.Y, CrystalMouseButton.Left);
            else popup.PointerUp(point, CrystalMouseButton.Left);
        }
    }

    private sealed class Target : ICrystalSkia, ICrystalInteractionTarget
    {
        public RectangleF Bounds { get; set; }
        public bool Enabled { get; set; } = true;
        public bool AcceptsInput => Enabled;
        public bool Focused { get; private set; }
        public PointF? Hover { get; private set; }
        public PointF? Down { get; private set; }
        public PointF? Move { get; private set; }
        public int Cancellations { get; private set; }
        public int Releases { get; private set; }
        public int KeyReleases { get; private set; }
        public void UpdatePointerOver(PointF? position) => Hover = position;
        public void CancelPointerCapture() => Cancellations++;
        public void SetFocus(bool focused) => Focused = focused;
        public void PointerDown(PointF position, CrystalMouseButton button) => Down = position;
        public void PointerMove(PointF position) => Move = position;
        public void PointerUp(PointF position, CrystalMouseButton button) => Releases++;
        public void KeyUp(KeyCode key) => KeyReleases++;
        public void KeyDown(KeyCode key, bool shift, bool control) { }
        public void TextInput(string text) { }
        public void OnIdle(double timeSeconds) { }
        public void OnDraw(SKCanvas canvas) { }
    }

    private sealed class Composite : ICrystalInteractionTarget
    {
        private readonly CrystalInteraction children = new();
        public Composite(ICrystal child) => children.Add(child);
        public RectangleF Bounds { get; set; }
        public void UpdatePointerOver(PointF? position) => children.Refresh(position);
        public void CancelPointerCapture() => children.CancelCapture();
        public void SetFocus(bool focused)
        {
            if (focused) return;
            children.SetFocus(null);
            children.PointerLeave();
        }
        public void PointerDown(PointF p, CrystalMouseButton button) => children.PointerDown(p.X, p.Y, button);
        public void PointerMove(PointF p) => children.PointerMove(p.X, p.Y, Inside(p));
        public void PointerUp(PointF p, CrystalMouseButton button) => children.PointerUp(p.X, p.Y, button, Inside(p));
        private bool Inside(PointF p) => new RectangleF(0, 0, Bounds.Width, Bounds.Height).Contains(p);
        public void KeyDown(KeyCode key, bool shift, bool control) => children.KeyDown(key, shift, control);
        public void KeyUp(KeyCode key) => children.KeyUp(key);
        public void TextInput(string text) => children.TextInput(text);
        public void OnIdle(double timeSeconds) => children.OnIdle(timeSeconds);
    }
}
