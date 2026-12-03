using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using CrystalSkia.net;
using SkiaSharp;
using Xunit;

namespace CrystalCatalystLibrary.Tests;

public sealed class CrystalLayoutHostTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PaddingAndRelocationRetainLocalPlanInsideExistingStrategies(bool flow)
    {
        var leaf = new Probe();
        var group = new LayoutGroup(new StripLayout(), [new(leaf.Layout)]);
        using var host = new CrystalLayoutHost(group) { Padding = new SizeF(3, 4) };
        ILayoutStrategy strategy = flow ? new FlowLayout() : new StripLayout();
        var root = new LayoutGroup(strategy, [new(host.Layout)]);
        Assert.Empty(host.Layout.Suggest((25, 28), LayoutOrientation.Horizontal));
        var plan = root.Suggest((40, 50), LayoutOrientation.Horizontal).First();
        LayoutProposition? child = plan.Children[0].Proposition.Children[0].Proposition;
        Assert.Equal((26f, 28f), plan.Size);
        int suggestions = leaf.Suggestions;

        root.Arrange(plan, (19, 27));
        Assert.Equal(new RectangleF(19, 27, 26, 28), host.Bounds);
        Assert.Equal(new RectangleF(3, 4, 20, 20), leaf.Bounds);
        Assert.Same(child, host.Accepted?.Children[0].Proposition);
        root.Arrange(plan, (40, 55));
        Assert.Equal(new RectangleF(40, 55, 26, 28), host.Bounds);
        Assert.Equal(new RectangleF(3, 4, 20, 20), leaf.Bounds);
        Assert.Equal(1, leaf.Arrangements);
        Assert.Equal(suggestions, leaf.Suggestions);
        Assert.False(host.AcceptsInput);
    }

    [Fact]
    public void FrameDimensionsValidateWithoutExpiringLayout()
    {
        var leaf = new Probe();
        using var host = new CrystalLayoutHost(leaf.Layout);
        var plan = host.Layout.Suggest((100, 100)).First();
        host.Layout.Arrange(plan, (0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => host.CornerRadius = -1);
        Assert.Throws<ArgumentOutOfRangeException>(() => host.BorderThickness = float.PositiveInfinity);
        host.BorderThickness = 3;
        host.CornerRadius = 4;
        Assert.Same(plan, host.Accepted);
    }

    [Fact]
    public void StaleDescendantCannotPartiallyCommitAnOuterGroup()
    {
        var sibling = new Probe();
        var child = new Probe();
        using var host = new CrystalLayoutHost(child.Layout);
        var root = new LayoutGroup(new StripLayout(3), [new(sibling.Layout), new(host.Layout)]);
        var plan = root.Suggest((100, 60), LayoutOrientation.Horizontal).First();
        root.Arrange(plan, (1, 2));
        child.Layout.Invalidate();
        Assert.False(plan.IsCurrent);
        Assert.Null(host.Accepted);
        Assert.Throws<InvalidOperationException>(() => root.Arrange(plan, (30, 40)));
        Assert.Equal(1, sibling.Arrangements);
        Assert.Equal(new PointF(1, 2), sibling.Bounds.Location);
        host.RefreshInteraction();
        Assert.True(host.Bounds.IsEmpty);
    }

    [Fact]
    public void DrawingUsesLocalOriginsClippingAndOneBoundDrawPerNode()
    {
        var leaf = new Probe();
        using var inner = new CrystalLayoutHost(leaf.Layout) { Padding = new SizeF(3, 4) };
        using var outer = new CrystalLayoutHost(inner.Layout) { Padding = new SizeF(5, 6) };
        int drawn = 0;
        outer.Bind(inner);
        inner.Bind(leaf.Layout, canvas =>
        {
            drawn++;
            using var paint = new SKPaint { Color = SKColors.Red };
            canvas.DrawRect(-5, -5, 10, 10, paint);
        });
        outer.DrawFrame = (canvas, host) =>
        {
            using var paint = new SKPaint { Color = SKColors.Blue };
            canvas.DrawRect(host.Bounds.X, host.Bounds.Y, host.Bounds.Width, host.Bounds.Height, paint);
            canvas.Translate(500, 500);
        };

        outer.Layout.Arrange(outer.Layout.Suggest((100, 100)).First(), (30, 35));
        using var bitmap = new SKBitmap(100, 100);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        outer.OnDraw(canvas);
        Assert.Equal(1, drawn);
        Assert.Equal(SKMatrix.Identity, canvas.TotalMatrix);
        Assert.Equal(SKColors.Blue, bitmap.GetPixel(34, 40));
        Assert.Equal(SKColors.Red, bitmap.GetPixel(35, 41));
        Assert.Equal(0, bitmap.GetPixel(29, 35).Alpha);

        inner.ClipContent = false;
        canvas.Clear(SKColors.Transparent);
        outer.OnDraw(canvas);
        Assert.Equal(SKColors.Red, bitmap.GetPixel(34, 40));
        Assert.Equal(0, bitmap.GetPixel(29, 35).Alpha);
        inner.Visible = false;
        outer.OnDraw(canvas);
        Assert.Equal(2, drawn);
    }

    [Fact]
    public void NestedInputAndTraversalCrossTheBoundaryWithoutDuplicateDelivery()
    {
        var a = new Probe();
        var b = new Probe();
        var outside = new Probe();
        using var panel = new CrystalLayoutHost(new LayoutGroup(new StripLayout(2), [new(a.Layout), new(b.Layout)]))
            { Padding = new SizeF(5, 6) };
        panel.Bind(a.Layout, target: a);
        panel.Bind(b.Layout, target: b);
        using var outer = new CrystalLayoutHost(new LayoutGroup(new StripLayout(4),
            [new(panel.Layout), new(outside.Layout)])) { Padding = new SizeF(3, 4) };
        outer.Bind(panel);
        outer.Bind(outside.Layout, target: outside);
        outer.Layout.Arrange(outer.Layout.Suggest((180, 100), LayoutOrientation.Horizontal).First(), (60, 70));

        var router = new CrystalInteraction();
        router.Add(outer);
        router.PointerDown(71, 85, CrystalMouseButton.Left);
        Assert.Equal(new PointF(3, 5), a.Down);
        Assert.Same(a, outer.FocusedLeaf);
        router.PointerMove(400, 450, insideSurface: false);
        Assert.Equal(new PointF(332, 370), a.Move);
        Assert.Null(a.Hover);
        router.PointerUp(400, 450, CrystalMouseButton.Left, insideSurface: false);
        Assert.Equal(1, a.Releases);
        router.KeyUp(KeyCode.Space);
        Assert.Equal(1, a.Keys);

        Assert.True(outer.MoveFocus(false));
        Assert.Same(b, outer.FocusedLeaf);
        Assert.True(outer.MoveFocus(false));
        Assert.Same(outside, outer.FocusedLeaf);
        Assert.False(outer.MoveFocus(false));
        Assert.True(outer.MoveFocus(true));
        Assert.Same(b, outer.FocusedLeaf);
        router.SetFocus(null);
        Assert.False(b.Focused);
        router.SetFocus(outer);
        Assert.Same(b, outer.FocusedLeaf);

        router.PointerDown(71, 85, CrystalMouseButton.Left);
        router.CancelCapture();
        router.PointerUp(71, 85, CrystalMouseButton.Left);
        Assert.Equal(1, a.Cancellations);
        Assert.Equal(1, a.Releases);
        Assert.Same(a, outer.FocusedLeaf);
        router.PointerLeave();
        router.Refresh();
        Assert.Null(a.Hover);
    }

    [Fact]
    public void UnbindingOrDisposingDetachesBorrowedTargets()
    {
        var child = new Probe();
        using var host = new CrystalLayoutHost(child.Layout);
        host.Bind(child.Layout, target: child);
        host.Layout.Arrange(host.Layout.Suggest((20, 20)).First(), (10, 11));
        var router = new CrystalInteraction();
        router.Add(host);
        router.PointerDown(13, 15, CrystalMouseButton.Left);
        Assert.True(child.Focused);
        Assert.True(host.Unbind(child.Layout));
        router.Refresh();
        Assert.False(child.Focused);
        Assert.Null(child.Hover);
        Assert.Equal(1, child.Cancellations);

        host.Bind(child.Layout, target: child);
        router.PointerDown(13, 15, CrystalMouseButton.Left);
        host.Visible = false;
        router.Refresh();
        Assert.Null(router.Focused);
        Assert.False(child.Focused);
        host.Visible = true;
        router.PointerDown(13, 15, CrystalMouseButton.Left);
        host.Dispose();
        router.Refresh();
        Assert.Null(router.Focused);
        Assert.False(child.Focused);
        Assert.Equal(3, child.Cancellations);
        Assert.False(child.Disposed);
    }

    private sealed class Probe : ICrystalInteractionTarget, IDisposable
    {
        public Probe() => Layout = new LayoutParticipant(
            (owner, _, _) => { Suggestions++; return [new LayoutProposition(owner, (20, 20), "Probe")]; },
            (plan, at) => { Arrangements++; Bounds = new RectangleF(at.X, at.Y, plan.Size.Width, plan.Size.Height); });

        public LayoutParticipant Layout { get; }
        public RectangleF Bounds { get; set; }
        public bool Focused { get; private set; }
        public bool Disposed { get; private set; }
        public int Suggestions { get; private set; }
        public int Arrangements { get; private set; }
        public int Cancellations { get; private set; }
        public int Releases { get; private set; }
        public int Keys { get; private set; }
        public PointF? Down { get; private set; }
        public PointF? Move { get; private set; }
        public PointF? Hover { get; private set; }
        public void SetFocus(bool focused) => Focused = focused;
        public void UpdatePointerOver(PointF? point) => Hover = point;
        public void CancelPointerCapture() => Cancellations++;
        public void PointerDown(PointF position, CrystalMouseButton button) => Down = position;
        public void PointerMove(PointF position) => Move = position;
        public void PointerUp(PointF position, CrystalMouseButton button) => Releases++;
        public void KeyUp(KeyCode key) => Keys++;
        public void OnIdle(double timeSeconds) { }
        public void KeyDown(KeyCode key, bool shift, bool control) { }
        public void TextInput(string text) { }
        public void Dispose() => Disposed = true;
    }
}
