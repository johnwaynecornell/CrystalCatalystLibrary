using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using SkiaSharp;

namespace CrystalSkia.net;

public enum TabHeaderPlacement { Top, Bottom, Left, Right }

/// <summary>Single-selection notebook composed from a virtualized CrystalList header and a separate content host.</summary>
public sealed class CrystalTabs : IDisposable
{
    private readonly ICrystalTabSource source;
    private readonly CrystalListSource headerSource = new();
    private readonly Dictionary<ICrystalTabItem, HeaderAdapter> adapters = new(ReferenceEqualityComparer.Instance);
    private readonly CrystalList headers;
    private readonly CrystalLayoutHost contentHost;
    private readonly SelectionPolicy policy;
    private ICrystalTabItem[] items = [];
    private ICrystalTabItem? selected, requested, contentOwner;
    private CrystalPresentation? content;
    private bool busy, pending, hasRequest, revealPending, disposed, disposePending;
    private SizeF previousHeaderSize;
    private TabHeaderPlacement placement;

    public CrystalTabs(ICrystalTabSource source, TabHeaderPlacement placement = TabHeaderPlacement.Top)
    {
        this.source = source ?? throw new ArgumentNullException(nameof(source));
        ValidatePlacement(placement);
        this.placement = placement;
        policy = new(this);
        headers = new(headerSource) { Strategy = HeaderStrategy(), Selection = policy, ScrollBarExtent = 8 };
        contentHost = new(new LayoutParticipant(SuggestContent, ArrangeChildren));
        Host = new(new LayoutParticipant(Suggest, Arrange));
        Host.Bind(headers);
        Host.Bind(contentHost);
        source.CollectionChanged += SourceChanged;
        try { SourceChanged(); }
        catch { Dispose(); throw; }
    }

    public CrystalLayoutHost Host { get; }
    public ICrystalTabItem? SelectedItem => selected;
    public event Action? SelectionChanged;
    /// <summary>Notification of an acquisition failure. Logical selection remains valid; select again to retry content.</summary>
    public event Action<ICrystalTabItem, Exception>? PresentationFailed;

    public TabHeaderPlacement Placement
    {
        get => placement;
        set
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            ValidatePlacement(value);
            if (placement == value) return;
            placement = value;
            headers.Bounds = RectangleF.Empty;
            headers.Strategy = HeaderStrategy();
            revealPending = true;
            Host.InvalidateLayout();
        }
    }

    public CrystalListStyle HeaderStyle { get => headers.Style; set => headers.Style = value; }
    public CrystalScrollBarStyle ScrollBarStyle { get => headers.ScrollBarStyle; set => headers.ScrollBarStyle = value; }
    public Action<SKCanvas, CrystalListItemVisual>? DrawHeaderBackground { get => headers.DrawItemBackground; set => headers.DrawItemBackground = value; }
    public Action<SKCanvas, CrystalListItemVisual>? DrawHeaderOverlay { get => headers.DrawItemOverlay; set => headers.DrawItemOverlay = value; }
    public SKColor ContentBackground { get => contentHost.Background; set => contentHost.Background = value; }
    public RectangleF HeaderBounds => headers.Bounds;
    public RectangleF ContentBounds => contentHost.Bounds;
    public float HeaderScrollOffset => headers.ScrollOffset;
    public int RealizedHeaderCount => headers.RealizedCount;
    public void ScrollHeaders(float offset) => headers.ScrollTo(offset);

    private bool Horizontal => placement is TabHeaderPlacement.Top or TabHeaderPlacement.Bottom;
    private static void ValidatePlacement(TabHeaderPlacement value)
    {
        if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value));
    }
    private LinearCollectionLayout HeaderStrategy() => new(Horizontal ? LayoutOrientation.Horizontal : LayoutOrientation.Vertical,
        spacing: 2, unfulfilledExtent: 0);

    public void Select(ICrystalTabItem item)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentNullException.ThrowIfNull(item);
        if (!source.Items.Any(x => ReferenceEquals(x, item))) throw new ArgumentException("Tab is not in the source.", nameof(item));
        requested = item;
        hasRequest = true;
        SourceChanged();
    }

    /// <summary>Navigate logically, wrapping at either end; independent of header realization.</summary>
    public bool SelectRelative(int delta)
    {
        if (items.Length == 0 || delta == 0) return false;
        int index = Array.FindIndex(items, x => ReferenceEquals(x, selected));
        int next = (int)(((long)index + delta) % items.Length + items.Length) % items.Length;
        Select(items[next]);
        return true;
    }

    private void SourceChanged()
    {
        if (disposed) return;
        pending = true;
        if (busy) return;
        busy = true;
        try
        {
            int passes = 0;
            while (pending && !disposePending)
            {
                if (++passes > 32) throw new InvalidOperationException("Tab callbacks repeatedly changed selection or membership.");
                pending = false;
                Reconcile();
            }
        }
        finally
        {
            busy = false;
            if (disposePending) Dispose();
        }
    }

    private void Reconcile()
    {
        var next = source.Items.ToArray();
        var unique = new HashSet<ICrystalTabItem>(ReferenceEqualityComparer.Instance);
        foreach (var item in next)
            if (item is null || item.HeaderLayout is null || !unique.Add(item))
                throw new ArgumentException("Tab source must supply reference-unique items with header layouts.");
        var old = selected;
        int oldIndex = Array.FindIndex(items, x => ReferenceEquals(x, old));
        var target = hasRequest && requested is { } wanted && unique.Contains(wanted) ? wanted :
            old is not null && unique.Contains(old) ? old :
            next.Length == 0 ? null : next[Math.Clamp(oldIndex, 0, next.Length - 1)];
        bool explicitRequest = hasRequest;
        hasRequest = false;
        requested = null;
        bool membershipChanged = !items.SequenceEqual(next, ReferenceEqualityComparer.Instance);
        if (membershipChanged)
        {
            foreach (var item in next)
                if (!adapters.ContainsKey(item)) adapters.Add(item, new(this, item));
            items = next;
            headerSource.ReplaceAll(next.Select(x => adapters[x]));
            foreach (var item in adapters.Keys.Where(x => !unique.Contains(x)).ToArray()) adapters.Remove(item);
        }
        bool changed = !ReferenceEquals(old, target);
        selected = target;
        if (changed || (target is not null && content is null))
        {
            WithdrawContent();
            if (target is not null) AcquireContent(target);
            contentHost.InvalidateLayout();
        }
        if (changed || membershipChanged || explicitRequest)
        {
            revealPending = true;
            RevealSelected();
        }
        if (changed)
        {
            policy.Notify();
            SelectionChanged?.Invoke();
        }
    }

    private void AcquireContent(ICrystalTabItem owner)
    {
        CrystalPresentation? acquired = null;
        try
        {
            acquired = owner.AcquireContent() ?? throw new InvalidOperationException("No tab content presentation supplied.");
            if (acquired.Layout is null || ReferenceEquals(acquired.Layout, Host.Layout) ||
                ReferenceEquals(acquired.Layout, contentHost.Layout) || ReferenceEquals(acquired.Target, Host))
                throw new InvalidOperationException("A content presentation must have its own layout.");
            contentHost.Bind(acquired.Layout, acquired.Draw, acquired.Target, acquired.Invalidation);
            content = acquired;
            contentOwner = owner;
        }
        catch (Exception error)
        {
            if (acquired is not null)
                try { owner.ReleaseContent(acquired); }
                catch (Exception cleanup) { error = new AggregateException(error, cleanup); }
            PresentationFailed?.Invoke(owner, error);
        }
    }

    private void WithdrawContent()
    {
        if (content is not { } departing) return;
        var owner = contentOwner!;
        content = null;
        contentOwner = null;
        try { contentHost.Unbind(departing.Layout); }
        finally { owner.ReleaseContent(departing); }
    }

    private IEnumerable<LayoutProposition> SuggestContent(LayoutParticipant owner, (float Width, float Height) size, LayoutOrientation orientation)
    {
        var plan = content?.Layout.Suggest(size).FirstOrDefault();
        yield return new(owner, size, "Tab content", orientation, plan is null ? [] : [new(plan, (0, 0))]);
    }

    private IEnumerable<LayoutProposition> Suggest(LayoutParticipant owner, (float Width, float Height) size, LayoutOrientation orientation)
    {
        float cross = Horizontal ? Math.Min(46, size.Height / 2) : Math.Min(180, size.Width / 2);
        if (items.Length == 0) cross = 0;
        var headerSize = Horizontal ? (size.Width, cross) : (cross, size.Height);
        var contentSize = Horizontal ? (size.Width, size.Height - cross) : (size.Width - cross, size.Height);
        var headerAt = placement switch { TabHeaderPlacement.Bottom => (0f, contentSize.Item2), TabHeaderPlacement.Right => (contentSize.Item1, 0f), _ => (0f, 0f) };
        var contentAt = placement switch { TabHeaderPlacement.Top => (0f, cross), TabHeaderPlacement.Left => (cross, 0f), _ => (0f, 0f) };
        yield return new(owner, size, "CrystalTabs", orientation,
            [new(headers.Layout.Suggest(headerSize).Single(), headerAt),
             new(contentHost.Layout.Suggest(contentSize).Single(), contentAt)]);
    }

    private void Arrange(LayoutProposition plan, (float X, float Y) at)
    {
        ArrangeChildren(plan, at);
        if (previousHeaderSize != headers.Bounds.Size) { previousHeaderSize = headers.Bounds.Size; revealPending = true; }
        RevealSelected();
    }
    private static void ArrangeChildren(LayoutProposition plan, (float X, float Y) at)
    {
        foreach (var slot in plan.Children)
            slot.Proposition.Participant.Arrange(slot.Proposition, (at.X + slot.Offset.X, at.Y + slot.Offset.Y));
    }
    private void RevealSelected()
    {
        if (!revealPending || selected is null || !adapters.TryGetValue(selected, out var adapter) ||
            headers.ViewportExtent <= 0 || headers.Arrangement?.Count != items.Length) return;
        // List membership can be deferred during pointer callbacks. Retry on layout.
        if (headers.Reveal(adapter))
        {
            revealPending = false;
            headers.CurrentItem = adapter;
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        if (busy) { disposePending = true; return; }
        disposed = true;
        source.CollectionChanged -= SourceChanged;
        try { Host.Dispose(); }
        finally
        {
            try { WithdrawContent(); }
            finally
            {
                try { contentHost.Dispose(); }
                finally { headers.Dispose(); adapters.Clear(); items = []; selected = null; }
            }
        }
    }

    private sealed class HeaderAdapter(CrystalTabs tabs, ICrystalTabItem item) : ICrystalListSelectable
    {
        public ICrystalTabItem Item => item;
        public ILayoutParticipant Layout => item.HeaderLayout;
        public bool CanChoose => true;
        public event Action? LayoutChanged { add => item.HeaderLayoutChanged += value; remove => item.HeaderLayoutChanged -= value; }
        private CrystalPresentation? fallback;
        public CrystalPresentation Acquire()
        {
            try { return item.AcquireHeader() ?? throw new InvalidOperationException("No tab header presentation supplied."); }
            catch (Exception error)
            {
                tabs.PresentationFailed?.Invoke(item, error);
                var layout = new LayoutParticipant((o, size, _) => [new(o, size, "Unavailable header")], (_, _) => { });
                return fallback = new(layout);
            }
        }
        public void Release(CrystalPresentation presentation)
        {
            if (ReferenceEquals(fallback, presentation)) fallback = null;
            else item.ReleaseHeader(presentation);
        }
    }

    private sealed class SelectionPolicy(CrystalTabs tabs) : ICrystalListSelection
    {
        public IEnumerable<ICrystalListSelectable> Selections => tabs.selected is { } selected && tabs.adapters.TryGetValue(selected, out var adapter) ? [adapter] : [];
        public bool IsChosen(ICrystalListSelectable item) => item is HeaderAdapter a && ReferenceEquals(a.Item, tabs.selected);
        public void Choose(ICrystalListSelectable item) { if (item is HeaderAdapter a) tabs.Select(a.Item); }
        public void ToggleChoose(ICrystalListSelectable item) => Choose(item); // Selected tab cannot be toggled off.
        public void UnChoose(ICrystalListSelectable item) { }
        public void ClearSelection() { }
        public event Action? SelectionChanged;
        public void Notify() => SelectionChanged?.Invoke();
    }
}
