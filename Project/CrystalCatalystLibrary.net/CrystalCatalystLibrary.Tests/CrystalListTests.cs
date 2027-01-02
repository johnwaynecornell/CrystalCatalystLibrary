using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using CrystalSkia.net;
using SkiaSharp;
using Xunit;

namespace CrystalCatalystLibrary.Tests;

public sealed class CrystalListTests
{
    [Fact]
    public void SourcePublishesCompleteChangesAndRejectsDuplicateIdentitiesAtomically()
    {
        var first = Item();
        var second = Item();
        var source = new CrystalListSource([first]);
        var seen = new List<ICrystalListItem[]>();
        source.CollectionChanged += () => seen.Add(source.Items.ToArray());
        Assert.Throws<ArgumentException>(() => source.ReplaceAll([second, second]));
        Assert.Same(first, Assert.Single(source.Items));
        source.Insert(0, second);
        source.Move(0, 1);
        Assert.True(source.Remove(first));
        source.Clear();
        Assert.Equal(new ICrystalListItem[] { second, first }, seen[0]);
        Assert.Equal(new ICrystalListItem[] { first, second }, seen[1]);
        Assert.Same(second, Assert.Single(seen[2]));
        Assert.Empty(seen[3]);
    }

    [Fact]
    public void TypedItemReleasesResourceWhenDescriptorConstructionFails()
    {
        var resource = new object();
        object? released = null;
        var item = CrystalListItem.Create(LayoutFulfillment.FixedHeight(20), () => resource,
            _ => throw new InvalidOperationException("descriptor failure"), value => released = value);
        Assert.Throws<InvalidOperationException>(item.Acquire);
        Assert.Same(resource, released);
    }

    [Fact]
    public void VisibleQueriesDoNotReflowOrReacquireRetainedRows()
    {
        int acquired = 0, released = 0, measured = 0, painted = 0;
        var rows = Enumerable.Range(0, 5000).Select(i =>
        {
            var logical = new LayoutOfferParticipant((owner, offer, _) =>
            {
                measured++;
                return [new(owner, (offer.Width!.Value, 20 + i % 2), "Logical row")];
            });
            return new CrystalListItem(logical, () =>
            {
                acquired++;
                return new CrystalPresentation(LayoutFulfillment.FixedSize((30, 10)), _ => painted++);
            }, _ => released++);
        }).ToArray();
        using var list = Make(new(rows), 100, 100);
        var arrangement = list.Arrangement;
        Assert.Equal(10000, measured);
        Assert.Equal(5, acquired);
        list.ScrollTo(22);
        Assert.Equal(6, acquired);
        Assert.Equal(1, released);
        Assert.Equal(10000, measured);
        Assert.Same(arrangement, list.Arrangement);
        using var surface = SKSurface.Create(new SKImageInfo(120, 120));
        list.OnDraw(surface.Canvas);
        Assert.Equal(5, painted);
        list.Dispose();
        Assert.Equal(acquired, released);
    }

    [Fact]
    public void CrossOverflowScrollsAndHitTestsWithoutReacquiringVisibleRows()
    {
        int acquired = 0, released = 0;
        var rows = Enumerable.Range(0, 30).Select(_ => new CrystalListItem(
            LayoutFulfillment.FixedHeight(20),
            () => { acquired++; return new CrystalPresentation(LayoutFulfillment.FixedHeight(20)); },
            _ => released++)).ToArray();
        using var list = new CrystalList(new CrystalListSource(rows)) { Style = Bare, MinimumCrossExtent = 400 };
        list.Bounds = new(0, 0, 120, 100);
        Assert.Equal(108, list.Viewport.Width);
        Assert.Equal(88, list.Viewport.Height);
        Assert.Equal(400, list.CrossContentExtent);
        int before = acquired;
        var arrangement = list.Arrangement;
        // Click the horizontal track beyond its thumb; it must not scroll vertically.
        list.PointerDown(new(100, 94), CrystalMouseButton.Left);
        list.PointerUp(new(100, 94), CrystalMouseButton.Left);
        Assert.True(list.CrossScrollOffset > 0);
        Assert.Equal(0, list.ScrollOffset);
        list.ScrollCrossTo(float.MaxValue);
        Assert.Equal(292, list.CrossScrollOffset);
        Assert.Equal(-292, list.ItemBounds(rows[0]).Left);
        Assert.Same(rows[0], list.ItemAt(new(100, 10)));
        Assert.Equal(before, acquired);
        Assert.Equal(0, released);
        Assert.Same(arrangement, list.Arrangement);
        list.PointerDown(new(100, 10), CrystalMouseButton.Left);
        list.PointerUp(new(100, 10), CrystalMouseButton.Left);
        Assert.Same(rows[0], list.CurrentItem);
        list.PointerDown(new(100, 10), CrystalMouseButton.WheelLeft);
        Assert.Equal(244, list.CrossScrollOffset);
        Assert.Equal(0, list.ScrollOffset);
        list.ScrollCrossTo(0);
        list.PointerDown(new(10, 94), CrystalMouseButton.Left);
        list.PointerUp(new(65, 94), CrystalMouseButton.Left);
        Assert.True(list.CrossScrollOffset > 0);
        Assert.Equal(0, list.ScrollOffset);
        Assert.Equal(before, acquired);
        list.Bounds = new(0, 0, 500, 100);
        Assert.Equal(0, list.CrossScrollOffset);
        Assert.Equal(100, list.Viewport.Height);
        Assert.Same(rows[0], list.CurrentItem);
    }

    [Fact]
    public void CrossTrackCanCauseMainTrackAndShrinkingExtentRemovesBoth()
    {
        var rows = Enumerable.Range(0, 4).Select(_ => new CrystalListItem(
            LayoutFulfillment.FixedHeight(24), () => new CrystalPresentation(LayoutFulfillment.FixedHeight(24)), _ => { })).ToArray();
        using var list = new CrystalList(new CrystalListSource(rows)) { Style = Bare, MinimumCrossExtent = 150 };
        list.Bounds = new(0, 0, 100, 100);
        Assert.Equal(new SizeF(88, 88), list.Viewport.Size);
        list.MinimumCrossExtent = 0;
        Assert.Equal(new SizeF(100, 100), list.Viewport.Size);
    }

    [Fact]
    public void HorizontalReflowReservesBarAndRevealsByIdentity()
    {
        var rows = new[] { 30, 60, 90 }.Select(width => CrystalListItem.Borrow(LayoutFulfillment.FixedWidth(width),
            new CrystalPresentation(LayoutFulfillment.FixedSize((15, 10))))).ToArray();
        var source = new CrystalListSource(rows);
        using var list = new CrystalList(source) { Style = Bare };
        var plan = list.Layout.Suggest((100, 36)).Single();
        new LayoutPlacement(plan, (8, 12)).Arrange();
        list.Strategy = new LinearCollectionLayout(LayoutOrientation.Horizontal, spacing: 4);
        Assert.Equal(new RectangleF(0, 0, 100, 24), list.Viewport);
        Assert.Equal(188, list.ContentExtent);
        Assert.True(list.Reveal(rows[2]));
        Assert.Equal(88, list.ScrollOffset);
        Assert.True(plan.IsCurrent);
        list.Bounds = new RectangleF(8, 12, 210, 36);
        Assert.Equal(0, list.ScrollOffset);
        Assert.Equal(36, list.Viewport.Height);
        source.Clear();
        Assert.Equal(0, list.ContentExtent);
        Assert.Equal(0, list.RealizedCount);
    }

    [Fact]
    public void OffscreenLogicalChangesReflowAndPresentationChangesStayLocal()
    {
        var peer = new Target();
        int negotiations = 0, acquisitions = 0;
        var fixedPresentation = new LayoutParticipant((owner, offer, _) =>
        {
            negotiations++;
            return offer.Width >= 20 ? [new(owner, (20, 10), "Child")] : [];
        }, (plan, at) => peer.Bounds = new RectangleF(at.X, at.Y, plan.Size.Width, plan.Size.Height));
        var first = new CrystalListItem(LayoutFulfillment.FixedHeight(30), () =>
        {
            acquisitions++;
            return new CrystalPresentation(fixedPresentation, Target: peer);
        }, _ => { });
        float height = 30;
        var last = CrystalListItem.Borrow(new LayoutOfferParticipant((owner, offer, _) =>
            [new(owner, (offer.Width!.Value, height), "Offscreen")]),
            new CrystalPresentation(LayoutFulfillment.FixedSize((400, 40))));
        using var list = Make(new([first, last]), 80, 30);
        var arrangement = list.Arrangement!;
        Assert.Equal(new RectangleF(0, 0, 20, 10), peer.Bounds);
        fixedPresentation.Invalidate();
        peer.ChangeLayout();
        Assert.Same(arrangement, list.Arrangement);
        Assert.Equal(2, negotiations);
        Assert.Equal(1, acquisitions);
        peer.Redraw();
        Assert.Equal(2, negotiations);
        height = 46;
        last.InvalidateLayout();
        Assert.False(arrangement.IsCurrent);
        Assert.Equal(76, list.ContentExtent);
        Assert.Equal(1, acquisitions);
    }

    [Fact]
    public void ClippingAndWithdrawalReconcileFocusCaptureAndCursorBeforeRelease()
    {
        var target = new Target();
        var fallback = new StandardCrystalCursor(CrystalCursor.Arrow);
        var childCursor = new StandardCrystalCursor(CrystalCursor.Hand);
        target.Cursor = childCursor;
        var layout = new LayoutParticipant((owner, size, _) => [new(owner, size, "Child")],
            (plan, at) => target.Bounds = new RectangleF(at.X, at.Y, plan.Size.Width, plan.Size.Height));
        using var surface = SKSurface.Create(new SKImageInfo(100, 100));
        CrystalList? list = null;
        int releases = 0;
        var first = new CrystalListItem(LayoutFulfillment.FixedHeight(40),
            () => new(layout, Target: target), _ =>
            {
                releases++;
                Assert.False(target.Focused);
                Assert.True(target.Cancellations > 0);
                Assert.NotSame(childCursor, list!.ResolveCursor());
                list.OnDraw(surface.Canvas);
            });
        using var element = list = Make(new([first, Item(60)]), 80, 30);
        list.Cursor = fallback;
        list.PointerMove(new PointF(5, 4));
        Assert.Same(childCursor, list.ResolveCursor());
        list.ScrollTo(12);
        list.PointerDown(new PointF(5, -2), CrystalMouseButton.Left);
        Assert.Null(target.Press);
        list.PointerDown(new PointF(5, 4), CrystalMouseButton.Left);
        Assert.Equal(new PointF(5, 16), target.Press);
        Assert.True(target.Focused);
        list.ScrollTo(41);
        Assert.Equal(1, releases);
        Assert.Null(list.FocusedChild);
        Assert.Same(fallback, list.ResolveCursor());
        list.ScrollTo(0);
        Assert.False(target.Focused);
        list.PointerUp(new PointF(5, 4), CrystalMouseButton.Left);
        Assert.Equal(0, target.Releases);
        // Re-entering the viewport restores hover, independently of focus and capture.
        Assert.Same(childCursor, list.ResolveCursor());
    }

    [Fact]
    public void UnfulfilledRowsDrawDistinctFallbacksWithoutRepeatedAcquisition()
    {
        int logicalAcquisition = 0, acquisition = 0, release = 0;
        var unavailable = new CrystalListItem(LayoutFulfillment.FixedSize((300, 300)),
            () => { logicalAcquisition++; return new(LayoutFulfillment.FixedSize((10, 10))); }, _ => { });
        var tooLarge = new CrystalListItem(LayoutFulfillment.FixedHeight(18),
            () => { acquisition++; return new(LayoutFulfillment.FixedSize((300, 300))); }, _ => release++);
        using var list = Make(new([unavailable, tooLarge]), 80, 60);
        var arrangement = list.Arrangement;
        using var bitmap = new SKBitmap(100, 100);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Purple);
        var outcomes = new List<(CollectionFulfillment, bool)>();
        list.DrawFrame = (c, _) => { c.Translate(200, 200); c.ClipRect(SKRect.Empty); };
        list.DrawUnfulfilled = (c, visual) =>
        {
            outcomes.Add((visual.LogicalFulfillment, visual.PresentationUnfulfilled));
            using var paint = new SKPaint { Color = SKColors.Yellow };
            c.DrawRect(visual.Allocation, paint);
        };
        list.OnDraw(canvas);
        list.OnDraw(canvas);
        Assert.Equal((CollectionFulfillment.NoFeasibleProposition, false), outcomes[0]);
        Assert.Equal((CollectionFulfillment.Fulfilled, true), outcomes[1]);
        Assert.Equal(SKColors.Yellow, bitmap.GetPixel(5, 5));
        Assert.Equal(SKColors.Purple, bitmap.GetPixel(90, 90));
        Assert.Equal(0, logicalAcquisition);
        Assert.Equal(1, acquisition);
        Assert.Same(arrangement, list.Arrangement);
        list.Dispose();
        Assert.Equal(1, release);
    }

    [Fact]
    public void SelectionUsesStableIdentitiesAndDoesNotAcquireOrMoveCurrent()
    {
        var a = new Selectable(true);
        var b = new Selectable(true);
        var blocked = new Selectable(false);
        var source = new CrystalListSource([a, blocked, b]);
        var policy = new CrystalListSelection();
        using var list = new CrystalList(source) { Selection = policy };
        list.CurrentItem = a;
        list.ToggleChoose(b);
        list.ToggleChoose(blocked);
        Assert.Same(b, Assert.Single(policy.Selections));
        Assert.Same(a, list.CurrentItem);
        source.ReplaceAll([a, blocked]);
        Assert.True(policy.IsChosen(b));
        list.ToggleChoose(a);
        Assert.Same(a, Assert.Single(policy.Selections));
        list.Selection = new CrystalListSelection(multiple: true);
        Assert.Empty(list.Selection.Selections);
        Assert.Equal(0, list.RealizedCount);
    }

    [Fact]
    public void ModifierRangeUsesLogicalOrderWithoutAcquiringIntermediateRows()
    {
        var acquired = new List<int>();
        var rows = Enumerable.Range(0, 30).Select(i => new RangeRow(i != 10, () => acquired.Add(i))).ToArray();
        var source = new CrystalListSource(rows);
        using var list = Make(source, 100, 60);
        var policy = new CrystalListSelection(multiple: true);
        list.Selection = policy;
        list.EnableModifierSelection = true;
        list.ChoiceHitTest = (_, _) => false; // inspection and choice are independent
        int notifications = 0;
        policy.SelectionChanged += () => notifications++;
        Click(rows[0]);
        list.Reveal(rows[25]);
        Click(rows[25], shift: true);
        Assert.Equal(25, policy.Selections.Count());
        Assert.False(policy.IsChosen(rows[10]));
        Assert.All(rows.Take(26).Where(row => row.CanChoose), row => Assert.True(policy.IsChosen(row)));
        Assert.DoesNotContain(12, acquired);
        Assert.Equal(1, notifications);

        // Remove the anchor. A subsequent range starts at the previous current
        // occurrence, not a stale index or the removed row.
        source.Remove(rows[0]);
        list.Reveal(rows[27]);
        Click(rows[27], shift: true);
        Assert.Equal(4, policy.Selections.Count()); // three in range + removed, delegated choice
        Assert.All(rows[25..28], row => Assert.True(policy.IsChosen(row)));
        Assert.False(policy.IsChosen(rows[12]));

        void Click(ICrystalListItem row, bool shift = false)
        {
            var point = list.ItemBounds(row);
            list.PointerDown(new(point.Left + 5, point.Top + 5), CrystalMouseButton.Left, shift, false);
            list.PointerUp(new(point.Left + 5, point.Top + 5), CrystalMouseButton.Left);
        }
    }

    private sealed class RangeRow(bool eligible, Action acquire) : CrystalListItem(LayoutFulfillment.FixedHeight(20),
        () => { acquire(); return new CrystalPresentation(LayoutFulfillment.FixedSize((10, 10))); }, _ => { }), ICrystalListSelectable
    {
        public bool CanChoose => eligible;
    }

    [Fact]
    public void SourceReplacementRetainsVisibleIdentityAndUnsubscribesFormerSource()
    {
        int gained = 0, lost = 0;
        var retained = new CrystalListItem(LayoutFulfillment.FixedHeight(20),
            () => { gained++; return new(LayoutFulfillment.FixedSize((10, 10))); }, _ => lost++);
        var old = new CrystalListSource([Item(), retained]);
        using var list = Make(old, 80, 60);
        list.CurrentItem = retained;
        var next = new CrystalListSource([retained, Item()]);
        list.Source = next;
        Assert.Same(retained, list.CurrentItem);
        Assert.Equal(1, gained);
        Assert.Equal(0, lost);
        var arrangement = list.Arrangement;
        old.Clear();
        Assert.Same(arrangement, list.Arrangement);
        next.Remove(retained);
        Assert.Equal(1, lost);
        Assert.Null(list.CurrentItem);
    }

    [Fact]
    public void ReentrantSourceMutationDuringReleasePublishesCoherentRealizations()
    {
        var source = new CrystalListSource();
        var next = Item();
        int released = 0, draws = 0;
        var old = new CrystalListItem(LayoutFulfillment.FixedHeight(20),
            () => new(LayoutFulfillment.FixedSize((10, 10)), _ => draws++), _ =>
            {
                released++;
                source.Add(next);
            });
        source.Add(old);
        using var list = Make(source, 80, 60);
        using var surface = SKSurface.Create(new SKImageInfo(100, 100));
        list.RedrawRequested += () => list.OnDraw(surface.Canvas);
        source.Clear();
        Assert.Same(next, Assert.Single(source.Items));
        Assert.Equal(1, list.RealizedCount);
        Assert.Equal(1, released);
        Assert.Equal(0, draws);
    }

    [Fact]
    public void FocusTraversalInAHostRoutesChildKeysBeforeListNavigation()
    {
        var first = new Target();
        var second = new Target();
        CrystalListItem Wrap(Target target) => CrystalListItem.Borrow(LayoutFulfillment.FixedHeight(24),
            new CrystalPresentation(new LayoutParticipant(
                (owner, size, _) => [new(owner, size, "Target")],
                (plan, at) => target.Bounds = new RectangleF(at.X, at.Y, plan.Size.Width, plan.Size.Height)),
                Target: target));
        var a = Wrap(first);
        var b = Wrap(second);
        using var list = Make(new([a, b]), 80, 64);
        using var host = new CrystalLayoutHost(list.Layout);
        host.Bind(list);
        var plan = host.Layout.Suggest((80, 64)).Single();
        new LayoutPlacement(plan, (0, 0)).Arrange();
        host.SetFocus(true);
        Assert.Same(first, host.FocusedLeaf);
        host.KeyDown(KeyCode.Down, false, false);
        Assert.Equal(KeyCode.Down, first.LastKey);
        Assert.Null(list.CurrentItem);
        Assert.True(host.MoveFocus(false));
        Assert.Same(second, host.FocusedLeaf);
        Assert.True(host.MoveFocus(true));
        Assert.Same(first, host.FocusedLeaf);
        list.ScrollBarExtent = 0;
        list.Bounds = new RectangleF(0, 0, 80, 24);
        list.ScrollTo(24);
        Assert.Same(list, host.FocusedLeaf);
        host.KeyDown(KeyCode.End, false, false);
        Assert.Same(b, list.CurrentItem);
        Assert.False(second.Focused);
    }

    [Fact]
    public void ScrollbarAndChildWheelParticipateWithoutReflow()
    {
        var target = new Target();
        bool consume = true;
        var first = CrystalListItem.Borrow(LayoutFulfillment.FixedHeight(40),
            new CrystalPresentation(new LayoutParticipant((owner, size, _) => [new(owner, size, "Wheel")],
                    (plan, at) => target.Bounds = new RectangleF(at.X, at.Y, plan.Size.Width, plan.Size.Height)),
                Target: target, ScrollWheel: (_, _) => consume));
        using var list = Make(new([first, Item(140)]), 80, 60);
        var arrangement = list.Arrangement;
        var cursor = new StandardCrystalCursor(CrystalCursor.Hand);
        list.ScrollBarCursor = cursor;
        list.PointerDown(new PointF(10, 10), CrystalMouseButton.WheelDown);
        Assert.Equal(0, list.ScrollOffset);
        consume = false;
        list.PointerDown(new PointF(10, 10), CrystalMouseButton.WheelDown);
        Assert.Equal(0, list.ScrollOffset);
        list.OnIdle(0);
        Assert.Equal(48, list.ScrollOffset);
        list.PointerMove(new PointF(75, 32));
        Assert.Same(cursor, list.ResolveCursor());
        list.PointerDown(new PointF(75, 28), CrystalMouseButton.Left);
        list.PointerMove(new PointF(75, 46));
        list.PointerUp(new PointF(75, 46), CrystalMouseButton.Left);
        Assert.True(list.ScrollOffset > 48);
        Assert.Same(arrangement, list.Arrangement);
    }

    [Fact]
    public void EmbeddedChoiceReadsPolicyAfterProgrammaticChangesAndReacquisition()
    {
        var policy = new CrystalListSelection(multiple: true);
        var source = new CrystalListSource();
        using var list = Make(source, 80, 32);
        list.Selection = policy;
        bool eligible = true;
        int acquired = 0, released = 0, activations = 0;
        CrystalListSelectableItem item = null!;
        item = CrystalListItem.CreateSelectable(LayoutFulfillment.FixedHeight(32), () => eligible,
            () =>
            {
                acquired++;
                var button = new CrystalButton();
                button.Activated += _ => { activations++; list.ToggleChoose(item); };
                button.DrawFrame = (canvas, _) =>
                {
                    using var paint = new SKPaint { Color = policy.IsChosen(item) ? SKColors.Lime : SKColors.White };
                    canvas.DrawCircle(12, 12, 4, paint);
                };
                return button;
            },
            button =>
            {
                var layout = new LayoutParticipant((owner, offer, _) => [new(owner, offer, "Choice row")],
                    (_, at) => button.Bounds = new RectangleF(at.X, at.Y, 24, 24));
                return new(layout, button.OnDraw, button, button);
            }, button => { released++; button.Dispose(); });
        var other = Item(120);
        source.ReplaceAll([item, other]);
        list.CurrentItem = other;
        using var bitmap = new SKBitmap(80, 32);
        using var canvas = new SKCanvas(bitmap);
        SKColor Marker()
        {
            canvas.Clear(SKColors.Black);
            list.OnDraw(canvas);
            return bitmap.GetPixel(12, 12);
        }

        Assert.Equal(SKColors.White, Marker());
        policy.Choose(item);
        Assert.Same(other, list.CurrentItem);
        Assert.Equal(SKColors.Lime, Marker());
        policy.ClearSelection();
        Assert.Equal(SKColors.White, Marker());
        Assert.Same(other, list.CurrentItem);

        void Activate()
        {
            var point = new PointF(12, 12);
            list.PointerDown(point, CrystalMouseButton.Left);
            list.PointerUp(point, CrystalMouseButton.Left);
        }

        Activate();
        Assert.Equal(1, activations);
        Assert.Same(item, list.CurrentItem);
        Assert.Equal(SKColors.Lime, Marker());
        list.ScrollTo(32);
        Assert.Equal(1, released);
        policy.ClearSelection();
        policy.Choose(item);
        Assert.Equal(1, acquired);
        list.ScrollTo(0);
        Assert.Equal(2, acquired);
        Assert.Equal(SKColors.Lime, Marker());
        Assert.Null(list.FocusedChild);

        eligible = false;
        policy.ClearSelection();
        policy.Choose(item);
        Activate();
        Assert.Equal(2, activations);
        Assert.False(policy.IsChosen(item));
        Assert.Equal(SKColors.White, Marker());
    }

    [Fact]
    public void BorrowedEditorConsumesWheelUntilItsScrollLimit()
    {
        using var editor = new CrystalTextEditor(RectangleF.Empty)
        {
            Options = new() { MultiLine = true },
            Text = string.Join("\n", Enumerable.Repeat("Editor row", 40))
        };
        var item = CrystalListItem.Borrow(LayoutFulfillment.FixedHeight(90), editor);
        using var list = Make(new([item, Item(200)]), 160, 90);
        var point = new PointF(8, 8);
        editor.ScrollBy(0, -10000);
        list.PointerDown(point, CrystalMouseButton.WheelDown);
        list.OnIdle(0);
        Assert.True(editor.ScrollOffset.Y > 0);
        Assert.Equal(0, list.ScrollOffset);

        editor.ScrollBy(0, 10000);
        list.PointerDown(point, CrystalMouseButton.WheelDown);
        Assert.Equal(0, list.ScrollOffset);
        list.OnIdle(1);
        Assert.Equal(48, list.ScrollOffset);
        list.Dispose();
        editor.Text = "Still borrowed";
        Assert.Equal("Still borrowed", editor.Text);
    }

    [Fact]
    public void WheelBatchesRetainCommittedGeometryUntilAnEligibleIdle()
    {
        var acquired = new List<int>();
        var drawn = new List<int>();
        var targets = new Target[50];
        var items = Enumerable.Range(0, targets.Length).Select(index =>
        {
            var target = targets[index] = new Target();
            var layout = new LayoutParticipant((owner, size, _) => [new(owner, size, "Wheel row")],
                (plan, at) => target.Bounds = new RectangleF(at.X, at.Y, plan.Size.Width, plan.Size.Height));
            return new CrystalListItem(LayoutFulfillment.FixedHeight(48), () =>
            {
                acquired.Add(index);
                return new(layout, _ => drawn.Add(index), target);
            }, _ => { });
        }).ToArray();
        using var list = Make(new(items), 80, 96);
        var initial = list.Arrangement;
        var point = new PointF(5, 15);
        list.PointerDown(point, CrystalMouseButton.Left);
        Assert.True(targets[0].Focused);
        list.PointerDown(point, CrystalMouseButton.WheelDown);
        list.PointerDown(point, CrystalMouseButton.WheelDown);
        list.PointerDown(point, CrystalMouseButton.WheelUp);
        using var surface = SKSurface.Create(new SKImageInfo(80, 96));
        list.OnDraw(surface.Canvas);
        Assert.Equal(new[] { 0, 1 }, drawn);
        Assert.Equal(new[] { 0, 1 }, acquired);
        Assert.Equal(0, list.ScrollOffset);
        Assert.True(targets[0].Focused);

        list.OnIdle(1);
        Assert.Equal(48, list.ScrollOffset);
        Assert.Equal(new[] { 0, 1, 2 }, acquired);
        Assert.False(targets[0].Focused);
        Assert.Equal(1, targets[0].Cancellations);

        for (int i = 0; i < 10; i++) list.PointerDown(point, CrystalMouseButton.WheelDown);
        list.OnIdle(1.01);
        Assert.Equal(48, list.ScrollOffset);
        list.OnIdle(1.02);
        Assert.Equal(528, list.ScrollOffset);
        Assert.Equal(new[] { 0, 1, 2, 11, 12 }, acquired);
        Assert.Same(initial, list.Arrangement);
        list.PointerDown(point, CrystalMouseButton.Left);
        Assert.True(targets[11].Focused);
    }

    [Fact]
    public void ThumbCommitsLatestSampleAndReleaseEndpointWithoutIntermediateLeases()
    {
        int acquired = 0;
        var rows = Enumerable.Range(0, 100).Select(_ =>
            new CrystalListItem(LayoutFulfillment.FixedHeight(24), () =>
            {
                acquired++;
                return new(LayoutFulfillment.FixedSize((10, 10)));
            }, _ => { })).ToArray();
        using var list = Make(new(rows), 80, 100);
        SKRect thumb = default;
        list.ScrollBarStyle = list.ScrollBarStyle with { Draw = (_, visual) => thumb = visual.Thumb };
        using var surface = SKSurface.Create(new SKImageInfo(80, 100));
        list.OnDraw(surface.Canvas);
        float travel = 100 - thumb.Height;
        var grab = new PointF(75, thumb.MidY);
        list.PointerDown(grab, CrystalMouseButton.Left);
        int before = acquired;
        int redraws = 0;
        list.RedrawRequested += () =>
        {
            redraws++;
            list.OnDraw(surface.Canvas);
        };
        list.PointerMove(new PointF(grab.X, grab.Y + travel * .2f));
        list.PointerMove(new PointF(grab.X, grab.Y + travel * .6f));
        Assert.Equal(0, list.ScrollOffset);
        Assert.Equal(before, acquired);
        Assert.Equal(0, redraws);
        list.OnIdle(1);
        Assert.InRange(list.ScrollOffset, 1379.9f, 1380.1f);
        Assert.Equal(1, redraws);
        Assert.InRange(thumb.Top, travel * .6f - .01f, travel * .6f + .01f);
        list.PointerMove(new PointF(grab.X, grab.Y + travel * .3f));
        list.PointerUp(new PointF(grab.X, grab.Y + travel * .9f), CrystalMouseButton.Left);
        Assert.InRange(list.ScrollOffset, 2069.9f, 2070.1f);
        Assert.InRange(acquired - before, 8, 10);
        list.OnIdle(2);
        Assert.InRange(list.ScrollOffset, 2069.9f, 2070.1f);
    }

    [Fact]
    public void PendingInputIsDiscardedOnReflowProgrammaticScrollAndDisposal()
    {
        var rows = Enumerable.Range(0, 30).Select(_ => Item(24)).ToArray();
        var source = new CrystalListSource(rows);
        using var list = Make(source, 80, 100);
        var point = new PointF(5, 5);
        void Wheel() => list.PointerDown(point, CrystalMouseButton.WheelDown);
        Wheel();
        list.ScrollBy(12);
        list.OnIdle(1);
        Assert.Equal(12, list.ScrollOffset);
        Wheel();
        Assert.True(list.Reveal(rows[1]));
        list.OnIdle(2);
        Assert.Equal(12, list.ScrollOffset);
        Wheel();
        source.Move(1, 2);
        list.OnIdle(3);
        Assert.Equal(12, list.ScrollOffset);
        Wheel();
        list.Bounds = new RectangleF(0, 0, 80, 90);
        list.OnIdle(4);
        Assert.Equal(12, list.ScrollOffset);
        Wheel();
        rows[4].InvalidateLayout();
        list.OnIdle(5);
        Assert.Equal(12, list.ScrollOffset);

        list.ScrollTo(0);
        list.PointerDown(new PointF(75, 5), CrystalMouseButton.Left);
        list.PointerMove(new PointF(75, 40));
        list.CancelPointerCapture();
        list.OnIdle(6);
        Assert.Equal(0, list.ScrollOffset);

        Wheel();
        list.Strategy = new LinearCollectionLayout(LayoutOrientation.Horizontal);
        list.OnIdle(7);
        Assert.Equal(0, list.ScrollOffset);
        list.Strategy = new LinearCollectionLayout(LayoutOrientation.Vertical);
        Wheel();
        list.Dispose();
        list.OnIdle(8);
        Assert.Equal(0, list.RealizedCount);
        Assert.Equal(0, list.ScrollOffset);
    }

    [Fact]
    public void PresentationUsesTheLogicalAcceptedRegionInsideMargins()
    {
        RectangleF arranged = default;
        var logical = LayoutFulfillment.FixedSize((30, 24));
        var presentation = new LayoutParticipant((owner, offer, _) =>
        {
            Assert.Equal((30f, 24f), offer);
            return [new(owner, (12, 9), "Presentation")];
        }, (plan, at) => arranged = new RectangleF(at.X, at.Y, plan.Size.Width, plan.Size.Height));
        var item = CrystalListItem.Borrow(logical, new CrystalPresentation(presentation));
        item.CollectionLayout = new(logical, new LayoutMargins(5, 2, 7, 4), LayoutAlignment.End,
            Orientation: LayoutOrientation.Vertical);
        using var list = Make(new([item]), 80, 80);
        Assert.Equal(new CollectionBounds(0, 0, 80, 30), list.Arrangement![0].Bounds);
        Assert.Same(logical, list.Arrangement[0].Accepted?.Proposition.Participant);
        Assert.Equal(new RectangleF(43, 2, 12, 9), arranged);
        item.CollectionLayout = item.CollectionLayout with { CrossAlignment = LayoutAlignment.Start };
        Assert.Equal(new RectangleF(5, 2, 12, 9), arranged);
    }

    private static readonly CrystalListStyle Bare = CrystalListStyle.Default with { Padding = SizeF.Empty };
    private static CrystalList Make(CrystalListSource source, int width, int height) => new(source)
    {
        Style = Bare,
        Strategy = new LinearCollectionLayout(LayoutOrientation.Vertical, unfulfilledExtent: 18),
        Bounds = new RectangleF(0, 0, width, height)
    };

    private static CrystalListItem Item(float height = 20) => CrystalListItem.Borrow(LayoutFulfillment.FixedHeight(height),
        new CrystalPresentation(LayoutFulfillment.FixedSize((10, 10))));

    private sealed class Selectable(bool eligible) : CrystalListItem(LayoutFulfillment.FixedHeight(20),
        () => throw new InvalidOperationException("No presentation expected"), _ => { }), ICrystalListSelectable
    {
        public bool CanChoose => eligible;
    }

    private sealed class Target : ICrystalInteractionTarget, ICrystalInvalidation, ICrystalCursor
    {
        public RectangleF Bounds { get; set; }
        public bool Focused { get; private set; }
        public PointF? Press { get; private set; }
        public int Cancellations { get; private set; }
        public int Releases { get; private set; }
        public KeyCode? LastKey { get; private set; }
        public ICrystalCursor? Cursor { get; set; }
        public event Action? LayoutChanged;
        public event Action? RedrawRequested;
        public event Action? CursorChanged { add { } remove { } }
        public CrystalCursorKind CursorKind => Cursor?.CursorKind ?? CrystalCursorKind.None;
        public ICrystalCursor? ResolveCursor() => Cursor;
        public CrystalCursor GetStandardCursor() => Cursor!.GetStandardCursor();
        public (PixData pix, int hot_x, int hot_y) GetCustomCursor() => Cursor!.GetCustomCursor();
        public void ChangeLayout() => LayoutChanged?.Invoke();
        public void Redraw() => RedrawRequested?.Invoke();
        public void SetFocus(bool focused) => Focused = focused;
        public void CancelPointerCapture() => Cancellations++;
        public void PointerDown(PointF position, CrystalMouseButton button) => Press = position;
        public void PointerUp(PointF position, CrystalMouseButton button) => Releases++;
        public void PointerMove(PointF position) { }
        public void OnIdle(double timeSeconds) { }
        public void KeyDown(KeyCode key, bool shift, bool control) => LastKey = key;
        public void TextInput(string text) { }
    }
}
