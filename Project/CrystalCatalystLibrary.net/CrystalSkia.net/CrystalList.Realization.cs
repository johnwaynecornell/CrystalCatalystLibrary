using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalLayout;

namespace CrystalSkia.net;

public sealed partial class CrystalList
{
    private sealed class Realization(ICrystalListItem item, CrystalPresentation presentation)
    {
        public ICrystalListItem Item { get; } = item;
        public CrystalPresentation Presentation { get; } = presentation;
        public ICrystalInvalidation? Source => Presentation.Invalidation ?? Presentation.Target as ICrystalInvalidation;
        public Action? LayoutChanged { get; set; }
        public LayoutProposition? Plan { get; set; }
        public SizeF Offer { get; set; }
        public bool Dirty { get; set; } = true;
        public bool Registered { get; set; }
        public RectangleF Bounds { get; set; }
        public RectangleF Clip { get; set; }
    }

    private sealed record VisibleItem(CollectionPlacement Slot, ICrystalListItem Item, Realization? Entry);
    private readonly Dictionary<ICrystalListItem, Realization> realized = new(ReferenceEqualityComparer.Instance);
    private VisibleItem[] visible = [];
    private bool disposePending;

    private void ReconcileVisible()
    {
        visibleDirty = false;
        UpdateBar();
        if (arrangement is null) return;
        var region = Horizontal
            ? new CollectionBounds(offset, crossOffset, Limit((double)offset + viewport.Width, arrangement.ContentSize.Width), Limit((double)crossOffset + viewport.Height, arrangement.ContentSize.Height))
            : new CollectionBounds(crossOffset, offset, Limit((double)crossOffset + viewport.Width, arrangement.ContentSize.Width), Limit((double)offset + viewport.Height, arrangement.ContentSize.Height));
        var slots = arrangement.Intersecting(region).ToArray();
        var wanted = new HashSet<ICrystalListItem>(ReferenceEqualityComparer.Instance);
        foreach (var slot in slots)
        {
            if (slot.Index < 0 || slot.Index >= items.Length ||
                !ReferenceEquals(slot.Child.Participant, children[slot.Index].Participant))
                throw new InvalidOperationException("A collection slot must describe the corresponding logical item.");
            if (slot.Accepted is { } accepted)
            {
                if (!ReferenceEquals(accepted.Proposition.Participant, slot.Child.Participant) || !accepted.Proposition.IsCurrent)
                    throw new InvalidOperationException("An accepted collection placement must be current and belong to the logical item.");
                wanted.Add(items[slot.Index]);
            }
        }

        // No outstanding callback can draw a departing presentation once withdrawal begins.
        visible = [];
        WithdrawWhere(entry => !wanted.Contains(entry.Item));
        var next = new List<VisibleItem>(slots.Length);
        foreach (var slot in slots)
        {
            var item = items[slot.Index];
            Realization? entry = null;
            if (slot.Accepted is { } accepted)
            {
                bool created = !realized.TryGetValue(item, out entry);
                if (created) entry = Acquire(item);
                try { Position(entry!, slot, accepted); }
                catch (Exception error)
                {
                    if (created)
                    {
                        try { Withdraw(entry!); }
                        catch (Exception cleanup) { throw new AggregateException(error, cleanup); }
                    }
                    throw;
                }
            }
            next.Add(new(slot, item, entry));
        }
        visible = next.ToArray();
        RefreshPointer();
    }

    private static float Limit(double candidate, float extent) => (float)Math.Min(candidate, extent);

    private Realization Acquire(ICrystalListItem item)
    {
        var presentation = item.Acquire() ?? throw new InvalidOperationException("An item returned a null presentation.");
        var entry = new Realization(item, presentation);
        try
        {
            if (presentation.Layout is null || ReferenceEquals(presentation.Layout, layout) ||
                ReferenceEquals(presentation.Target, this))
                throw new InvalidOperationException("A presentation needs its own layout and cannot be its containing list.");
            realized.Add(item, entry);
            if (entry.Source is { } source)
            {
                entry.LayoutChanged = () =>
                {
                    entry.Dirty = true;
                    visibleDirty = true;
                    RequestRedraw();
                };
                source.LayoutChanged += entry.LayoutChanged;
                source.RedrawRequested += RequestRedraw;
            }
            return entry;
        }
        catch (Exception error)
        {
            try { Withdraw(entry); }
            catch (Exception cleanup) { throw new AggregateException(error, cleanup); }
            throw;
        }
    }

    private void Position(Realization entry, CollectionPlacement slot, LayoutPlacement accepted)
    {
        var offer = new SizeF(accepted.Proposition.Size.Width, accepted.Proposition.Size.Height);
        var location = Local(accepted.Location.X, accepted.Location.Y);
        bool negotiate = entry.Dirty || entry.Offer != offer || entry.Plan is { IsCurrent: false };
        if (negotiate)
        {
            entry.Dirty = false;
            entry.Offer = offer;
            entry.Plan = SuggestPresentation(entry.Presentation.Layout, offer);
        }

        RectangleF previous = entry.Bounds;
        entry.Bounds = entry.Plan is { } plan
            ? new RectangleF(location, new SizeF(plan.Size.Width, plan.Size.Height))
            : RectangleF.Empty;
        entry.Clip = RectangleF.Intersect(RectangleF.Intersect(entry.Bounds, SlotBounds(slot.Bounds)), viewport);
        if (entry.Plan is { } next && (negotiate || previous != entry.Bounds))
            new LayoutPlacement(next, (location.X, location.Y)).Arrange();

        if (entry.Presentation.Target is { } target)
        {
            bool active = entry.Clip.Width > 0 && entry.Clip.Height > 0 &&
                target.Bounds.Width > 0 && target.Bounds.Height > 0 && entry.Clip.IntersectsWith(target.Bounds);
            if (active && !entry.Registered)
            {
                input.Add(target, point => entry.Clip.Contains(point));
                entry.Registered = true;
            }
            else if (!active && entry.Registered)
            {
                entry.Registered = false;
                input.Remove(target);
            }
        }
    }

    private static LayoutProposition? SuggestPresentation(ILayoutParticipant layout, SizeF offer)
    {
        foreach (var candidate in layout.Suggest((offer.Width, offer.Height)))
        {
            if (!ReferenceEquals(candidate.Participant, layout) || !candidate.IsCurrent)
                throw new InvalidOperationException("A presentation proposed a foreign or expired layout.");
            if (candidate.Size.Width <= offer.Width && candidate.Size.Height <= offer.Height)
                return candidate;
        }
        return null;
    }

    private PointF Local(float x, float y) =>
        new(viewport.X + (x - (Horizontal ? offset : crossOffset)), viewport.Y + (y - (Horizontal ? crossOffset : offset)));

    private RectangleF SlotBounds(CollectionBounds slot) =>
        new(Local(slot.Left, slot.Top), new SizeF(slot.Width, slot.Height));

    private void WithdrawWhere(Predicate<Realization> predicate)
    {
        List<Exception>? failures = null;
        foreach (var entry in realized.Values.Where(entry => predicate(entry)).ToArray())
        {
            try { Withdraw(entry); }
            catch (Exception error) { (failures ??= []).Add(error); }
        }
        if (failures is not null) throw new AggregateException(failures);
    }

    private void Withdraw(Realization entry)
    {
        realized.Remove(entry.Item);
        try
        {
            if (entry.Registered && entry.Presentation.Target is { } target)
            {
                entry.Registered = false;
                input.Remove(target);
            }
        }
        finally
        {
            if (entry.Source is { } source && entry.LayoutChanged is { } changed)
            {
                source.LayoutChanged -= changed;
                source.RedrawRequested -= RequestRedraw;
            }
            entry.Item.Release(entry.Presentation);
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        if (busy) { disposePending = true; return; }
        disposed = true;
        DiscardInteractiveScroll();
        layout.Invalidate();
        source.CollectionChanged -= InvalidateMembership;
        foreach (var item in items) item.LayoutChanged -= InvalidateArrangement;
        if (selection is not null) selection.SelectionChanged -= RequestRedraw;
        visible = [];
        arrangement = null;
        current = null;
        rangeAnchor = null;
        lastClick = null;
        items = [];
        children = [];
        indices.Clear();
        input.CursorChanged -= RequestCursor;
        try { WithdrawWhere(_ => true); }
        finally
        {
            input.Remove(bar);
            bar.ScrollRequested = null;
            bar.RedrawRequested -= RequestRedraw;
            bar.Dispose();
            input.Remove(crossBar);
            crossBar.ScrollRequested = null;
            crossBar.RedrawRequested -= RequestRedraw;
            crossBar.Dispose();
            cursor.Changed -= RequestCursor;
            cursor.Dispose();
            CursorChanged?.Invoke();
            LayoutChanged?.Invoke();
        }
    }
}
