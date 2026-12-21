using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using CrystalSkia.net;
using SkiaSharp;
using Xunit;

namespace CrystalCatalystLibrary.Tests;

public sealed class TabsTests
{
    private sealed class Item(float width = 75, bool interactive = false, bool fixedSize = false) : ICrystalTabItem
    {
        public ILayoutParticipant HeaderLayout { get; } = fixedSize ? LayoutFulfillment.FixedSize((width, 32)) : new LayoutOfferParticipant((owner, offer, _) =>
        {
            float w = Math.Min(width, offer.Width ?? width), h = Math.Min(25, offer.Height ?? 25);
            return w > 0 && h > 0 ? [new(owner, (w, h), "Header")] : [];
        });
        public int Headers, ReleasedHeaders, Contents, ReleasedContents, ContentSuggestions;
        public bool FailContent, FailHeader;
        public Action? BeforeAcquireContent, BeforeReleaseContent;
        public Probe? HeaderProbe, ContentProbe;
        public event Action? HeaderLayoutChanged;
        public CrystalPresentation AcquireHeader()
        {
            if (FailHeader) throw new InvalidOperationException("header failure");
            Headers++;
            return Make(interactive ? HeaderProbe = new() : null, false);
        }
        public void ReleaseHeader(CrystalPresentation presentation)
        {
            ReleasedHeaders++;
            if (presentation.Target is Probe probe)
            {
                Assert.False(probe.Focused);
                Assert.False(probe.Hovered);
                Assert.False(probe.Captured);
                Assert.Equal(0, probe.Subscribers);
            }
        }
        public CrystalPresentation AcquireContent()
        {
            BeforeAcquireContent?.Invoke();
            if (FailContent) throw new InvalidOperationException("content failure");
            Contents++;
            return Make(interactive ? ContentProbe = new() : null, true);
        }
        public void ReleaseContent(CrystalPresentation presentation)
        {
            ReleasedContents++;
            if (presentation.Target is Probe probe)
            {
                Assert.False(probe.Focused);
                Assert.False(probe.Hovered);
                Assert.False(probe.Captured);
                Assert.Equal(0, probe.Subscribers);
            }
            BeforeReleaseContent?.Invoke();
        }
        public void InvalidateHeader() => HeaderLayoutChanged?.Invoke();
        private CrystalPresentation Make(Probe? probe, bool body)
        {
            var layout = new LayoutParticipant((o, size, _) =>
            {
                if (body) ContentSuggestions++;
                return [new(o, size, "Presentation")];
            }, (plan, at) => { if (probe is not null) probe.Bounds = new(at.X, at.Y, plan.Size.Width, plan.Size.Height); });
            return new(layout, _ => { }, probe, probe);
        }
    }

    private sealed class Probe : ICrystalInteractionTarget, ICrystalInvalidation
    {
        private Action? layout, redraw;
        public int Subscribers => (layout?.GetInvocationList().Length ?? 0) + (redraw?.GetInvocationList().Length ?? 0);
        public event Action? LayoutChanged { add => layout += value; remove => layout -= value; }
        public event Action? RedrawRequested { add => redraw += value; remove => redraw -= value; }
        public RectangleF Bounds { get; set; }
        public bool Focused, Hovered, Captured;
        public int Clicked;
        public void SetFocus(bool focused) => Focused = focused;
        public void UpdatePointerOver(PointF? p) => Hovered = p.HasValue;
        public void CancelPointerCapture() => Captured = false;
        public void PointerDown(PointF p, CrystalMouseButton b) { Captured = b == CrystalMouseButton.Left; Clicked++; }
        public void PointerMove(PointF p) { }
        public void PointerUp(PointF p, CrystalMouseButton b) => Captured = false;
        public void KeyDown(KeyCode k, bool shift, bool ctrl) { }
        public void TextInput(string text) { }
        public void OnIdle(double seconds) { }
    }

    private static void Arrange(CrystalTabs tabs, float w, float h)
    {
        var plan = Assert.Single(tabs.Host.Layout.Suggest((w, h)));
        tabs.Host.Layout.Arrange(plan, (0, 0));
        using var bitmap = new SKBitmap(Math.Max(1, (int)w), Math.Max(1, (int)h));
        using var canvas = new SKCanvas(bitmap);
        tabs.Host.OnDraw(canvas);
    }

    [Fact]
    public void SelectionIdentityAndBalancedContent()
    {
        var source = new CrystalTabSource();
        using var tabs = new CrystalTabs(source);
        Assert.Null(tabs.SelectedItem);
        var a = new Item(); var b = new Item(); var c = new Item();
        int changed = 0; tabs.SelectionChanged += () => changed++;
        source.Add(a); source.Add(b); source.Add(c);
        Assert.Same(a, tabs.SelectedItem);
        Arrange(tabs, 400, 180);
        Assert.Equal(1, a.Contents); Assert.Equal(0, b.Contents);
        Assert.Equal(0, b.ContentSuggestions);
        tabs.Select(b); tabs.Select(b);
        Assert.Equal(1, a.ReleasedContents); Assert.Equal(1, b.Contents);
        Arrange(tabs, 400, 180);
        Assert.Equal(1, a.Headers); Assert.Equal(1, b.Headers);
        source.Move(1, 0);
        Assert.Same(b, tabs.SelectedItem); Assert.Equal(1, b.Contents);
        source.Remove(c); Assert.Same(b, tabs.SelectedItem);
        source.Remove(b); Assert.Same(a, tabs.SelectedItem);
        source.Clear(); Assert.Null(tabs.SelectedItem);
        Assert.Equal(4, changed);
        Assert.Equal(a.Contents, a.ReleasedContents);
        Assert.Equal(b.Contents, b.ReleasedContents);
        Assert.Equal(a.Headers, a.ReleasedHeaders);
        Assert.Equal(b.Headers, b.ReleasedHeaders);
        Assert.Equal(c.Headers, c.ReleasedHeaders);
    }

    [Theory]
    [InlineData(TabHeaderPlacement.Top)]
    [InlineData(TabHeaderPlacement.Bottom)]
    [InlineData(TabHeaderPlacement.Left)]
    [InlineData(TabHeaderPlacement.Right)]
    public void OverflowVisibilityAndPlacement(TabHeaderPlacement placement)
    {
        var source = new CrystalTabSource();
        var items = Enumerable.Range(0, 12).Select(i => new Item(65 + i * 4)).ToArray();
        foreach (var item in items) source.Add(item);
        using var tabs = new CrystalTabs(source, placement);
        Arrange(tabs, 170, 130);
        Assert.InRange(tabs.RealizedHeaderCount, 1, items.Length - 1);
        Assert.Equal(0, items[^1].Headers);
        tabs.Select(items[^1]);
        Arrange(tabs, 170, 130);
        Assert.True(tabs.HeaderScrollOffset > 0);
        Assert.Equal(1, items[^1].Headers);
        Assert.Equal(items[0].Headers, items[0].ReleasedHeaders);
        var a = tabs.HeaderBounds; var b = tabs.ContentBounds;
        Assert.True(placement switch
        {
            TabHeaderPlacement.Top => a.Bottom == b.Top,
            TabHeaderPlacement.Bottom => b.Bottom == a.Top,
            TabHeaderPlacement.Left => a.Right == b.Left,
            _ => b.Right == a.Left
        });
        Arrange(tabs, 0, 0);
        Assert.Equal(0, tabs.RealizedHeaderCount);
        Arrange(tabs, 170, 130);
        Assert.True(tabs.RealizedHeaderCount > 0);
        Assert.Same(items[^1], tabs.SelectedItem);
        tabs.Dispose();
        Assert.All(items, item => { Assert.Equal(item.Headers, item.ReleasedHeaders); Assert.Equal(item.Contents, item.ReleasedContents); });
    }

    [Theory]
    [InlineData(TabHeaderPlacement.Top)]
    [InlineData(TabHeaderPlacement.Bottom)]
    [InlineData(TabHeaderPlacement.Left)]
    [InlineData(TabHeaderPlacement.Right)]
    public void FixedHeadersRemainFeasibleThroughOverflowAndGeometryChanges(TabHeaderPlacement placement)
    {
        var source = new CrystalTabSource();
        var items = Enumerable.Range(0, 8).Select(_ => new Item(125, fixedSize: true)).ToArray();
        foreach (var item in items) source.Add(item);
        using var tabs = new CrystalTabs(source, placement);
        bool horizontal = placement is TabHeaderPlacement.Top or TabHeaderPlacement.Bottom;

        // Actual strip allocation at the 1120 x 760 showcase's default size.
        const float w = 588.8f, h = 220.88f;
        Arrange(tabs, w, h);
        RectangleF content = tabs.ContentBounds;
        Assert.InRange(tabs.RealizedHeaderCount, 1, items.Length - 1);
        Assert.Equal(1, items[0].Headers - items[0].ReleasedHeaders);
        tabs.Select(items[^1]);
        Assert.True(tabs.HeaderScrollOffset > 0);
        Assert.Equal(1, items[^1].Headers - items[^1].ReleasedHeaders);

        // Growing only the main axis removes the scrollbar without shifting
        // the content boundary; shrinking reveals the selected tab again.
        Arrange(tabs, horizontal ? 1100 : w, horizontal ? h : 600);
        Assert.Equal(items.Length, tabs.RealizedHeaderCount);
        Assert.Equal(0, tabs.HeaderScrollOffset);
        Assert.Equal(horizontal ? content.Y : content.X, horizontal ? tabs.ContentBounds.Y : tabs.ContentBounds.X);
        Assert.Equal(horizontal ? content.Height : content.Width, horizontal ? tabs.ContentBounds.Height : tabs.ContentBounds.Width);
        Arrange(tabs, w, h);
        Assert.True(tabs.HeaderScrollOffset > 0);
        Assert.Equal(1, items[^1].Headers - items[^1].ReleasedHeaders);

        // Collection mutations also toggle overflow without changing the
        // outer strip or the selected content.
        foreach (var item in items[..^1]) source.Remove(item);
        Arrange(tabs, w, h);
        Assert.Equal(0, tabs.HeaderScrollOffset);
        Assert.Equal(1, tabs.RealizedHeaderCount);
        Assert.Equal(content, tabs.ContentBounds);
        foreach (var item in items[..^1]) source.Insert(0, item);
        Arrange(tabs, w, h);
        Assert.True(tabs.HeaderScrollOffset > 0);
        Assert.Equal(1, items[^1].Headers - items[^1].ReleasedHeaders);
        Assert.Equal(1, items[^1].Contents);

        // Style and extent are geometry changes, even without outer resizing.
        var old = tabs.Host.Accepted!;
        tabs.HeaderStyle = tabs.HeaderStyle with { Padding = new SizeF(7, 11) };
        Assert.False(old.IsCurrent);
        Arrange(tabs, w, h);
        tabs.HeaderExtent = horizontal ? 32 : 125;
        Arrange(tabs, w, h);
        Assert.Equal(horizontal ? 62f : 147f, horizontal ? tabs.HeaderBounds.Height : tabs.HeaderBounds.Width);
        Assert.Equal(1, items[^1].Headers - items[^1].ReleasedHeaders);
        tabs.HeaderExtent = 1;
        Arrange(tabs, w, h);
        Assert.Equal(0, tabs.RealizedHeaderCount);
        tabs.HeaderExtent = null;
        Arrange(tabs, w, h);
        Assert.Equal(1, items[^1].Headers - items[^1].ReleasedHeaders);
        Assert.Same(items[^1], tabs.SelectedItem);

        foreach (var next in Enum.GetValues<TabHeaderPlacement>())
        {
            tabs.Placement = next;
            Arrange(tabs, w, h);
            Assert.True(tabs.HeaderScrollOffset > 0);
            Assert.Equal(1, items[^1].Headers - items[^1].ReleasedHeaders);
            Assert.Equal(1, items[^1].Contents);
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => tabs.HeaderExtent = float.NaN);
        Assert.Throws<ArgumentOutOfRangeException>(() => tabs.HeaderExtent = -1);
        tabs.Dispose();
        Assert.All(items, item =>
        {
            Assert.Equal(item.Headers, item.ReleasedHeaders);
            Assert.Equal(item.Contents, item.ReleasedContents);
        });
    }

    [Fact]
    public void StripAppearsAndDisappearsWhenMembershipBecomesNonemptyOrEmpty()
    {
        var source = new CrystalTabSource();
        using var tabs = new CrystalTabs(source);
        Arrange(tabs, 500, 200);
        Assert.Equal(0, tabs.HeaderBounds.Height);
        var empty = tabs.Host.Accepted!;
        var item = new Item(125, fixedSize: true);
        source.Add(item);
        Assert.False(empty.IsCurrent);
        Arrange(tabs, 500, 200);
        Assert.Equal(1, tabs.RealizedHeaderCount);
        var populated = tabs.Host.Accepted!;
        source.Remove(item);
        Assert.False(populated.IsCurrent);
        Arrange(tabs, 500, 200);
        Assert.Equal(0, tabs.HeaderBounds.Height);
        Assert.Equal(item.Headers, item.ReleasedHeaders);
        Assert.Equal(item.Contents, item.ReleasedContents);
    }

    [Fact]
    public void NestedHeaderInputDoesNotSelectAndWithdrawalCancelsInteraction()
    {
        var source = new CrystalTabSource();
        var a = new Item(interactive: true); var b = new Item(interactive: true);
        source.Add(a); source.Add(b);
        using var tabs = new CrystalTabs(source);
        Arrange(tabs, 300, 180);
        tabs.Host.SetFocus(true);
        var hp = b.HeaderProbe!;
        // Header coordinates are local to the strip, whose top placement begins at (0,0).
        var point = new PointF(hp.Bounds.X + 2, hp.Bounds.Y + 2);
        tabs.Host.PointerDown(point, CrystalMouseButton.Left);
        Assert.Equal(1, hp.Clicked);
        Assert.Same(a, tabs.SelectedItem);
        Assert.True(hp.Captured);
        source.Remove(b);
        Assert.Equal(1, b.ReleasedHeaders);

        var cp = a.ContentProbe!;
        var area = tabs.ContentBounds;
        tabs.Host.PointerDown(new PointF(area.X + 2, area.Y + 2), CrystalMouseButton.Left);
        Assert.True(cp.Captured);
        source.Add(b);
        tabs.Select(b);
        Assert.Equal(1, a.ReleasedContents);
        Assert.Equal(0, cp.Subscribers);
    }

    [Fact]
    public void HeaderFailureRecoversAfterWithdrawal()
    {
        var source = new CrystalTabSource();
        var items = Enumerable.Range(0, 12).Select(_ => new Item()).ToArray();
        items[1].FailHeader = true;
        foreach (var item in items) source.Add(item);
        using var tabs = new CrystalTabs(source);
        int errors = 0;
        tabs.PresentationFailed += (_, _) => errors++;
        Arrange(tabs, 240, 130);
        Assert.Equal(1, errors);
        Assert.Equal(0, items[1].Headers);
        tabs.Select(items[^1]);
        Arrange(tabs, 240, 130);
        items[1].FailHeader = false;
        tabs.Select(items[1]);
        Arrange(tabs, 240, 130);
        Assert.Equal(1, items[1].Headers);
        tabs.Dispose();
        Assert.All(items, item => Assert.Equal(item.Headers, item.ReleasedHeaders));
    }

    [Fact]
    public void AcquireAndReleaseCallbacksCanRequestAnotherSelection()
    {
        var source = new CrystalTabSource();
        var a = new Item(); var b = new Item(); var c = new Item();
        source.Add(a); source.Add(b); source.Add(c);
        using var tabs = new CrystalTabs(source);
        a.BeforeReleaseContent = () => tabs.Select(c);
        tabs.Select(b);
        Assert.Same(c, tabs.SelectedItem);
        a.BeforeReleaseContent = null;
        a.BeforeAcquireContent = () => tabs.Select(b);
        tabs.Select(a);
        Assert.Same(b, tabs.SelectedItem);
        tabs.Dispose();
        Assert.All(new[] { a, b, c }, item => Assert.Equal(item.Contents, item.ReleasedContents));
    }

    [Fact]
    public void ReentrantSelectionAndFailedAcquisitionRecover()
    {
        var source = new CrystalTabSource();
        var a = new Item(); var b = new Item { FailContent = true }; var c = new Item();
        source.Add(a); source.Add(b); source.Add(c);
        using var tabs = new CrystalTabs(source);
        int errors = 0;
        tabs.PresentationFailed += (_, _) => errors++;
        tabs.Select(b);
        Assert.Same(b, tabs.SelectedItem);
        Assert.Equal(1, errors); Assert.Equal(0, b.Contents);
        b.FailContent = false;
        tabs.Select(b);
        Assert.Equal(1, b.Contents);
        tabs.SelectionChanged += () => { if (ReferenceEquals(tabs.SelectedItem, a)) tabs.Select(c); };
        tabs.Select(a);
        Assert.Same(c, tabs.SelectedItem);
        tabs.Dispose();
        Assert.Equal(a.Contents, a.ReleasedContents);
        Assert.Equal(b.Contents, b.ReleasedContents);
        Assert.Equal(c.Contents, c.ReleasedContents);
    }
}
