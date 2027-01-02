using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using SkiaSharp;

namespace CrystalSkia.net;

/// <summary>A viewport over logical collection allocations with on-demand graphical presentations.</summary>
public sealed partial class CrystalList : ICrystalSkia, ICrystalInteractionTarget, ICrystalCursor,
    ICrystalInvalidation, IDisposable, ICrystalContextTarget, ICrystalCollectionFocusScope
{
    private readonly LayoutParticipant layout;
    private readonly CrystalInteraction input = new();
    private readonly CrystalScrollBar bar = new(RectangleF.Empty);
    private readonly CrystalScrollBar crossBar = new(RectangleF.Empty);
    private readonly CrystalCursorSlot cursor = new();
    private readonly Dictionary<ICrystalListItem, int> indices = new(ReferenceEqualityComparer.Instance);
    private ICrystalListSource source;
    private ICollectionLayoutStrategy strategy = new LinearCollectionLayout(LayoutOrientation.Vertical, unfulfilledExtent: 24);
    private ICrystalListItem[] items = [];
    private LayoutChild[] children = [];
    private ICollectionArrangement? arrangement;
    private RectangleF bounds, viewport;
    private PointF? pointer;
    private const double ScrollInterval = 1.0 / 60;
    private float offset, crossOffset, minimumCrossExtent;
    private float? requestedOffset;
    private bool requestFromBar;
    private double? lastInteractiveCommit;
    private float barExtent = 12;
    private bool arranged, focused, disposed, busy;
    private bool membershipDirty = true, arrangementDirty = true, visibleDirty = true;
    private bool redrawPending, cursorPending;

    public CrystalList(ICrystalListSource source)
    {
        this.source = source ?? throw new ArgumentNullException(nameof(source));
        ReadItems(source);
        layout = new((owner, offer, _) => disposed ? [] : [new(owner, offer, "Crystal list")],
            (plan, at) => Bounds = new RectangleF(at.X, at.Y, plan.Size.Width, plan.Size.Height));
        source.CollectionChanged += InvalidateMembership;
        input.Add(bar);
        input.Add(crossBar);
        input.CursorChanged += RequestCursor;
        cursor.Changed += RequestCursor;
        bar.ScrollRequested = OnBarScrollRequested;
        bar.RedrawRequested += RequestRedraw;
        crossBar.ScrollRequested = normalized => CommitCrossScroll(normalized * MaxCrossOffset);
        crossBar.RedrawRequested += RequestRedraw;
        Flush();
    }

    public ILayoutParticipant Layout => layout;
    public event Action? LayoutChanged;
    public event Action? RedrawRequested;
    public event Action? CursorChanged;

    public ICrystalListSource Source
    {
        get => source;
        set
        {
            ThrowIfDisposed();
            ArgumentNullException.ThrowIfNull(value);
            if (ReferenceEquals(source, value)) return;
            ReadItems(value); // Validate before replacing subscriptions.
            source.CollectionChanged -= InvalidateMembership;
            source = value;
            source.CollectionChanged += InvalidateMembership;
            InvalidateMembership();
        }
    }

    public ICollectionLayoutStrategy Strategy
    {
        get => strategy;
        set
        {
            ThrowIfDisposed();
            ArgumentNullException.ThrowIfNull(value);
            if (value.Orientation is not (LayoutOrientation.Vertical or LayoutOrientation.Horizontal))
                throw new ArgumentOutOfRangeException(nameof(value), "A collection must have a main axis.");
            if (ReferenceEquals(strategy, value)) return;
            strategy = value;
            InvalidateArrangement();
        }
    }

    /// <summary>The allocated outer rectangle. The list accepts the entire finite offer.</summary>
    public RectangleF Bounds
    {
        get => bounds;
        set
        {
            ThrowIfDisposed();
            if (!float.IsFinite(value.X) || !float.IsFinite(value.Y) || !float.IsFinite(value.Width) ||
                !float.IsFinite(value.Height) || value.Width < 0 || value.Height < 0 ||
                !float.IsFinite(value.Right) || !float.IsFinite(value.Bottom))
                throw new ArgumentOutOfRangeException(nameof(value));
            bool sizeChanged = !arranged || value.Size != bounds.Size;
            bounds = value;
            arranged = true;
            if (sizeChanged) InvalidateArrangement();
        }
    }

    public bool AcceptsInput => !disposed && arranged && bounds.Width > 0 && bounds.Height > 0;
    public float ScrollOffset => offset;
    public float ContentExtent => arrangement is null ? 0 : Main(arrangement.ContentSize);
    public float ViewportExtent => Main(viewport.Size);
    /// <summary>Optional minimum logical cross-axis offer. Zero retains adaptive single-axis layout.
    /// Overflow can be scrolled independently without changing the collection orientation.</summary>
    public float MinimumCrossExtent
    {
        get => minimumCrossExtent;
        set
        {
            ThrowIfDisposed();
            Measure(value, nameof(value));
            if (minimumCrossExtent == value) return;
            minimumCrossExtent = value;
            InvalidateArrangement();
        }
    }
    public float CrossScrollOffset => crossOffset;
    public float CrossContentExtent => arrangement is null ? 0 : Cross(arrangement.ContentSize);
    public float CrossViewportExtent => Cross((viewport.Width, viewport.Height));
    public RectangleF Viewport => viewport;
    public ICollectionArrangement? Arrangement => arrangement;
    public int RealizedCount => realized.Count;

    public float ScrollBarExtent
    {
        get => barExtent;
        set
        {
            ThrowIfDisposed();
            Measure(value, nameof(value));
            if (barExtent == value) return;
            barExtent = value;
            InvalidateArrangement();
        }
    }

    // Hosts that require a stable item cross extent can budget for the worst
    // case without duplicating the list's padding or overflow policy.
    internal double OuterCrossExtent(float itemCrossExtent)
    {
        float padding = strategy.Orientation == LayoutOrientation.Horizontal
            ? style.Padding.Height : style.Padding.Width;
        return (double)itemCrossExtent + 2.0 * padding + barExtent;
    }

    public CrystalScrollBarStyle ScrollBarStyle { get => bar.Style; set { ThrowIfDisposed(); bar.Style = crossBar.Style = value; } }
    public ICrystalCursor? ScrollBarCursor { get => bar.Cursor; set { CheckCursor(value); bar.Cursor = crossBar.Cursor = value; } }
    public ICrystalCursor? Cursor { get => cursor.Provider; set { CheckCursor(value); cursor.Provider = value; } }
    public CrystalCursorKind CursorKind => ResolveCursor()?.CursorKind ?? CrystalCursorKind.None;
    public ICrystalCursor? ResolveCursor() => disposed ? null : input.ResolveCursor() ?? cursor.Resolve();
    public CrystalCursor GetStandardCursor() => (ResolveCursor() ?? throw new NotSupportedException()).GetStandardCursor();
    public (PixData pix, int hot_x, int hot_y) GetCustomCursor() =>
        (ResolveCursor() ?? throw new NotSupportedException()).GetCustomCursor();

    private void CheckCursor(ICrystalCursor? value)
    {
        ThrowIfDisposed();
        if (ReferenceEquals(value, this)) throw new ArgumentException("A list cannot provide its own cursor.", nameof(value));
    }

    public void ScrollBy(float logicalPixels)
    {
        if (!float.IsFinite(logicalPixels)) throw new ArgumentOutOfRangeException(nameof(logicalPixels));
        ScrollTo((float)Math.Clamp((double)offset + logicalPixels, 0, float.MaxValue));
    }

    public void ScrollTo(float logicalPixels)
    {
        ThrowIfDisposed();
        if (!float.IsFinite(logicalPixels)) throw new ArgumentOutOfRangeException(nameof(logicalPixels));
        Run(() =>
        {
            DiscardInteractiveScroll();
            if (bar.IsDragging) input.CancelCapture();
            CommitScroll(logicalPixels);
        });
    }

    public void ScrollCrossTo(float logicalPixels)
    {
        ThrowIfDisposed();
        if (!float.IsFinite(logicalPixels)) throw new ArgumentOutOfRangeException(nameof(logicalPixels));
        Run(() =>
        {
            if (crossBar.IsDragging) input.CancelCapture();
            CommitCrossScroll(logicalPixels);
        });
    }

    private void CommitCrossScroll(float logicalPixels)
    {
        float next = Math.Clamp(logicalPixels, 0, MaxCrossOffset);
        if (crossOffset == next) return;
        crossOffset = next;
        visibleDirty = true;
        RequestRedraw();
    }

    private void CommitScroll(float logicalPixels)
    {
        float next = Math.Clamp(logicalPixels, 0, MaxOffset);
        if (offset == next) return;
        offset = next;
        visibleDirty = true;
        RequestRedraw();
    }

    private void RequestInteractiveScroll(float logicalPixels, bool fromBar)
    {
        requestedOffset = Math.Clamp(logicalPixels, 0, MaxOffset);
        requestFromBar = fromBar;
    }

    private void CommitInteractiveScroll()
    {
        if (requestedOffset is not float next) return;
        DiscardInteractiveScroll();
        CommitScroll(next);
    }

    private void DiscardInteractiveScroll()
    {
        requestedOffset = null;
        requestFromBar = false;
    }

    public bool Reveal(ICrystalListItem item)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(item);
        if (arrangement is null || !indices.TryGetValue(item, out int index)) return false;
        var slot = arrangement[index].Bounds;
        float start = Start(slot), end = End(slot);
        if (start < offset || (end - start > ViewportExtent && end > (double)offset + ViewportExtent))
            ScrollTo(start);
        else if (end > (double)offset + ViewportExtent) ScrollTo(end - ViewportExtent);
        else ScrollTo(offset);
        return true;
    }

    internal void InvalidateVisual() => RequestRedraw();

    public void InvalidateArrangement()
    {
        ThrowIfDisposed();
        arrangementDirty = true;
        RequestRedraw();
    }

    private void InvalidateMembership()
    {
        membershipDirty = true;
        arrangementDirty = true;
        RequestRedraw();
    }

    private void RequestRedraw() { redrawPending = true; Flush(); }
    private void RequestCursor() { cursorPending = true; Flush(); }

    // Defer reconciliation across author callbacks and router dispatch. A synchronous
    // draw can only see a committed set of visible entries.
    private void Run(Action action)
    {
        if (busy) { action(); return; }
        busy = true;
        try { action(); }
        finally { busy = false; }
        Flush();
    }

    private void Flush()
    {
        if (busy || disposed) return;
        if (disposePending) { Dispose(); return; }
        busy = true;
        try
        {
            int passes = 0;
            while (!disposePending && (membershipDirty || (arranged && (arrangementDirty || visibleDirty))))
            {
                if (++passes > 16) throw new InvalidOperationException("List callbacks repeatedly invalidated the viewport.");
                if (membershipDirty) RefreshMembership();
                if (!arranged) break;
                if (arrangementDirty) ArrangeViewport();
                if (visibleDirty) ReconcileVisible();
            }
        }
        finally { busy = false; }

        if (disposePending) { Dispose(); return; }
        bool notifyCursor = cursorPending, notifyRedraw = redrawPending, notifyCurrent = currentPending;
        cursorPending = redrawPending = currentPending = false;
        if (notifyCursor) CursorChanged?.Invoke();
        if (notifyCurrent && !disposed) CurrentItemChanged?.Invoke();
        if (notifyRedraw && !disposed) RedrawRequested?.Invoke();
    }

    private static ICrystalListItem[] ReadItems(ICrystalListSource source)
    {
        var snapshot = source.Items.ToArray();
        var identities = new HashSet<ICrystalListItem>(ReferenceEqualityComparer.Instance);
        foreach (var item in snapshot)
        {
            ArgumentNullException.ThrowIfNull(item);
            ArgumentNullException.ThrowIfNull(item.Layout);
            if (!identities.Add(item)) throw new ArgumentException("A list source cannot repeat an item identity.", nameof(source));
        }
        return snapshot;
    }

    private void RefreshMembership()
    {
        var next = ReadItems(source);
        membershipDirty = false;
        var previous = items;
        var oldIdentities = new HashSet<ICrystalListItem>(previous, ReferenceEqualityComparer.Instance);
        indices.Clear();
        for (int i = 0; i < next.Length; i++) indices.Add(next[i], i);
        items = next;
        foreach (var item in previous)
            if (!indices.ContainsKey(item)) item.LayoutChanged -= InvalidateArrangement;
        foreach (var item in next)
            if (!oldIdentities.Contains(item)) item.LayoutChanged += InvalidateArrangement;
        if (current is not null && !indices.ContainsKey(current)) SetCurrent(null);
        if (rangeAnchor is not null && !indices.ContainsKey(rangeAnchor)) rangeAnchor = null;
        if (lastClick is not null && !indices.ContainsKey(lastClick)) lastClick = null;
    }

    private void ArrangeViewport()
    {
        arrangementDirty = false;
        visibleDirty = true;
        DiscardInteractiveScroll();
        lastInteractiveCommit = null;
        if (bar.IsDragging || crossBar.IsDragging) input.CancelCapture();
        float px = Math.Min(bounds.Width / 2, style.Padding.Width);
        float py = Math.Min(bounds.Height / 2, style.Padding.Height);
        var interior = new RectangleF(px, py, bounds.Width - 2 * px, bounds.Height - 2 * py);
        children = items.Select(item =>
        {
            var child = item.CollectionLayout;
            if (child is null || !ReferenceEquals(child.Participant, item.Layout))
                throw new InvalidOperationException("A collection child must describe the item's layout participant.");
            return child;
        }).ToArray();
        var activeStrategy = strategy;
        bool horizontal = activeStrategy.Orientation == LayoutOrientation.Horizontal;
        float main = horizontal ? interior.Width : interior.Height;
        float cross = horizontal ? interior.Height : interior.Width;
        // A cross track reduces the main viewport; the main track can in turn
        // expose cross overflow. Reserve monotonically within one arrangement.
        bool usable = main > 0 && cross > 0;
        float minCross = usable ? minimumCrossExtent : 0;
        var next = NegotiateCollection(activeStrategy, Math.Max(cross, minCross));
        bool reserveCross = usable && minCross > cross && barExtent > 0 && main > barExtent;
        bool reserve = usable && (horizontal ? next.ContentSize.Width : next.ContentSize.Height) >
            main - (reserveCross ? barExtent : 0) && barExtent > 0 && cross > barExtent;
        if (reserve)
        {
            float availableCross = cross - barExtent;
            next = NegotiateCollection(activeStrategy, Math.Max(availableCross, minCross));
            reserveCross |= minCross > availableCross && main > barExtent;
        }
        var nextViewport = interior;
        if (reserve)
        {
            if (horizontal) nextViewport.Height -= barExtent; else nextViewport.Width -= barExtent;
        }
        if (reserveCross)
        {
            if (horizontal) nextViewport.Width -= barExtent; else nextViewport.Height -= barExtent;
        }

        bool axisChanged = arrangement is { } previous && previous.Orientation != next.Orientation;
        viewport = nextViewport;
        arrangement = next;
        offset = axisChanged ? 0 : Math.Clamp(offset, 0, MaxOffset);
        crossOffset = axisChanged || !usable ? 0 : Math.Clamp(crossOffset, 0, MaxCrossOffset);
        bar.Orientation = Horizontal ? ScrollBarOrientation.Horizontal : ScrollBarOrientation.Vertical;
        crossBar.Orientation = Horizontal ? ScrollBarOrientation.Vertical : ScrollBarOrientation.Horizontal;
        bar.Bounds = reserve
            ? Horizontal ? new RectangleF(interior.Left, viewport.Bottom, viewport.Width, barExtent)
                : new RectangleF(viewport.Right, interior.Top, barExtent, viewport.Height)
            : RectangleF.Empty;
        crossBar.Bounds = reserveCross
            ? Horizontal ? new RectangleF(viewport.Right, interior.Top, barExtent, viewport.Height)
                : new RectangleF(interior.Left, viewport.Bottom, viewport.Width, barExtent)
            : RectangleF.Empty;
        UpdateBar();
    }

    private ICollectionArrangement NegotiateCollection(ICollectionLayoutStrategy activeStrategy, float cross)
    {
        var result = activeStrategy.Arrange(children, cross);
        if (result.Orientation != activeStrategy.Orientation || result.Count != items.Length ||
            !result.IsCurrent || !float.IsFinite(result.ContentSize.Width) ||
            !float.IsFinite(result.ContentSize.Height) || result.ContentSize.Width < 0 || result.ContentSize.Height < 0)
            throw new InvalidOperationException("The strategy returned an incompatible collection arrangement.");
        return result;
    }

    private void UpdateBar()
    {
        bar.ViewportRatio = !bar.Bounds.IsEmpty && MaxOffset > 0 ? ViewportExtent / ContentExtent : 1;
        bar.Offset = MaxOffset > 0 ? offset / MaxOffset : 0;
        crossBar.ViewportRatio = !crossBar.Bounds.IsEmpty && MaxCrossOffset > 0 ? CrossViewportExtent / CrossContentExtent : 1;
        crossBar.Offset = MaxCrossOffset > 0 ? crossOffset / MaxCrossOffset : 0;
    }

    private void OnBarScrollRequested(float normalized)
    {
        if (bar.IsDragging) RequestInteractiveScroll(normalized * MaxOffset, fromBar: true);
        else
        {
            DiscardInteractiveScroll();
            CommitScroll(normalized * MaxOffset);
        }
    }

    private bool Horizontal => (arrangement?.Orientation ?? strategy.Orientation) == LayoutOrientation.Horizontal;
    private float MaxCrossOffset => minimumCrossExtent > 0 ? Math.Max(0, CrossContentExtent - CrossViewportExtent) : 0;
    private float Cross((float Width, float Height) size) => Horizontal ? size.Height : size.Width;
    private float MaxOffset => Math.Max(0, ContentExtent - ViewportExtent);
    private float Main((float Width, float Height) size) => Horizontal ? size.Width : size.Height;
    private float Main(SizeF size) => Main((size.Width, size.Height));
    private float Start(CollectionBounds slot) => Horizontal ? slot.Left : slot.Top;
    private float End(CollectionBounds slot) => Horizontal ? slot.Right : slot.Bottom;
    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(disposed, this);

    private static void Measure(float value, string parameter)
    {
        if (!float.IsFinite(value) || value < 0) throw new ArgumentOutOfRangeException(parameter);
    }
}
