using static CrystalLayout.LinearLayout;

namespace CrystalLayout;

public readonly record struct SplitRegion(float X, float Y, float Width, float Height);

/// <summary>An accepted candidate and its allocation, in coordinates relative to the split origin.</summary>
public sealed class SplitLayoutProposition : LayoutProposition
{
    internal SplitLayoutProposition(ILayoutParticipant owner, LayoutSize size, LayoutOrientation orientation,
        LayoutSlot first, LayoutSlot second, SplitRegion a, SplitRegion divider, SplitRegion b, float actualRatio)
        : base(owner, size, "Split", orientation, [first, second])
    {
        RegionA = a;
        Divider = divider;
        RegionB = b;
        ActualRatio = actualRatio;
    }

    public SplitRegion RegionA { get; }
    public SplitRegion Divider { get; }
    public SplitRegion RegionB { get; }
    public float ActualRatio { get; }
}

/// <summary>Negotiates two allocations along a fixed axis. Horizontal places A to the left of B.</summary>
public sealed class SplitLayout : ILayoutStrategy
{
    private const int GridIntervals = 32;
    private const int CandidateHints = 8;
    private const int Refinements = 8;

    public SplitLayout(LayoutOrientation orientation, float ratio = 0.5f, float separation = 0)
    {
        if (orientation is not (LayoutOrientation.Horizontal or LayoutOrientation.Vertical))
            throw new ArgumentOutOfRangeException(nameof(orientation));
        if (!float.IsFinite(ratio) || ratio < 0 || ratio > 1)
            throw new ArgumentOutOfRangeException(nameof(ratio));
        if (!Geometry.Dimension(separation))
            throw new ArgumentOutOfRangeException(nameof(separation));
        Orientation = orientation;
        Ratio = ratio;
        Separation = separation;
    }

    public LayoutOrientation Orientation { get; }
    public float Ratio { get; }
    public float Separation { get; }

    public IEnumerable<LayoutProposition> Compose(ILayoutParticipant owner, IReadOnlyList<LayoutChild> children,
        LayoutSize available, LayoutOrientation orientation)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(children);
        Geometry.ValidateSize(available, nameof(available));
        Geometry.ValidateOrientation(orientation);
        if (children.Count != 2) throw new ArgumentException("A split requires two participants.", nameof(children));
        foreach (var child in children)
        {
            ArgumentNullException.ThrowIfNull(child);
            child.Validate();
        }
        if (orientation != LayoutOrientation.Either && orientation != Orientation) return [];

        bool horizontal = Orientation == LayoutOrientation.Horizontal;
        var (main, cross) = Axes(available.Width, available.Height, horizontal);
        double distributable = (double)main - Separation;
        if (distributable < 0) return [];
        float requested = (float)(distributable * Ratio);
        var tested = new HashSet<float>();
        if (TrySplit(requested) is { } preferred) return [preferred];
        if (distributable == 0) return [];

        var probes = new HashSet<float>();
        for (int i = 0; i <= GridIntervals; i++)
            probes.Add((float)(distributable * i / GridIntervals));
        AddHints(children[0], first: true);
        AddHints(children[1], first: false);
        foreach (float probe in probes.OrderBy(value => Math.Abs(value - requested)).ThenBy(value => value))
        {
            if (TrySplit(probe) is not { } best) continue;
            float low = requested, high = probe;
            foreach (float previous in tested)
                if (previous > Math.Min(low, high) && previous < Math.Max(low, high))
                    low = previous;
            for (int i = 0; i < Refinements && Math.Abs(high - low) > 0.125f; i++)
            {
                float middle = low + (high - low) / 2;
                if (TrySplit(middle) is { } closer)
                {
                    best = closer;
                    high = middle;
                }
                else low = middle;
            }
            return [best];
        }
        return [];

        void AddHints(LayoutChild child, bool first)
        {
            var fullOffer = ChildOffer(child, distributable, cross, horizontal);
            if (fullOffer is not { } offer) return;
            var margins = child.Margins;
            var (before, _) = Axes(margins.Left, margins.Top, horizontal);
            var (after, _) = Axes(margins.Right, margins.Bottom, horizontal);
            foreach (var plan in child.Participant.Suggest(offer, child.Orientation).Take(CandidateHints))
            {
                if (!LayoutProposition.IsFeasible(plan, child.Participant, offer, child.Orientation)) continue;
                var (extent, _) = Axes(plan.Size.Width, plan.Size.Height, horizontal);
                double required = before + (double)extent + after;
                float probe = (float)(first ? required : distributable - required);
                if (first && probe < required) probe = float.BitIncrement(probe);
                if (!first && probe > distributable - required) probe = float.BitDecrement(probe);
                if (probe >= 0 && probe <= distributable) probes.Add(probe);
            }
        }

        SplitLayoutProposition? TrySplit(float allocation)
        {
            float a = Down(Math.Min(allocation, distributable));
            if (!tested.Add(a)) return null;
            float bStart = Up(a + (double)Separation);
            double b = (double)main - bStart;
            if (b < 0) return null;
            var first = FindSlot(children[0], 0, a, cross, horizontal);
            if (first is null) return null;
            var second = FindSlot(children[1], bStart, b, cross, horizontal);
            if (second is null) return null;
            return new(owner, available, Orientation, first, second, Region(0, a),
                Region(a, bStart - a), Region(bStart, Down(b)),
                distributable == 0 ? Ratio : (float)(a / distributable));
        }

        SplitRegion Region(float origin, float extent) => horizontal
            ? new(origin, 0, extent, cross) : new(0, origin, cross, extent);
    }

    private static LayoutSize? ChildOffer(LayoutChild child, double main, float cross, bool horizontal)
    {
        var (width, height) = horizontal ? (main, (double)cross) : ((double)cross, main);
        var margins = child.Margins;
        width -= (double)margins.Left + margins.Right;
        height -= (double)margins.Top + margins.Bottom;
        return width < 0 || height < 0 ? null : (Down(width), Down(height));
    }

    private static LayoutSlot? FindSlot(LayoutChild child, float origin, double main, float cross, bool horizontal)
    {
        if (ChildOffer(child, main, cross, horizontal) is not { } offer) return null;
        var candidate = child.Participant.Suggest(offer, child.Orientation)
            .FirstOrDefault(plan => LayoutProposition.IsFeasible(plan, child.Participant, offer, child.Orientation));
        if (candidate is null) return null;

        var (availableMain, availableCross) = Axes(offer.Width, offer.Height, horizontal);
        var (childMain, childCross) = Axes(candidate.Size.Width, candidate.Size.Height, horizontal);
        var margins = child.Margins;
        var (mainBefore, crossBefore) = Axes(margins.Left, margins.Top, horizontal);
        float along = Down(origin + (double)mainBefore + Align(availableMain - (double)childMain, child.MainAlignment));
        float across = Down(crossBefore + Align(availableCross - (double)childCross, child.CrossAlignment));
        return new(candidate, Axes(along, across, horizontal));
    }

    private static double Align(double surplus, LayoutAlignment? alignment) => alignment switch
    {
        LayoutAlignment.Center => surplus / 2,
        LayoutAlignment.End => surplus,
        _ => 0
    };

    private static float Down(double value) => (float)value > value ? float.BitDecrement((float)value) : (float)value;
    private static float Up(double value) => (float)value < value ? float.BitIncrement((float)value) : (float)value;
}
