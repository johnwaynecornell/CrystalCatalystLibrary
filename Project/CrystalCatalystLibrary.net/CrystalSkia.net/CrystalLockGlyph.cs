using CrystalCatalystLibrary.net;
using SkiaSharp;

namespace CrystalSkia.net;

/// <summary>Visual lock state only: the caller supplies meaning, style and interaction.</summary>
public static class CrystalLockGlyph
{
    /// <summary>Draw a square lock centered in the supplied rectangle. The canvas is borrowed.</summary>
    public static void Draw(SKCanvas canvas, SKRect bounds, bool locked, SKColor stroke, SKColor? body = null)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        if (!float.IsFinite(bounds.Width) || !float.IsFinite(bounds.Height) || bounds.Width <= 0 || bounds.Height <= 0) return;
        float size = Math.Min(bounds.Width, bounds.Height);
        using var restore = new SKAutoCanvasRestore(canvas, true);
        canvas.ClipRect(bounds);
        canvas.Translate(bounds.MidX - size / 2, bounds.MidY - size / 2);
        canvas.Scale(size / 28);
        using var line = new SKPaint
        {
            IsAntialias = true, Color = stroke, Style = SKPaintStyle.Stroke,
            StrokeWidth = 2.1f, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round
        };
        using var shackle = new SKPath();
        shackle.MoveTo(9, 12); shackle.LineTo(9, 8);
        shackle.CubicTo(9, 1, 19, 1, 19, 8);
        if (locked) shackle.LineTo(19, 12);
        canvas.DrawPath(shackle, line);
        using var shape = new SKRoundRect(new SKRect(5.5f, 12, 22.5f, 25), 3, 3);
        if (body is { } fillColor)
        {
            using var fill = new SKPaint { IsAntialias = true, Color = fillColor };
            canvas.DrawRoundRect(shape, fill);
        }
        canvas.DrawRoundRect(shape, line);
        canvas.DrawCircle(14, 17.5f, 1, line);
        canvas.DrawLine(14, 19, 14, 21, line);
    }

    /// <summary>Create an independent transparent image; the caller owns and disposes it.</summary>
    public static SKImage CreateImage(bool locked, SKColor stroke, SKColor? body = null, int width = 28, int height = 28)
    {
        if (width <= 0 || width > 4096 || height <= 0 || height > 4096 || (long)width * height > 4_194_304)
            throw new ArgumentOutOfRangeException(nameof(width), "Invalid glyph raster dimensions.");
        using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul))
            ?? throw new InvalidOperationException("Could not allocate lock glyph.");
        surface.Canvas.Clear(SKColors.Transparent);
        Draw(surface.Canvas, new SKRect(0, 0, width, height), locked, stroke, body);
        return surface.Snapshot();
    }

    /// <summary>Realize with a bottom baseline and caller-selected logical size/raster scale.
    /// The returned realization owns its image; the instance borrows it.</summary>
    public static Realization Realize(bool locked, SKColor stroke, SKColor? body = null,
        int width = 28, int height = 28, float rasterScale = 1)
    {
        if (width <= 0 || height <= 0 || !float.IsFinite(rasterScale) || rasterScale <= 0)
            throw new ArgumentOutOfRangeException(nameof(rasterScale));
        var image = CreateImage(locked, stroke, body, checked((int)Math.Ceiling(width * (double)rasterScale)),
            checked((int)Math.Ceiling(height * (double)rasterScale)));
        return new Realization(new GlyphInstance(locked ? "lock" : "unlock", image,
            new GlyphMetrics(width, 0, -height, width, height, height, 0)));
    }

    public sealed class Realization : IDisposable
    {
        private bool disposed;
        public GlyphInstance Instance { get; }
        internal Realization(GlyphInstance instance) => Instance = instance;
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Instance.Image?.Dispose();
        }
    }
}
