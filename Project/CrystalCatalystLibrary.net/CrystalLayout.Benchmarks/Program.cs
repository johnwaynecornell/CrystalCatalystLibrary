using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using CrystalLayout;

namespace CrystalLayout.Benchmarks;

internal static class Program
{
    private const int Warmup = 2_000;
    private const int Samples = 9;
    private const int Iterations = 1_000;

    private static int Main(string[] args)
    {
        if (args.Length != 0 && (args.Length != 2 || args[0] != "--log"))
        {
            Console.Error.WriteLine("Usage: CrystalLayout.Benchmarks [--log <path>]");
            return 2;
        }

        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        var assembly = Assembly.GetExecutingAssembly();
        using var report = new StringWriter();
        report.WriteLine("CrystalLayout strategy benchmark");
        report.WriteLine($"UTC {DateTimeOffset.UtcNow:O} | {RuntimeInformation.FrameworkDescription} | {RuntimeInformation.OSDescription}");
        report.WriteLine($"Process {RuntimeInformation.ProcessArchitecture} | {Environment.ProcessorCount} logical CPUs available");
        report.WriteLine($"Configuration {assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()?.Configuration}");
        report.WriteLine($"Build version {assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion}");
        report.WriteLine($"Warmed synchronous measurements | {Warmup} warm-up operations per phase | {Samples} samples × {Iterations} operations");
        report.WriteLine("Times in µs/op, min / median / max. Allocation is median current-thread bytes/op.");
        report.WriteLine("Counts are from one independent diagnostic composition.");

        ILayoutStrategy packed = new StripLayout(2);
        ILayoutStrategy spread = new StripLayout(2, StripDistribution.Spread);
        foreach (int count in new[] { 4, 32, 128 })
        {
            Run(report, packed, new(count, 1, 1, LayoutOrientation.Horizontal, (4000, 3000)));
            Run(report, packed, new(count, 1, 3, LayoutOrientation.Vertical, (3000, 3000)));
        }
        foreach (int depth in new[] { 1, 2, 4 })
            Run(report, packed, new(32, depth, 3, LayoutOrientation.Either, (3000, 3000)));
        Run(report, spread, new(8, 1, 3, LayoutOrientation.Either, (170, 100)));
        Run(report, packed, new(8, 1, 3, LayoutOrientation.Either, (22, 22), ExpectFit: false));
        Run(report, packed, new(8, 1, 3, LayoutOrientation.Horizontal, (300, 100), Grouped: true));

        ILayoutStrategy flow = new FlowLayout(itemSpacing: 2, runSpacing: 4);
        var fixedRow = new Workload(32, 1, 1, LayoutOrientation.Horizontal, (1000, 900), FixedDimensions: true);
        Run(report, packed, fixedRow);
        Run(report, flow, fixedRow);
        var adaptableColumn = new Workload(128, 1, 3, LayoutOrientation.Vertical, (900, 4000));
        Run(report, packed, adaptableColumn);
        Run(report, flow, adaptableColumn);
        foreach (int count in new[] { 4, 32, 128 })
        {
            Run(report, flow, new(count, 1, 3, LayoutOrientation.Horizontal, (200, 520)));
            Run(report, flow, new(count, 1, 3, LayoutOrientation.Vertical, (560, 175)));
        }
        foreach (int depth in new[] { 2, 4 })
            Run(report, flow, new(32, depth, 3, LayoutOrientation.Either, (500, 500)));

        Console.Write(report.ToString());
        if (args.Length == 2) File.WriteAllText(args[1], report.ToString());
        return 0;
    }

    private static void Run(TextWriter report, ILayoutStrategy strategy, Workload workload)
    {
        var group = CreateGroup(strategy, workload);
        var accepted = Select(group, workload);
        if ((accepted is not null) != workload.ExpectFit)
            throw new InvalidOperationException($"Unexpected fit result for {workload}.");

        var counts = new Counts();
        var countedGroup = CreateGroup(new CountedStrategy(strategy, counts), workload, counts);
        var countedAccepted = Select(countedGroup, workload, counts);
        int calls = counts.LeafSuggestions + counts.Compositions - 1;
        if (countedAccepted is not null)
        {
            new LayoutPlacement(countedAccepted, (2.5f, -3.25f)).Arrange();
            if (calls != counts.LeafSuggestions + counts.Compositions - 1 || counts.Placements != workload.Count)
                throw new InvalidOperationException("Arrangement changed negotiation counts or missed a leaf.");
        }

        report.WriteLine();
        report.WriteLine($"{strategy.GetType().Name} {Parameters(strategy)} | leaves={workload.Count} depth={workload.Depth} options={workload.Options} " +
            $"orientation={workload.Orientation} offer={workload.Offer} grouped={workload.Grouped} fixedDimensions={workload.FixedDimensions}");
        report.WriteLine($"  Child Suggest={calls} (leaf={counts.LeafSuggestions}); Compose={counts.Compositions}; " +
            $"leaf generated={counts.LeafGenerated}, advertised={counts.LeafAdvertised}; plans built={counts.Plans}; " +
            $"root evaluated={counts.RootEvaluated}, accepted={(countedAccepted is null ? 0 : 1)}; leaves placed={counts.Placements}");
        report.WriteLine($"  Compose + select  {Measure(_ => GC.KeepAlive(Select(group, workload)))}");
        if (accepted is not null)
        {
            report.WriteLine($"  Selected {accepted.Orientation} {accepted.Presentation} {accepted.Size}");
            report.WriteLine($"  Arrange accepted  {Measure(i => new LayoutPlacement(accepted, (i % 13 + 0.5f, -i % 7)).Arrange())}");
        }
    }

    private static string Parameters(ILayoutStrategy strategy) => strategy switch
    {
        StripLayout strip => $"gap={strip.Spacing} distribution={strip.Distribution}",
        FlowLayout flow => $"item gap={flow.ItemSpacing} run gap={flow.RunSpacing} distribution={flow.Distribution}",
        _ => string.Empty
    };

    private static LayoutProposition? Select(LayoutGroup group, Workload workload, Counts? counts = null)
    {
        LayoutProposition? best = null;
        foreach (var candidate in group.Suggest(workload.Offer, workload.Orientation))
        {
            if (counts is not null) counts.RootEvaluated++;
            if (best is null || candidate.ContentArea > best.ContentArea ||
                (candidate.ContentArea == best.ContentArea && candidate.Area < best.Area))
                best = candidate;
        }
        return best;
    }

    private static LayoutGroup CreateGroup(ILayoutStrategy strategy, Workload workload, Counts? counts = null) =>
        Build(strategy, workload, counts, 0, workload.Count, workload.Depth);

    private static LayoutGroup Build(ILayoutStrategy strategy, Workload workload, Counts? counts,
        int first, int count, int depth)
    {
        if (depth == 1)
            return new LayoutGroup(strategy, Enumerable.Range(first, count).Select(i => new LayoutChild(
                new Leaf(i, workload.Options, workload.FixedDimensions, counts).Participant, new(1, 1, 1, 1), LayoutAlignment.Center,
                workload.Grouped ? GroupCue(i, count) : null)));

        int left = count / 2;
        return new LayoutGroup(strategy,
        [
            new(Build(strategy, workload, counts, first, left, depth - 1)),
            new(Build(strategy, workload, counts, first + left, count - left, depth - 1))
        ]);
    }

    private static LayoutAlignment GroupCue(int index, int count)
    {
        if (index == 0) return LayoutAlignment.Start;
        if (index == count - 1) return LayoutAlignment.End;
        return LayoutAlignment.Center;
    }

    private static string Measure(Action<int> operation)
    {
        for (int i = 0; i < Warmup; i++) operation(i);

        var times = new double[Samples];
        var bytes = new double[Samples];
        for (int sample = 0; sample < Samples; sample++)
        {
            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            for (int i = 0; i < Iterations; i++) operation(i);
            times[sample] = Stopwatch.GetElapsedTime(start).TotalMicroseconds / Iterations;
            bytes[sample] = (double)(GC.GetAllocatedBytesForCurrentThread() - beforeBytes) / Iterations;
        }

        Array.Sort(times);
        Array.Sort(bytes);
        return $"{times[0]:0.###} / {times[Samples / 2]:0.###} / {times[^1]:0.###} µs   {bytes[Samples / 2]:0.#} B";
    }

    private readonly record struct Workload(int Count, int Depth, int Options, LayoutOrientation Orientation,
        (float Width, float Height) Offer, bool ExpectFit = true, bool Grouped = false, bool FixedDimensions = false);

    private sealed class Leaf
    {
        private readonly float preferredWidth;
        private readonly float preferredHeight;
        private readonly int alternatives;
        private readonly Counts? counts;
        public LayoutParticipant Participant { get; }

        public Leaf(int index, int alternatives, bool fixedDimensions, Counts? counts)
        {
            preferredWidth = 20 + (fixedDimensions ? 0 : index % 5);
            preferredHeight = 14 + (fixedDimensions ? 0 : index % 7);
            this.alternatives = alternatives;
            this.counts = counts;
            Participant = new LayoutParticipant(Suggest, Arrange);
        }

        private IEnumerable<LayoutProposition> Suggest(LayoutParticipant owner, (float Width, float Height) offer,
            LayoutOrientation orientation)
        {
            if (counts is not null) counts.LeafSuggestions++;
            for (int option = 0; option < alternatives; option++)
            {
                float width = preferredWidth - option * 5;
                float height = preferredHeight - option * 3;
                if (counts is not null)
                {
                    counts.LeafGenerated++;
                    if (width <= offer.Width && height <= offer.Height) counts.LeafAdvertised++;
                }
                yield return new LayoutProposition(owner, (width, height), option switch
                {
                    0 => "Large", 1 => "Medium", _ => "Small"
                });
            }
        }

        private void Arrange(LayoutProposition proposition, (float X, float Y) location)
        {
            if (counts is not null) counts.Placements++;
        }
    }

    private sealed class Counts
    {
        public int LeafSuggestions, LeafGenerated, LeafAdvertised, Compositions, Plans, RootEvaluated, Placements;
    }

    private sealed class CountedStrategy(ILayoutStrategy strategy, Counts counts) : ILayoutStrategy
    {
        public IEnumerable<LayoutProposition> Compose(ILayoutParticipant owner, IReadOnlyList<LayoutChild> children,
            (float Width, float Height) available, LayoutOrientation orientation)
        {
            counts.Compositions++;
            foreach (var plan in strategy.Compose(owner, children, available, orientation))
            {
                counts.Plans++;
                yield return plan;
            }
        }
    }
}
