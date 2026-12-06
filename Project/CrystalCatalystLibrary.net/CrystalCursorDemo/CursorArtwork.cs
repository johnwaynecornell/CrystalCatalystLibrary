using CrystalCatalystLibrary.net;
using CrystalSkia.net;
using SkiaSharp;

namespace CrystalCursorDemo;

// Pixels and their format descriptor stay stable; a changed frame is drawn only on demand.
internal sealed class CursorArtwork : IDisposable
{
    private readonly SKBitmap bitmap = new(new SKImageInfo(128, 32, SKColorType.Bgra8888, SKAlphaType.Premul));
    private readonly SKCanvas canvas;
    private readonly SKTypeface face = SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold);
    private readonly SKFont font;
    private readonly SKPaint paint = new() { IsAntialias = true };
    private readonly SKPath pointer = new();
    private Svg.Skia.SKSvg? rotor;
    private PixData pixels;
    private string text;
    private float angle;
    private bool spinning;
    private double? spinStart;

    internal CursorArtwork(string text)
    {
        this.text = text;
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
        Provider = new CustomCrystalCursor(Render)
        {
            OnCursorActivated = (cursor, time) => RestartSpin(cursor, time),
            OnCursorTick = Tick
        };
    }

    internal CustomCrystalCursor Provider { get; }

    // Configuration mutates this artwork and is shared by every control using its provider.
    internal CursorArtwork WithText(string value)
    {
        if (text != value)
        {
            text = value;
            Provider.Invalidate();
        }
        return this;
    }

    internal CursorArtwork WithSpin()
    {
        if (spinning) return this;
        rotor ??= Crystal.SKSvgFromText("""
            <svg xmlns="http://www.w3.org/2000/svg" width="24" height="24">
              <path fill="#67e8f9" d="M12 1 L15 9 L23 12 L15 15 L12 23 L9 15 L1 12 L9 9 Z"/>
              <circle cx="12" cy="12" r="3" fill="#111b2a"/>
            </svg>
            """);
        spinning = true;
        RestartSpin(Provider, null);
        return this;
    }

    internal void StopSpin()
    {
        if (!spinning) return;
        spinning = false;
        Provider.Invalidate();
    }

    private void RestartSpin(CustomCrystalCursor cursor, double? timeSeconds)
    {
        if (!spinning) return;
        spinStart = timeSeconds;
        angle = 0;
        cursor.Invalidate();
    }

    private void Tick(CustomCrystalCursor cursor, double timeSeconds)
    {
        if (!spinning) return;
        if (spinStart is null || timeSeconds < spinStart.Value) spinStart = timeSeconds;
        const double frameSeconds = .035;
        float nextAngle = (float)(Math.Floor((timeSeconds - spinStart.Value) / frameSeconds) % 60) * 6;
        if (angle == nextAngle) return;
        angle = nextAngle;
        cursor.Invalidate();
    }

    private (PixData, int, int) Render()
    {
        canvas.Clear(SKColors.Transparent);
        paint.Style = SKPaintStyle.Fill;
        paint.Color = new SKColor(16, 29, 43, 235);
        float width = spinning ? 89 : Math.Min(103, font.MeasureText(text, paint) + 14);
        canvas.DrawRoundRect(new SKRect(20, 2, 20 + width, 25), 5, 5, paint);
        paint.Color = SKColors.White;
        canvas.DrawText(text, 27, 18, font, paint);
        if (spinning && rotor?.Picture is { } picture)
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
