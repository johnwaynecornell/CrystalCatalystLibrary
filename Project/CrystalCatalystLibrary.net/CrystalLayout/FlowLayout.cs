using static CrystalLayout.LinearLayout;

namespace CrystalLayout;

/// <summary>Composes ordered children into greedy rows or columns at a bounded set of wrap extents.</summary>
public sealed class FlowLayout : ILayoutStrategy
{
    public float ItemSpacing { get; }
    public float RunSpacing { get; }
    public StripDistribution Distribution { get; }

    public FlowLayout(float itemSpacing = 0, float runSpacing = 0, StripDistribution distribution = StripDistribution.Start)
    {
        if (!Geometry.Dimension(itemSpacing)) throw new ArgumentOutOfRangeException(nameof(itemSpacing));
        if (!Geometry.Dimension(runSpacing)) throw new ArgumentOutOfRangeException(nameof(runSpacing));
        if (!Enum.IsDefined(distribution)) throw new ArgumentOutOfRangeException(nameof(distribution));
        ItemSpacing = itemSpacing;
        RunSpacing = runSpacing;
        Distribution = distribution;
    }

    public IEnumerable<LayoutProposition> Compose(ILayoutParticipant owner, IReadOnlyList<LayoutChild> children,
        LayoutSize available, LayoutOrientation orientation)
    {
        var options = Negotiate(owner, children, available, orientation);
        if (options is null) return [];

        var results = new List<LayoutProposition>();
        if (orientation != LayoutOrientation.Vertical) AddDirection(LayoutOrientation.Horizontal);
        if (orientation != LayoutOrientation.Horizontal) AddDirection(LayoutOrientation.Vertical);
        return results;

        void AddDirection(LayoutOrientation direction)
        {
            if (options.Length == 0)
            {
                results.Add(new(owner, (0, 0), "Empty", direction));
                return;
            }

            bool horizontal = direction == LayoutOrientation.Horizontal;
            AddPlans(compact: false);
            if (options.Any(option => option.Preferred != option.Compact(horizontal))) AddPlans(compact: true);

            void AddPlans(bool compact)
            {
                var items = Select(children, options, horizontal, compact, LayoutAlignment.Center);
                var (offeredMain, offeredCross) = Axes(available.Width, available.Height, horizontal);
                double widestItem = LargestWindow(items, 1);
                if (widestItem > offeredMain) return;

                int half = (items.Length - 1) / 2 + 1;
                int third = (items.Length - 1) / 3 + 1;
                Span<double> boundaries =
                [
                    offeredMain,
                    Math.Min(offeredMain, LargestWindow(items, half)),
                    Math.Min(offeredMain, LargestWindow(items, third)),
                    widestItem
                ];
                var runs = new List<Run>();
                int first = results.Count;
                for (int i = 0; i < boundaries.Length; i++)
                {
                    double boundary = boundaries[i];
                    if (boundaries[..i].Contains(boundary)) continue;
                    runs.Clear();
                    if (!TryWrap(items, boundary, offeredCross, runs, out double main, out double cross)) continue;

                    var slots = new LayoutSlot[items.Length];
                    if (!PlaceRuns(items, slots, runs, horizontal, main)) continue;

                    var size = Envelope(main, cross, horizontal, slots);
                    if (!Geometry.Fits(size, available) || ContainsPlan(first, size, slots)) continue;
                    string kind = compact ? "Compact" : "Preferred";
                    string units = horizontal ? "row" : "column";
                    results.Add(new(owner, size, $"{kind} · {runs.Count} {units}{(runs.Count == 1 ? "" : "s")}", direction, slots));
                }
            }
        }

        bool ContainsPlan(int first, LayoutSize size, LayoutSlot[] slots)
        {
            for (int i = first; i < results.Count; i++)
            {
                var candidate = results[i];
                if (candidate.Size == size && candidate.Children.SequenceEqual(slots)) return true;
            }
            return false;
        }
    }

    private double LargestWindow(Item[] items, int count)
    {
        double size = 0;
        for (int i = 0; i < count; i++) size += items[i].MainExtent;
        double largest = size;
        for (int i = count; i < items.Length; i++)
        {
            size += items[i].MainExtent - items[i - count].MainExtent;
            largest = Math.Max(largest, size);
        }
        return largest + ItemSpacing * (double)(count - 1);
    }

    private bool TryWrap(Item[] items, double boundary, double offeredCross, List<Run> runs,
        out double main, out double cross)
    {
        main = cross = 0;
        Run run = default;
        foreach (var item in items)
        {
            var next = run.Add(item, ItemSpacing);
            if (run.Count != 0 && next.Main > boundary)
            {
                runs.Add(run);
                main = Math.Max(main, run.Main);
                cross += run.Cross + RunSpacing;
                if (cross > offeredCross) return false;
                next = default(Run).Add(item, ItemSpacing);
            }
            run = next;
        }

        runs.Add(run);
        main = Math.Max(main, run.Main);
        cross += run.Cross;
        return cross <= offeredCross;
    }

    private bool PlaceRuns(Item[] items, LayoutSlot[] slots, List<Run> runs, bool horizontal, double main)
    {
        int start = 0;
        double cross = 0;
        foreach (var run in runs)
        {
            if (!PlaceRun(items.AsSpan(start, run.Count), slots.AsSpan(start, run.Count), horizontal,
                run, main, cross, ItemSpacing, Distribution)) return false;
            start += run.Count;
            cross += run.Cross + RunSpacing;
        }
        return true;
    }
}
