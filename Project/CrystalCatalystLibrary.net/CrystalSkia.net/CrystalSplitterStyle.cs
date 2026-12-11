using System.Drawing;
using SkiaSharp;

namespace CrystalSkia.net;

/// <summary>Frame, divider, and interior spacing for a CrystalSplitter.</summary>
public sealed record CrystalSplitterStyle
{
    public SKColor Background { get; init; } = SKColors.Transparent;
    public SKColor Border { get; init; } = SKColors.Transparent;
    public float BorderThickness { get; init; } = 1;
    public float CornerRadius { get; init; }
    public SizeF Padding { get; init; }
    public float DividerExtent { get; init; } = 8;
    public SKColor Divider { get; init; } = new(115, 134, 159, 115);
    public SKColor HoverDivider { get; init; } = new(120, 168, 205);
    public SKColor ActiveDivider { get; init; } = new(100, 205, 229);
    public static CrystalSplitterStyle Default { get; } = new();

    internal void Validate()
    {
        Measure(BorderThickness, nameof(BorderThickness));
        Measure(CornerRadius, nameof(CornerRadius));
        Measure(Padding.Width, nameof(Padding));
        Measure(Padding.Height, nameof(Padding));
        Measure(DividerExtent, nameof(DividerExtent));
    }

    private static void Measure(float value, string parameter)
    {
        if (!float.IsFinite(value) || value < 0) throw new ArgumentOutOfRangeException(parameter);
    }
}
