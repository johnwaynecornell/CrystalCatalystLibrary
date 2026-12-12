using System.Globalization;
using CrystalLayout;

namespace CrystalLayoutDemo;

internal static class CollectionExample
{
    public static int Run(string[] args)
    {
        if (args.Length > 2 ||
            (args.Length >= 1 && args[0] is not ("vertical" or "horizontal")))
            return Usage();

        var orientation = args.FirstOrDefault() == "horizontal" ? LayoutOrientation.Horizontal : LayoutOrientation.Vertical;
        float crossExtent = 180;
        if (args.Length == 2 &&
            (!float.TryParse(args[1], NumberStyles.Float, CultureInfo.InvariantCulture, out crossExtent) ||
             !float.IsFinite(crossExtent) || crossExtent < 0))
            return Usage();

        bool horizontal = orientation == LayoutOrientation.Horizontal;
        LayoutChild[] items =
        [
            new(horizontal ? LayoutFulfillment.FixedWidth(32) : LayoutFulfillment.FixedHeight(32)),
            new(LayoutFulfillment.AspectRatio(horizontal ? 2 : 6), new(4, 4, 4, 4), LayoutAlignment.Center),
            new(LayoutFulfillment.FixedSize((144, 144)), CrossAlignment: LayoutAlignment.Center),
            new(horizontal ? LayoutFulfillment.FixedWidth(22) : LayoutFulfillment.FixedHeight(22))
        ];
        var arrangement = new LinearCollectionLayout(orientation, spacing: 6, unfulfilledExtent: 20)
            .Arrange(items, crossExtent);
        var viewport = horizontal ? new CollectionBounds(0, 0, 96, crossExtent)
            : new CollectionBounds(0, 0, crossExtent, 96);

        Console.WriteLine($"{orientation} collection, cross offer {crossExtent:g}, content {Size(arrangement.ContentSize)}");
        foreach (var item in arrangement)
        {
            var bounds = item.Bounds;
            var fulfillment = item.Proposition is { } plan ? $"{plan.Presentation} {Size(plan.Size)}"
                : $"Fallback ({item.Fulfillment})";
            Console.WriteLine($"[{item.Index}] ({bounds.Left:g}, {bounds.Top:g}) {Size((bounds.Width, bounds.Height))}  {fulfillment}");
        }
        Console.WriteLine($"Items intersecting the first 96 logical pixels: {string.Join(", ", arrangement.Intersecting(viewport).Select(item => item.Index))}");
        return 0;
    }

    private static string Size((float Width, float Height) size) => $"{size.Width:g} x {size.Height:g}";

    private static int Usage()
    {
        Console.Error.WriteLine("Usage: CrystalLayoutDemo --collection [vertical|horizontal] [cross-extent]");
        return 2;
    }
}
