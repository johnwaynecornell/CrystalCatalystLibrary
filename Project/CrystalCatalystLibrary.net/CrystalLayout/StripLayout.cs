using static CrystalLayout.LinearLayout;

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
        var options = Negotiate(owner, children, available, orientation);
        if (options is null) return [];

        var results = new List<LayoutProposition>(4);
        if (orientation != LayoutOrientation.Vertical) AddDirection(LayoutOrientation.Horizontal);
        if (orientation != LayoutOrientation.Horizontal) AddDirection(LayoutOrientation.Vertical);
        return results;

        void AddDirection(LayoutOrientation direction)
        {
            bool horizontal = direction == LayoutOrientation.Horizontal;
            AddPlan(compact: false);
            if (options.Any(option => option.Preferred != option.Compact(horizontal))) AddPlan(compact: true);

            void AddPlan(bool compact)
            {
                if (options.Length == 0)
                {
                    results.Add(new(owner, (0, 0), "Empty", direction));
                    return;
                }

                var items = Select(children, options, horizontal, compact, LayoutAlignment.Start);
                var (offeredMain, offeredCross) = Axes(available.Width, available.Height, horizontal);
                Run run = default;
                foreach (var item in items) run = run.Add(item, Spacing);
                if (run.Main > offeredMain || run.Cross > offeredCross) return;

                double main = run.Grouped || Distribution != StripDistribution.Start ? offeredMain : run.Main;
                var slots = new LayoutSlot[items.Length];
                if (!PlaceRun(items, slots, horizontal, run, main, 0, Spacing, Distribution)) return;

                var size = Envelope(main, run.Cross, horizontal, slots);
                if (Geometry.Fits(size, available))
                    results.Add(new(owner, size, compact ? "Compact" : "Preferred", direction, slots));
            }
        }
    }
}
