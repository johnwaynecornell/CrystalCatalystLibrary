namespace CrystalLayout;

// The strategies negotiate choices once, then use the same axis and run geometry.
internal static class LinearLayout
{
    internal static Options[]? Negotiate(ILayoutParticipant owner, IReadOnlyList<LayoutChild> children,
        LayoutSize available, LayoutOrientation orientation)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(children);
        Geometry.ValidateSize(available, nameof(available));
        Geometry.ValidateOrientation(orientation);

        var options = new Options[children.Count];
        for (int i = 0; i < options.Length; i++)
        {
            var child = children[i];
            ArgumentNullException.ThrowIfNull(child);
            child.Validate();
            var margins = child.Margins;
            double width = (double)available.Width - margins.Left - margins.Right;
            double height = (double)available.Height - margins.Top - margins.Bottom;
            if (width < 0 || height < 0) return null;

            LayoutSize offer = (RoundDown(width), RoundDown(height));
            LayoutProposition? preferred = null, narrowest = null, shortest = null;
            foreach (var candidate in child.Participant.Suggest(offer, child.Orientation))
            {
                if (!LayoutProposition.IsFeasible(candidate, child.Participant, offer, child.Orientation)) continue;
                preferred ??= candidate;
                if (narrowest is null || candidate.Size.Width < narrowest.Size.Width) narrowest = candidate;
                if (shortest is null || candidate.Size.Height < shortest.Size.Height) shortest = candidate;
            }

            if (preferred is null) return null;
            options[i] = new(preferred, narrowest!, shortest!);
        }

        return options;
    }

    internal static Item[] Select(IReadOnlyList<LayoutChild> children, Options[] options,
        bool horizontal, bool compact, LayoutAlignment defaultCross)
    {
        var items = new Item[options.Length];
        for (int i = 0; i < items.Length; i++)
        {
            var child = children[i];
            var proposition = compact ? options[i].Compact(horizontal) : options[i].Preferred;
            var (main, cross) = Axes(proposition.Size.Width, proposition.Size.Height, horizontal);
            var margins = child.Margins;
            var (mainBefore, crossBefore) = Axes(margins.Left, margins.Top, horizontal);
            var (mainAfter, crossAfter) = Axes(margins.Right, margins.Bottom, horizontal);
            items[i] = new Item(proposition, mainBefore + (double)main + mainAfter,
                crossBefore + (double)cross + crossAfter, mainBefore, crossBefore,
                child.CrossAlignment == LayoutAlignment.Default ? defaultCross : child.CrossAlignment,
                child.MainAlignment);
        }

        return items;
    }

    internal static bool PlaceRun(ReadOnlySpan<Item> items, Span<LayoutSlot> slots, bool horizontal,
        Run run, double mainExtent, double crossOrigin, float spacing, StripDistribution distribution)
    {
        if (run.Grouped)
            return PlaceGroups(items, slots, horizontal, run, mainExtent, crossOrigin, spacing);

        double surplus = mainExtent - run.Main;
        double origin = distribution switch
        {
            StripDistribution.Center => surplus / 2,
            StripDistribution.End => surplus,
            StripDistribution.Spread when items.Length == 1 => surplus / 2,
            _ => 0
        };
        double gap = distribution == StripDistribution.Spread && items.Length > 1
            ? spacing + surplus / (items.Length - 1) : spacing;
        PlaceItems(items, slots, horizontal, origin, crossOrigin, run.Cross, gap);
        return true;
    }

    private static bool PlaceGroups(ReadOnlySpan<Item> items, Span<LayoutSlot> slots, bool horizontal,
        Run run, double mainExtent, double crossOrigin, float spacing)
    {
        int centerStart = 0;
        while (centerStart < items.Length && (items[centerStart].MainAlignment ?? LayoutAlignment.Start) == LayoutAlignment.Start)
            centerStart++;
        int endStart = centerStart;
        while (endStart < items.Length && items[endStart].MainAlignment == LayoutAlignment.Center) endStart++;
        for (int i = endStart; i < items.Length; i++)
            if (items[i].MainAlignment != LayoutAlignment.End) return false;

        double startExtent = Extent(items[..centerStart], spacing);
        double centerExtent = Extent(items[centerStart..endStart], spacing);
        double endOrigin = mainExtent - Extent(items[endStart..], spacing);
        double centerLeft = centerStart > 0 ? startExtent + spacing : 0;
        double centerRight = endStart < items.Length ? endOrigin - spacing : mainExtent;
        double centerOrigin = centerLeft + (centerRight - centerLeft - centerExtent) / 2;

        PlaceItems(items[..centerStart], slots[..centerStart], horizontal, 0, crossOrigin, run.Cross, spacing);
        PlaceItems(items[centerStart..endStart], slots[centerStart..endStart], horizontal, centerOrigin, crossOrigin, run.Cross, spacing);
        PlaceItems(items[endStart..], slots[endStart..], horizontal, endOrigin, crossOrigin, run.Cross, spacing);
        return true;
    }

    private static double Extent(ReadOnlySpan<Item> items, float spacing)
    {
        double extent = 0;
        for (int i = 0; i < items.Length; i++)
            extent += (i == 0 ? 0 : spacing) + items[i].MainExtent;
        return extent;
    }

    private static void PlaceItems(ReadOnlySpan<Item> items, Span<LayoutSlot> slots, bool horizontal,
        double main, double crossOrigin, double crossExtent, double gap)
    {
        for (int i = 0; i < items.Length; i++)
        {
            var item = items[i];
            double crossSurplus = crossExtent - item.CrossExtent;
            double cross = item.CrossAlignment switch
            {
                LayoutAlignment.Center => crossSurplus / 2,
                LayoutAlignment.End => crossSurplus,
                _ => 0
            };
            var offset = Axes((float)(main + item.MainBefore), (float)(crossOrigin + cross + item.CrossBefore), horizontal);
            slots[i] = new LayoutSlot(item.Proposition, offset);
            main += item.MainExtent + gap;
        }
    }

    internal static LayoutSize Envelope(double main, double cross, bool horizontal, ReadOnlySpan<LayoutSlot> slots)
    {
        var (width, height) = Axes(RoundUp(main), RoundUp(cross), horizontal);
        foreach (var slot in slots)
        {
            width = Math.Max(width, slot.Offset.X + slot.Proposition.Size.Width);
            height = Math.Max(height, slot.Offset.Y + slot.Proposition.Size.Height);
        }
        return (width, height);
    }

    internal static (float, float) Axes(float first, float second, bool horizontal) =>
        horizontal ? (first, second) : (second, first);

    private static float RoundDown(double value) => (float)value > value ? float.BitDecrement((float)value) : (float)value;
    private static float RoundUp(double value) => (float)value < value ? float.BitIncrement((float)value) : (float)value;

    internal readonly record struct Options(LayoutProposition Preferred, LayoutProposition Narrowest, LayoutProposition Shortest)
    {
        internal LayoutProposition Compact(bool horizontal) => horizontal ? Narrowest : Shortest;
    }

    internal readonly record struct Item(LayoutProposition Proposition, double MainExtent, double CrossExtent,
        float MainBefore, float CrossBefore, LayoutAlignment CrossAlignment, LayoutAlignment? MainAlignment);

    internal readonly record struct Run(int Count, double Main, double Cross, bool Grouped)
    {
        internal Run Add(Item item, float spacing) => new(Count + 1,
            Main + ((Count == 0 ? 0 : spacing) + item.MainExtent),
            Math.Max(Cross, item.CrossExtent), Grouped || item.MainAlignment.HasValue);
    }
}
