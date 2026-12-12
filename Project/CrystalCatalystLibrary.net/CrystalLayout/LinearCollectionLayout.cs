using System.Collections;

namespace CrystalLayout;

/// <summary>Arranges variable-size items in source order along a single axis.</summary>
public sealed class LinearCollectionLayout : ICollectionLayoutStrategy
{
    public LinearCollectionLayout(LayoutOrientation orientation, float spacing = 0, float unfulfilledExtent = 0)
    {
        if (orientation is not (LayoutOrientation.Horizontal or LayoutOrientation.Vertical))
            throw new ArgumentOutOfRangeException(nameof(orientation));
        if (!Geometry.Dimension(spacing)) throw new ArgumentOutOfRangeException(nameof(spacing));
        if (!Geometry.Dimension(unfulfilledExtent)) throw new ArgumentOutOfRangeException(nameof(unfulfilledExtent));
        Orientation = orientation;
        Spacing = spacing;
        UnfulfilledExtent = unfulfilledExtent;
    }

    public LayoutOrientation Orientation { get; }
    public float Spacing { get; }

    /// <summary>Allocated main-axis extent for unfulfilled items, inclusive of any margin.</summary>
    public float UnfulfilledExtent { get; }

    public ICollectionArrangement Arrange(IReadOnlyList<LayoutChild> children, float crossExtent)
    {
        ArgumentNullException.ThrowIfNull(children);
        if (!Geometry.Dimension(crossExtent)) throw new ArgumentOutOfRangeException(nameof(crossExtent));

        var snapshot = children.ToArray();
        var placements = new CollectionPlacement[snapshot.Length];
        var revisions = new long?[snapshot.Length];
        bool horizontal = Orientation == LayoutOrientation.Horizontal;
        float main = 0;
        for (int index = 0; index < snapshot.Length; index++)
        {
            var child = snapshot[index];
            ArgumentNullException.ThrowIfNull(child);
            child.Validate();
            revisions[index] = (child.Participant as ILayoutRevisionSource)?.LayoutRevision;

            var margins = child.Margins;
            var (before, crossBefore) = LinearLayout.Axes(margins.Left, margins.Top, horizontal);
            var (after, crossAfter) = LinearLayout.Axes(margins.Right, margins.Bottom, horizontal);
            double innerCross = (double)crossExtent - crossBefore - crossAfter;
            var result = Negotiate(child, innerCross, horizontal);
            float start = main;
            LayoutPlacement? accepted = null;
            if (result.Proposition is { } proposition)
            {
                var (childMain, childCross) = LinearLayout.Axes(proposition.Size.Width, proposition.Size.Height, horizontal);
                double surplus = innerCross - childCross;
                double inset = child.CrossAlignment switch
                {
                    LayoutAlignment.Center => surplus / 2,
                    LayoutAlignment.End => surplus,
                    _ => 0
                };
                float childOrigin = Advance(start, before);
                float crossOrigin = Down(crossBefore + inset);
                accepted = new LayoutPlacement(proposition, LinearLayout.Axes(childOrigin, crossOrigin, horizontal));
                main = Advance(Advance(childOrigin, childMain), after);
            }
            else main = Advance(start, UnfulfilledExtent);

            var bounds = horizontal ? new CollectionBounds(start, 0, main, crossExtent)
                : new CollectionBounds(0, start, crossExtent, main);
            placements[index] = new(index, child, bounds, result.Status, accepted);
            if (index < snapshot.Length - 1) main = Advance(main, Spacing);
        }

        return new Arrangement(Orientation, LinearLayout.Axes(main, crossExtent, horizontal), placements, revisions);
    }

    private static (CollectionFulfillment Status, LayoutProposition? Proposition) Negotiate(
        LayoutChild child, double innerCross, bool horizontal)
    {
        if (innerCross < 0) return (CollectionFulfillment.InsufficientCrossExtent, null);
        if (child.Participant is not ILayoutOfferParticipant participant)
            return (CollectionFulfillment.UnsupportedOffer, null);

        float bound = Down(innerCross);
        var offer = horizontal ? new LayoutOffer(null, bound) : new LayoutOffer(bound, null);
        foreach (var proposition in participant.SuggestOffer(offer, child.Orientation))
            if (LayoutProposition.IsOfferFeasible(proposition, participant, offer, child.Orientation))
                return (CollectionFulfillment.Fulfilled, proposition);
        return (CollectionFulfillment.NoFeasibleProposition, null);
    }

    private static float Down(double value) => (float)value > value ? float.BitDecrement((float)value) : (float)value;

    private static float Advance(float start, float extent)
    {
        if (extent == 0) return start;
        double end = (double)start + extent;
        float rounded = (float)end;
        // Round the boundary upward so a positive extent never disappears or overlaps its neighbor.
        if (rounded < end || rounded == start) rounded = float.BitIncrement(rounded);
        if (!float.IsFinite(rounded))
            throw new OverflowException("The collection exceeds the finite coordinate range.");
        return rounded;
    }

    private sealed class Arrangement : ICollectionArrangement
    {
        private readonly CollectionPlacement[] placements;
        private readonly CollectionPlacement[] queryable;
        private readonly long?[] revisions;
        private readonly bool horizontal;

        public Arrangement(LayoutOrientation orientation, LayoutSize contentSize,
            CollectionPlacement[] placements, long?[] revisions)
        {
            Orientation = orientation;
            ContentSize = contentSize;
            this.placements = placements;
            this.revisions = revisions;
            horizontal = orientation == LayoutOrientation.Horizontal;
            queryable = placements.Where(item => !item.Bounds.IsEmpty).ToArray();
        }

        public LayoutOrientation Orientation { get; }
        public LayoutSize ContentSize { get; }
        public int Count => placements.Length;
        public CollectionPlacement this[int index] => placements[index];

        public bool IsCurrent
        {
            get
            {
                for (int i = 0; i < placements.Length; i++)
                {
                    var item = placements[i];
                    if (item.Child.Participant is ILayoutRevisionSource source && source.LayoutRevision != revisions[i])
                        return false;
                    if (item.Proposition is { IsCurrent: false }) return false;
                }
                return true;
            }
        }

        public CollectionPlacement? FindItem(LayoutPoint point)
        {
            Geometry.ValidatePoint(point, nameof(point));
            var (along, across) = LinearLayout.Axes(point.X, point.Y, horizontal);
            if (across < 0 || across >= CrossExtent) return null;
            int index = FirstEndingAfter(along);
            return index < queryable.Length && Start(queryable[index].Bounds) <= along ? queryable[index] : null;
        }

        public IEnumerable<CollectionPlacement> Intersecting(CollectionBounds region)
        {
            if (region.IsEmpty) yield break;
            var (crossStart, crossEnd) = horizontal ? (region.Top, region.Bottom) : (region.Left, region.Right);
            if (crossEnd <= 0 || crossStart >= CrossExtent) yield break;
            float finish = End(region);
            for (int index = FirstEndingAfter(Start(region)); index < queryable.Length; index++)
            {
                var item = queryable[index];
                if (Start(item.Bounds) >= finish) yield break;
                yield return item;
            }
        }

        private float CrossExtent => horizontal ? ContentSize.Height : ContentSize.Width;
        private float Start(CollectionBounds bounds) => horizontal ? bounds.Left : bounds.Top;
        private float End(CollectionBounds bounds) => horizontal ? bounds.Right : bounds.Bottom;

        private int FirstEndingAfter(float position)
        {
            int low = 0, high = queryable.Length;
            while (low < high)
            {
                int middle = low + (high - low) / 2;
                if (End(queryable[middle].Bounds) <= position) low = middle + 1;
                else high = middle;
            }
            return low;
        }

        public IEnumerator<CollectionPlacement> GetEnumerator() =>
            ((IEnumerable<CollectionPlacement>)placements).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
