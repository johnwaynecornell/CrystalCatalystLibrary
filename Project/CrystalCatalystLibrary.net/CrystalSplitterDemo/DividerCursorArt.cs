using CrystalCatalystLibrary.net;
using CrystalSkia.net;
using SkiaSharp;

namespace CrystalSplitterDemo;

internal sealed class DividerCursorArt(bool horizontal) : IDisposable
{
    private SKBitmap? bitmap;
    private PixData pixels;

    public CustomCrystalCursor CreateProvider(bool animated)
    {
        CustomCrystalCursor? provider = null;
        provider = new CustomCrystalCursor(() => DrawFrame(animated ? provider!.AnimationTime : 0))
        {
            TickInterval = 1.0 / 30
        };
        if (animated) provider.OnCursorTick = (cursor, _) => cursor.Invalidate();
        return provider;
    }

    private (PixData, int, int) DrawFrame(double time)
    {
        const int center = 16;
        if (bitmap is null)
        {
            bitmap = new SKBitmap(new SKImageInfo(33, 33, SKColorType.Rgba8888, SKAlphaType.Premul));
            pixels = bitmap.ToPixDataView();
        }

        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        canvas.Translate(center, center);
        if (!horizontal) canvas.RotateDegrees(90);
        float reach = 10 + 2 * MathF.Sin((float)time * 6);
        using var path = new SKPath();
        path.MoveTo(-reach, 0);
        path.LineTo(reach, 0);
        path.MoveTo(-reach + 4, -4);
        path.LineTo(-reach, 0);
        path.LineTo(-reach + 4, 4);
        path.MoveTo(reach - 4, -4);
        path.LineTo(reach, 0);
        path.LineTo(reach - 4, 4);
        using var paint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round,
            StrokeJoin = SKStrokeJoin.Round, StrokeWidth = 5, Color = new SKColor(12, 24, 40) };
        canvas.DrawPath(path, paint);
        paint.StrokeWidth = 2;
        paint.Color = horizontal ? new SKColor(125, 230, 247) : new SKColor(241, 189, 126);
        canvas.DrawPath(path, paint);
        canvas.Flush();
        return (pixels, center, center);
    }

    public void Dispose()
    {
        if (bitmap is null) return;
        pixels.Dispose();
        bitmap.Dispose();
        bitmap = null;
    }
}
