using CrystalCatalystLibrary.net;
using CrystalSkia.net;
using SkiaSharp;

namespace CrystalCursorDemo;

// Pixels and their format descriptor stay stable; a changed frame is drawn only on demand.
internal sealed class CursorArtwork : IDisposable
{
    private const int Width = 128;
    private const int ArtworkHeight = 32;
    private readonly SKBitmap bitmap;
    private readonly SKCanvas canvas;
    private readonly SKTypeface face = SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold);
    private readonly SKFont font;
    private readonly SKPaint paint = new() { IsAntialias = true };
    private readonly SKPath pointer = new();
    private readonly Svg.Skia.SKSvg? rotor;
    private PixData pixels;
    private string text;
    private float angle;

    internal CursorArtwork(string text, bool animated = false)
    {
        this.text = text;
        // Keep the artwork and hotspot at the same coordinates. The clear in Render
        // also clears the bottom padding when Windows uses a square cursor surface.
        int height = OperatingSystem.IsWindows() ? Width : ArtworkHeight;
        bitmap = new SKBitmap(new SKImageInfo(Width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        canvas = new SKCanvas(bitmap);
        font = new SKFont(face, 13);
        pixels = bitmap.ToPixDataView();
        pointer.MoveTo(3, 3);
        pointer.LineTo(17, 17);
        pointer.LineTo(11, 17);
        pointer.LineTo(14, 24);
        pointer.LineTo(10, 26);
        pointer.LineTo(7, 19);
        pointer.LineTo(3, 23);
        pointer.Close();
        if (animated)
            rotor = Crystal.SKSvgFromText("""
                <svg xmlns="http://www.w3.org/2000/svg" width="24" height="24">
                  <path fill="#67e8f9" d="M12 1 L15 9 L23 12 L15 15 L12 23 L9 15 L1 12 L9 9 Z"/>
                  <circle cx="12" cy="12" r="3" fill="#111b2a"/>
                </svg>
                """);
        Provider = new CustomCrystalCursor(Render);
    }

    internal CustomCrystalCursor Provider { get; }

    internal void SetText(string value)
    {
        if (text == value) return;
        text = value;
        Provider.Invalidate();
    }

    internal void SetAngle(float value)
    {
        if (angle == value) return;
        angle = value;
        Provider.Invalidate();
    }

    private (PixData, int, int) Render()
    {
        canvas.Clear(SKColors.Transparent);
        paint.Style = SKPaintStyle.Fill;
        paint.Color = new SKColor(16, 29, 43, 235);
        float width = rotor is null ? Math.Min(103, font.MeasureText(text, paint) + 14) : 89;
        canvas.DrawRoundRect(new SKRect(20, 2, 20 + width, 25), 5, 5, paint);
        paint.Color = SKColors.White;
        canvas.DrawText(text, 27, 18, font, paint);
        if (rotor?.Picture is { } picture)
        {
            int saved = canvas.Save();
            canvas.Translate(95, 13);
            canvas.RotateDegrees(angle);
            canvas.Scale(.72f);
            canvas.Translate(-12, -12);
            canvas.DrawPicture(picture);
            canvas.RestoreToCount(saved);
        }

        paint.Color = SKColors.Black;
        paint.Style = SKPaintStyle.Stroke;
        paint.StrokeWidth = 2;
        canvas.DrawPath(pointer, paint);
        paint.Style = SKPaintStyle.Fill;
        paint.Color = SKColors.White;
        canvas.DrawPath(pointer, paint);
        canvas.Flush();
        return (pixels, 3, 3);
    }

    public void Dispose()
    {
        canvas.Dispose();
        pixels.Dispose(); // The view owns its descriptor; the bitmap owns its pixels.
        bitmap.Dispose();
        rotor?.Dispose();
        pointer.Dispose();
        paint.Dispose();
        font.Dispose();
        face.Dispose();
    }
}
