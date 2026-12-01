using CrystalCatalystLibrary.net;
using SkiaSharp;

namespace CrystalSkia.net;

/// <summary>A realized text element. The image is borrowed from its owning context.</summary>
public sealed class GlyphInstance
{
    internal GlyphInstance(string glyph, SKImage? image, GlyphMetrics metrics)
    {
        Glyph = glyph;
        Image = image;
        Metrics = metrics;
    }

    public string Glyph { get; }
    public SKImage? Image { get; }
    public GlyphMetrics Metrics { get; }
}
