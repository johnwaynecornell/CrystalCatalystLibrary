using System.Drawing;
using System.Text.Json.Nodes;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using CrystalSkia.net;
using SkiaSharp;
using Xunit;

namespace CrystalCatalystLibrary.Tests;

public class CrystalSplitterTests
{
    [Fact]
    public void DividerProvidersResolveByOrientationAndCanInheritWithoutExpiringLayout()
    {
        using var a = new Pane();
        using var b = new Pane();
        using var splitter = Make(a, b);
        var router = new CrystalInteraction();
        router.Add(splitter);
        var plan = Arrange(splitter, (208, 100));
        router.PointerMove(102, 30);
        Assert.Equal(CrystalCursor.WEResize, router.ResolveCursor()?.GetStandardCursor());

        var horizontal = new StandardCrystalCursor(CrystalCursor.Hand);
        var vertical = new CustomCrystalCursor(() => throw new InvalidOperationException());
        splitter.Cursor = new StandardCrystalCursor(CrystalCursor.Arrow);
        splitter.VerticalDividerCursor = vertical;
        int notifications = 0;
        router.CursorChanged += () => notifications++;
        splitter.HorizontalDividerCursor = horizontal;
        Assert.Same(horizontal, router.ResolveCursor());
        int assigned = notifications;
        horizontal.Value = CrystalCursor.Crosshair;
        Assert.True(notifications > assigned);
        router.PointerDown(102, 30, CrystalMouseButton.Left);
        router.PointerMove(202, 30);
        Assert.Same(horizontal, router.ResolveCursor());
        splitter.HorizontalDividerCursor = InheritedCrystalCursor.Instance;
        Assert.Same(splitter.Cursor, router.ResolveCursor());
        splitter.HorizontalDividerCursor = null;
        Assert.Equal(CrystalCursor.WEResize, router.ResolveCursor()?.GetStandardCursor());
        Assert.True(plan.IsCurrent);

        splitter.Orientation = LayoutOrientation.Vertical;
        Arrange(splitter, (208, 100));
        router.PointerMove(30, 47);
        Assert.Same(vertical, router.ResolveCursor());
        splitter.Enabled = false;
        router.Refresh();
        Assert.Null(router.ResolveCursor());
    }

    [Fact]
    public void DragKeepsTheGrabOffsetAndCaptureThroughConstraintsAndReversal()
    {
        using var a = new Pane(80);
        using var b = new Pane(45);
        using var splitter = Make(a, b);
        var plan = Arrange(splitter, (208, 100), (20, 30));
        var router = new CrystalInteraction();
        router.Add(splitter);
        int layout = 0;
        splitter.LayoutChanged += () => layout++;

        router.PointerMove(122, 50);
        Assert.True(splitter.IsDividerHovered);
        Assert.Equal(CrystalCursor.WEResize, router.ResolveCursor()?.GetStandardCursor());
        router.PointerDown(122, 50, CrystalMouseButton.Left);
        router.PointerMove(62, 50);
        router.OnIdle(1);
        Assert.True(splitter.IsDragging);
        Assert.InRange(splitter.Ratio, .1999f, .2001f);
        Assert.InRange(splitter.DividerBounds.X, 80, 80.13f);
        router.PointerMove(90, 50);
        router.OnIdle(2);
        Assert.True(splitter.IsDragging);
        router.PointerMove(112, 50);
        router.OnIdle(3);
        Assert.Equal(90, splitter.DividerBounds.X);
        Assert.Equal(CrystalCursor.WEResize, router.ResolveCursor()?.GetStandardCursor());
        router.PointerMove(250, 50);
        router.OnIdle(4);
        Assert.Equal(1, splitter.Ratio);
        Assert.InRange(splitter.DividerBounds.X, 154.87f, 155);
        router.PointerMove(142, 50);
        router.OnIdle(5);
        Assert.Equal(120, splitter.DividerBounds.X, 3);
        router.PointerUp(142, 50, CrystalMouseButton.Left);

        Assert.False(splitter.IsDragging);
        Assert.True(plan.IsCurrent);
        Assert.Equal(0, layout);
    }

    [Fact]
    public void DragCoalescesMotionAtIdleAndFlushesReleaseButDropsCanceledMotion()
    {
        using var a = new Pane();
        using var b = new Pane();
        using var splitter = Make(a, b);
        Arrange(splitter, (208, 100));
        var router = new CrystalInteraction();
        router.Add(splitter);
        router.PointerDown(102, 20, CrystalMouseButton.Left);
        int suggestions = a.Suggestions;

        for (int x = 103; x <= 130; x++) router.PointerMove(x, 20);
        Assert.Equal(suggestions, a.Suggestions);
        Assert.Equal(.5f, splitter.Ratio);
        router.OnIdle(1);
        Assert.Equal(suggestions + 1, a.Suggestions);
        Assert.Equal(.64f, splitter.Ratio, 3);

        router.PointerMove(142, 20);
        router.PointerMove(154, 20);
        router.OnIdle(1.005);
        Assert.Equal(suggestions + 1, a.Suggestions);
        router.OnIdle(1.020);
        Assert.Equal(suggestions + 2, a.Suggestions);
        Assert.Equal(.76f, splitter.Ratio, 3);

        router.PointerMove(162, 20);
        router.PointerUp(172, 20, CrystalMouseButton.Left);
        Assert.Equal(suggestions + 3, a.Suggestions);
        Assert.Equal(.85f, splitter.Ratio, 3);
        Assert.False(splitter.IsDragging);

        router.PointerDown(172, 20, CrystalMouseButton.Left);
        router.PointerMove(128, 20);
        router.CancelCapture();
        router.OnIdle(2);
        Assert.Equal(suggestions + 3, a.Suggestions);
        Assert.Equal(.85f, splitter.Ratio, 3);
    }

    [Fact]
    public void DisableRemovalRelocationAndDisposalCancelCapture()
    {
        using var a = new Pane();
        using var b = new Pane();
        var splitter = Make(a, b);
        var router = new CrystalInteraction();
        Arrange(splitter, (208, 100));
        router.Add(splitter);

        Grab();
        splitter.Enabled = false;
        Assert.False(splitter.IsDragging);
        splitter.Enabled = true;
        Grab();
        router.Remove(splitter);
        Assert.False(splitter.IsDragging);

        router.Add(splitter);
        Grab();
        splitter.Bounds = new RectangleF(8, 12, 208, 100);
        Assert.False(splitter.IsDragging);
        splitter.Bounds = new RectangleF(0, 0, 208, 100);
        Grab();
        splitter.Dispose();
        Assert.False(splitter.IsDragging);
        Assert.False(splitter.AcceptsInput);
        Assert.Null(splitter.ActualRatio);
        Assert.False(a.Disposed);
        Assert.False(b.Disposed);

        void Grab()
        {
            router.PointerDown(102, 20, CrystalMouseButton.Left);
            Assert.True(splitter.IsDragging);
        }
    }

    [Fact]
    public void NestedFocusCoordinatesAndCursorsRouteThroughTheExistingHost()
    {
        using var a = new Pane();
        using var b = new Pane(cursor: CrystalCursor.Text);
        using var c = new Pane();
        using var nested = Make(b, c, LayoutOrientation.Vertical);
        using var splitter = new CrystalSplitter(a.Binding, new CrystalSplitter.Pane(nested.Layout, nested));
        using var root = new CrystalLayoutHost(splitter.Layout);
        root.Bind(splitter);
        var rootPlan = Assert.Single(root.Layout.Suggest((208, 108)));
        root.Layout.Arrange(rootPlan, (30, 40));
        root.SetFocus(true);
        Assert.Same(a, root.FocusedLeaf);
        root.KeyDown(KeyCode.Right, false, false);
        Assert.Equal(1, a.Keys);
        Assert.Equal(.5f, splitter.Ratio);

        Assert.True(root.MoveFocus(false));
        Assert.True(splitter.IsDividerFocused);
        root.KeyDown(KeyCode.Right, false, false);
        Assert.Equal(108, splitter.DividerBounds.X, 3);
        Assert.True(root.MoveFocus(false));
        Assert.Same(b, root.FocusedLeaf);
        Assert.True(root.MoveFocus(false));
        Assert.True(nested.IsDividerFocused);
        root.KeyDown(KeyCode.Down, true, false);
        Assert.Equal(82, nested.DividerBounds.Y, 3);
        Assert.True(root.MoveFocus(false));
        Assert.Same(c, root.FocusedLeaf);
        Assert.True(root.MoveFocus(true));
        Assert.True(nested.IsDividerFocused);

        root.PointerMove(new PointF(150, 12));
        Assert.Equal(CrystalCursor.Text, root.ResolveCursor()?.GetStandardCursor());
        root.PointerDown(new PointF(150, 12), CrystalMouseButton.Left);
        root.PointerUp(new PointF(150, 12), CrystalMouseButton.Left);
        Assert.Equal(34, b.LastPointer.X, 3);
        Assert.Equal(12, b.LastPointer.Y, 3);
        root.PointerMove(new PointF(150, 84));
        Assert.Equal(CrystalCursor.NSResize, root.ResolveCursor()?.GetStandardCursor());
        root.PointerDown(new PointF(150, 84), CrystalMouseButton.Left);
        root.PointerMove(new PointF(150, 62));
        root.OnIdle(1);
        Assert.Equal(60, nested.DividerBounds.Y, 3);
        Assert.True(nested.IsDragging);
        root.Unbind(splitter.Layout);
        Assert.False(nested.IsDragging);
    }

    [Fact]
    public void KeyboardReversesImmediatelyFromAConstrainedDivision()
    {
        using var a = new Pane(100);
        using var b = new Pane();
        using var splitter = Make(a, b);
        splitter.Ratio = .1f;
        Arrange(splitter, (208, 80));
        var router = new CrystalInteraction();
        router.Add(splitter);
        router.PointerDown(102, 20, CrystalMouseButton.Left);
        router.CancelCapture();
        splitter.Ratio = .1f;
        router.KeyDown(KeyCode.Left);
        Assert.InRange(splitter.DividerBounds.X, 100, 100.13f);
        router.KeyDown(KeyCode.Right);
        Assert.InRange(splitter.DividerBounds.X, 108, 108.13f);
    }

    [Fact]
    public void ChildLayoutChangesExpireOuterPlansWhileVisualChangesPreserveGeometry()
    {
        using var a = new Pane();
        using var b = new Pane();
        using var splitter = Make(a, b);
        var plan = Arrange(splitter, (208, 100));
        int layout = 0, redraw = 0;
        splitter.LayoutChanged += () => layout++;
        splitter.RedrawRequested += () => redraw++;
        a.Redraw();
        splitter.Style = splitter.Style with { Background = SKColors.Blue };
        splitter.DrawDivider = (_, _) => { };
        Assert.True(plan.IsCurrent);
        Assert.Equal(0, layout);
        Assert.True(redraw >= 3);

        a.Minimum = 225;
        Assert.False(plan.IsCurrent);
        Assert.Equal(1, layout);
        Assert.Null(splitter.ActualRatio);
        Assert.Equal(RectangleF.Empty, splitter.DividerBounds);
        Assert.Empty(splitter.Layout.Suggest((208, 100)));
        a.Minimum = 80;
        Arrange(splitter, (208, 100));
        Assert.Equal(.5f, splitter.ActualRatio);
        splitter.Style = splitter.Style with { DividerExtent = 15, Padding = new SizeF(10, 5) };
        Assert.Null(splitter.ActualRatio);
        Arrange(splitter, (215, 100));
        Assert.Equal(new RectangleF(100, 5, 15, 90), splitter.DividerBounds);
    }

    [Fact]
    public void DelegatesHaveClippedIsolatedCoordinatesAndReplaceDefaultDrawing()
    {
        using var a = new Pane();
        using var b = new Pane();
        using var splitter = Make(a, b);
        Arrange(splitter, (108, 50), (10, 4));
        using var bitmap = new SKBitmap(140, 65);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Yellow);
        var before = canvas.TotalMatrix;
        splitter.Style = splitter.Style with { Background = SKColors.Blue, Divider = SKColors.Green };
        splitter.DrawFrame = (target, sender) =>
        {
            Assert.Equal(new RectangleF(10, 4, 108, 50), sender.Bounds);
            target.Translate(1000, 1000);
            target.ClipRect(SKRect.Empty);
        };
        splitter.DrawDivider = (target, sender) =>
        {
            Assert.Equal(new RectangleF(50, 0, 8, 50), sender.DividerBounds);
            target.DrawColor(SKColors.Red);
            target.Translate(11, 2);
            target.ClipRect(SKRect.Empty);
        };
        splitter.OnDraw(canvas);
        Assert.Equal(before, canvas.TotalMatrix);
        Assert.Equal(SKColors.Yellow, bitmap.GetPixel(10, 10));
        Assert.Equal(SKColors.Red, bitmap.GetPixel(61, 10));
        Assert.Equal(SKColors.Yellow, bitmap.GetPixel(69, 10));
    }

    [Fact]
    public void StateCapturesOnlyTheRequestedRatioAndRestoresIntoReplacementBeforeArrangement()
    {
        using var a = new Pane(70);
        using var b = new Pane();
        JsonObject snapshot;
        using (var original = Make(a, b))
        {
            original.Ratio = .25f;
            Arrange(original, (108, 100));
            Assert.InRange(original.ActualRatio!.Value, .7f, .702f);
            snapshot = original.CaptureState();
            original.CaptureState()["ratio"] = 1;
            Assert.Equal(.25f, snapshot["ratio"]!.GetValue<float>());
        }

        using var replacement = Make(a, b);
        var input = JsonNode.Parse(snapshot.ToJsonString())!.AsObject();
        string before = input.ToJsonString();
        replacement.RestoreState(input);
        Assert.Equal(before, input.ToJsonString());
        input["ratio"] = 0;
        Assert.Null(replacement.ActualRatio);
        Arrange(replacement, (108, 100));
        Assert.InRange(replacement.ActualRatio!.Value, .7f, .702f);
        Arrange(replacement, (408, 100));
        Assert.Equal(.25f, replacement.ActualRatio);
        replacement.RestoreState(new JsonObject { ["version"] = 1, ["ratio"] = .625 });
        Assert.Equal(.625f, replacement.ActualRatio);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"version\":2,\"ratio\":0}")]
    [InlineData("{\"version\":1,\"ratio\":-0.1}")]
    [InlineData("{\"version\":1,\"ratio\":1.1}")]
    [InlineData("{\"version\":1,\"ratio\":\"0.1\"}")]
    [InlineData("{\"version\":1,\"ratio\":1e100}")]
    public void InvalidStateLeavesTheCurrentArrangementIntact(string state)
    {
        using var a = new Pane();
        using var b = new Pane();
        using var splitter = Make(a, b);
        var arranged = Arrange(splitter, (108, 100));
        Assert.Throws<ArgumentException>(() => splitter.RestoreState(JsonNode.Parse(state)!.AsObject()));
        Assert.True(arranged.IsCurrent);
        Assert.Equal(.5f, splitter.Ratio);
        Assert.Equal(.5f, splitter.ActualRatio);
    }

    private static CrystalSplitter Make(Pane a, Pane b, LayoutOrientation orientation = LayoutOrientation.Horizontal) =>
        new(a.Binding, b.Binding, orientation);

    private static LayoutProposition Arrange(CrystalSplitter splitter, (float Width, float Height) offer,
        (float X, float Y) origin = default)
    {
        var plan = Assert.Single(splitter.Layout.Suggest(offer));
        splitter.Layout.Arrange(plan, origin);
        return plan;
    }

    private sealed class Pane : ICrystalSkia, ICrystalInvalidation, ICrystalCursor, IDisposable
    {
        private readonly LayoutParticipant layout;
        private float minimum;
        private readonly CrystalCursor cursor;
        public Pane(float minimum = 0, CrystalCursor cursor = CrystalCursor.Default)
        {
            this.minimum = minimum;
            this.cursor = cursor;
            layout = new LayoutParticipant(
                (owner, offer, _) =>
                {
                    Suggestions++;
                    return offer.Width < this.minimum ? [] : [new(owner, offer, "Test pane")];
                },
                (plan, at) => Bounds = new RectangleF(at.X, at.Y, plan.Size.Width, plan.Size.Height));
        }
        public CrystalSplitter.Pane Binding => new(layout, this);
        public float Minimum
        {
            set { minimum = value; layout.Invalidate(); LayoutChanged?.Invoke(); }
        }
        public bool Disposed { get; private set; }
        public RectangleF Bounds { get; set; }
        public PointF LastPointer { get; private set; }
        public int Keys { get; private set; }
        public int Suggestions { get; private set; }
        public event Action? LayoutChanged;
        public event Action? RedrawRequested;
        public CrystalCursorKind CursorKind => CrystalCursorKind.Standard;
        public CrystalCursor GetStandardCursor() => cursor;
        public event Action? CursorChanged { add { } remove { } }
        public void Redraw() => RedrawRequested?.Invoke();
        public void SetFocus(bool focused) { }
        public void PointerDown(PointF position, CrystalMouseButton button) => LastPointer = position;
        public void PointerMove(PointF position) { }
        public void PointerUp(PointF position, CrystalMouseButton button) { }
        public void KeyDown(KeyCode key, bool shift, bool control) => Keys++;
        public void TextInput(string text) { }
        public void OnIdle(double timeSeconds) { }
        public void OnDraw(SKCanvas canvas) { }
        public void Dispose() => Disposed = true;
    }
}
