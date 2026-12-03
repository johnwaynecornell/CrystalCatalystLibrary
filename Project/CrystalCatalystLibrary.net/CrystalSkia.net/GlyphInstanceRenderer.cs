using CrystalCatalystLibrary.net;
using SkiaSharp;

namespace CrystalSkia.net;

internal static class GlyphInstanceRenderer
{
    public static GlyphInstance Render(string glyph, SKFont font, SKPaint suggestion, float scale, bool rasterize = true, bool limitRaster = false)
    {
        // Isolated images support color, antialiasing and bounded strokes. Filters, shaders,
        // path effects and destination-dependent blending have no effect here.
        using var paint = new SKPaint
        {
            Color = suggestion.Color,
            IsAntialias = suggestion.IsAntialias,
            Style = suggestion.Style,
            StrokeWidth = float.IsFinite(suggestion.StrokeWidth) ? Math.Max(0, suggestion.StrokeWidth) : 0,
            StrokeJoin = SKStrokeJoin.Round
        };
        float advance = Math.Max(0, font.MeasureText(glyph, out var bounds));
        var fontMetrics = font.Metrics;
        float ascent = Math.Max(0, -fontMetrics.Ascent);
        float descent = Math.Max(0, fontMetrics.Descent);
        if (bounds.IsEmpty)
            return new GlyphInstance(glyph, null, new GlyphMetrics(advance, 0, 0, 0, 0, ascent, descent));

        float strokePadding = paint.Style == SKPaintStyle.Fill ? 0 : paint.StrokeWidth * scale / 2;
        // Leave room for coverage at fractional edges and for a device-pixel hairline.
        float padding = strokePadding + 2;
        float left = MathF.Floor(bounds.Left * scale - padding);
        float top = MathF.Floor(bounds.Top * scale - padding);
        float rasterWidth = MathF.Ceiling(bounds.Right * scale + padding) - left;
        float rasterHeight = MathF.Ceiling(bounds.Bottom * scale + padding) - top;
        if (limitRaster && (!(rasterWidth <= 4096) || !(rasterHeight <= 4096) ||
                            (double)rasterWidth * rasterHeight > 4_194_304))
            throw new GlyphRasterLimitException();
        int width = checked((int)rasterWidth);
        int height = checked((int)rasterHeight);
        float bearingY = top / scale;
        float logicalHeight = height / scale;
        var metrics = new GlyphMetrics(advance, left / scale, bearingY, width / scale, logicalHeight,
            Math.Max(ascent, -bearingY), Math.Max(descent, bearingY + logicalHeight));
        if (!rasterize) return new GlyphInstance(glyph, null, metrics);
        using var surface = SKSurface.Create(new SKImageInfo(width, height, SKImageInfo.PlatformColorType, SKAlphaType.Premul))
            ?? throw new InvalidOperationException("Could not allocate a glyph image.");
        surface.Canvas.Clear(SKColors.Transparent);
        surface.Canvas.Translate(-left, -top);
        surface.Canvas.Scale(scale);
        surface.Canvas.DrawText(glyph, 0, 0, font, paint);
        return new GlyphInstance(glyph, surface.Snapshot(), metrics);
    }
}

internal sealed class GlyphRasterLimitException : InvalidOperationException;
