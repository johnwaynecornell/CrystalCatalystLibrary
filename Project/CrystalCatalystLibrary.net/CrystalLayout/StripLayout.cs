namespace CrystalLayout;

/// <summary>Composes linear strips using bounded preferred and compact alternatives.</summary>
public sealed class StripLayout : ILayoutStrategy
{
    public float Spacing { get; }
    public StripDistribution Distribution { get; }

    public StripLayout(float spacing = 0, StripDistribution distribution = StripDistribution.Start)
    {
        if (!Geometry.Dimension(spacing)) throw new ArgumentOutOfRangeException(nameof(spacing));
        if (!Enum.IsDefined(distribution)) throw new ArgumentOutOfRangeException(nameof(distribution));
        Spacing = spacing;
        Distribution = distribution;
    }

    public IEnumerable<LayoutProposition> Compose(ILayoutParticipant owner, IReadOnlyList<LayoutChild> children,
        LayoutSize available, LayoutOrientation orientation)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(children);
        Geometry.ValidateSize(available, nameof(available));
        Geometry.ValidateOrientation(orientation);

        // Each child sees the same offer in either parent direction, less its own margins.
        // Share its alternatives between directions to avoid repeated negotiation in nested strips.
        var options = new Options[children.Count];
        for (int i = 0; i < options.Length; i++)
        {
            var child = children[i];
            ArgumentNullException.ThrowIfNull(child);
            child.Validate();
            var margins = child.Margins;
            double width = (double)available.Width - margins.Left - margins.Right;
            double height = (double)available.Height - margins.Top - margins.Bottom;
            if (width < 0 || height < 0) return [];
            LayoutSize offer = (RoundDown(width), RoundDown(height));
            LayoutProposition? preferred = null, narrowest = null, shortest = null;
            foreach (var candidate in child.Participant.Suggest(offer, child.Orientation))
            {
                if (!LayoutProposition.IsFeasible(candidate, child.Participant, offer, child.Orientation)) continue;
                preferred ??= candidate;
                if (narrowest is null || candidate.Size.Width < narrowest.Size.Width) narrowest = candidate;
                if (shortest is null || candidate.Size.Height < shortest.Size.Height) shortest = candidate;
            }

            if (preferred is null) return [];
            options[i] = new(preferred, narrowest!, shortest!);
        }

        var results = new List<LayoutProposition>(4);
        bool grouped = children.Any(child => child.MainAlignment.HasValue);
        if (orientation != LayoutOrientation.Vertical) AddDirection(LayoutOrientation.Horizontal);
        if (orientation != LayoutOrientation.Horizontal) AddDirection(LayoutOrientation.Vertical);
        return results;

        void AddDirection(LayoutOrientation direction)
        {
            bool horizontal = direction == LayoutOrientation.Horizontal;
            var preferred = TryCompose(owner, children, options, available, direction, grouped, compact: false);
            if (preferred is not null) results.Add(preferred);
            if (!options.Any(option => option.Preferred != option.Compact(horizontal))) return;

            var compact = TryCompose(owner, children, options, available, direction, grouped, compact: true);
            if (compact is not null) results.Add(compact);
        }
    }

    private LayoutProposition? TryCompose(ILayoutParticipant owner, IReadOnlyList<LayoutChild> children,
        Options[] options, LayoutSize available, LayoutOrientation direction, bool grouped, bool compact)
    {
        bool horizontal = direction == LayoutOrientation.Horizontal;
        var (offeredMain, offeredCross) = Axes(available.Width, available.Height, horizontal);
        int count = children.Count;
        if (count == 0) return new(owner, (0, 0), "Empty", direction);

        var items = new Item[count];
        double crossExtent = 0;
        double packedMain = Spacing * (double)(count - 1);
        for (int i = 0; i < count; i++)
        {
            var proposition = compact ? options[i].Compact(horizontal) : options[i].Preferred;
            var (main, cross) = Axes(proposition.Size.Width, proposition.Size.Height, horizontal);
            var margins = children[i].Margins;
            var (mainBefore, crossBefore) = Axes(margins.Left, margins.Top, horizontal);
            var (mainAfter, crossAfter) = Axes(margins.Right, margins.Bottom, horizontal);
            var item = new Item(proposition, mainBefore + (double)main + mainAfter,
                crossBefore + (double)cross + crossAfter, mainBefore, crossBefore);
            items[i] = item;
            packedMain += item.MainExtent;
            crossExtent = Math.Max(crossExtent, item.CrossExtent);
        }

        if (packedMain > offeredMain || crossExtent > offeredCross) return null;
        double mainExtent = grouped || Distribution != StripDistribution.Start ? offeredMain : packedMain;
        var slots = new LayoutSlot[count];
        if (grouped)
        {
            int centerStart = 0;
            while (centerStart < count && MainAlignment(centerStart) == LayoutAlignment.Start) centerStart++;
            int endStart = centerStart;
            while (endStart < count && MainAlignment(endStart) == LayoutAlignment.Center) endStart++;
            for (int i = endStart; i < count; i++)
                if (MainAlignment(i) != LayoutAlignment.End) return null;

            double startExtent = Extent(0, centerStart);
            double centerExtent = Extent(centerStart, endStart);
            double endOrigin = mainExtent - Extent(endStart, count);
            double centerLeft = centerStart > 0 ? startExtent + Spacing : 0;
            double centerRight = endStart < count ? endOrigin - Spacing : mainExtent;
            double centerOrigin = centerLeft + (centerRight - centerLeft - centerExtent) / 2;

            PlaceRun(0, centerStart, 0, Spacing);
            PlaceRun(centerStart, endStart, centerOrigin, Spacing);
            PlaceRun(endStart, count, endOrigin, Spacing);
        }
        else
        {
            double surplus = mainExtent - packedMain;
            double origin = Distribution switch
            {
                StripDistribution.Center => surplus / 2,
                StripDistribution.End => surplus,
                StripDistribution.Spread when count == 1 => surplus / 2,
                _ => 0
            };
            double gap = Distribution == StripDistribution.Spread && count > 1
                ? Spacing + surplus / (count - 1) : Spacing;
            PlaceRun(0, count, origin, gap);
        }

        // Round the envelopes outward to include the float offsets as seen by callers.
        var size = Axes(RoundUp(mainExtent), RoundUp(crossExtent), horizontal);
        foreach (var slot in slots)
        {
            size = (Math.Max(size.Item1, slot.Offset.X + slot.Proposition.Size.Width),
                Math.Max(size.Item2, slot.Offset.Y + slot.Proposition.Size.Height));
        }
        return Geometry.Fits(size, available)
            ? new LayoutProposition(owner, size, compact ? "Compact" : "Preferred", direction, slots)
            : null;

        LayoutAlignment MainAlignment(int index) => children[index].MainAlignment ?? LayoutAlignment.Start;

        double Extent(int start, int end)
        {
            if (start == end) return 0;
            double extent = Spacing * (double)(end - start - 1);
            for (int i = start; i < end; i++) extent += items[i].MainExtent;
            return extent;
        }

        void PlaceRun(int start, int end, double origin, double gap)
        {
            for (int i = start; i < end; i++)
            {
                var item = items[i];
                double cross = Align(crossExtent - item.CrossExtent, children[i].CrossAlignment);
                var offset = Axes((float)(origin + item.MainBefore), (float)(cross + item.CrossBefore), horizontal);
                slots[i] = new LayoutSlot(item.Proposition, offset);
                origin += item.MainExtent + gap;
            }
        }
    }

    private static (float, float) Axes(float first, float second, bool horizontal) =>
        horizontal ? (first, second) : (second, first);

    private static double Align(double surplus, LayoutAlignment alignment) => alignment switch
    {
        LayoutAlignment.Center => surplus / 2,
        LayoutAlignment.End => surplus,
        _ => 0
    };

    private static float RoundDown(double value) => (float)value > value ? float.BitDecrement((float)value) : (float)value;
    private static float RoundUp(double value) => (float)value < value ? float.BitIncrement((float)value) : (float)value;

    private readonly record struct Options(LayoutProposition Preferred, LayoutProposition Narrowest, LayoutProposition Shortest)
    {
        public LayoutProposition Compact(bool horizontal) => horizontal ? Narrowest : Shortest;
    }

    private readonly record struct Item(LayoutProposition Proposition, double MainExtent, double CrossExtent,
        float MainBefore, float CrossBefore);
}
