using CrystalSkia.net;
using SkiaSharp;
using Xunit;

namespace CrystalCatalystLibrary.Tests;

public class GlyphRealizationTests
{
    [Fact]
    public void ContextOwnsImagesAndInvokesPaintOnlyForNewRealizations()
    {
        using var font = new SKFont(SKTypeface.FromFamilyName("Arial"), 24);
        using var first = new GlyphContext(() => font);
        using var second = new GlyphContext(() => font);
        int calls = 0;
        SKColor color = SKColors.Red;
        first.SuggestPaint = (glyph, paint) =>
        {
            Assert.Equal("A", glyph);
            calls++;
            paint.Color = color;
        };
        second.SuggestPaint = (_, paint) => paint.Color = SKColors.Blue;

        var line = new GlyphLine("AAA", first);
        var initial = first.Get("A");
        Assert.All(line.Glyphs, glyph => Assert.Same(initial, glyph));
        Assert.Equal(SKColors.Red, InteriorColor(initial));
        Assert.Equal(SKColors.Blue, InteriorColor(second.Get("A")));

        using var target = new SKBitmap(150, 50);
        using var canvas = new SKCanvas(target);
        line.Draw(canvas, 5, 35);
        line.Draw(canvas, 5, 35);
        Assert.Equal(1, calls);
        color = SKColors.Green;
        Assert.Same(initial, first.Get("A"));
        first.Invalidate();
        Assert.Equal(IntPtr.Zero, initial.Image!.Handle);
        Assert.Throws<InvalidOperationException>(() => line.Draw(canvas, 5, 35));

        var replacement = first.Get("A");
        Assert.Equal(SKColors.Green, InteriorColor(replacement));
        Assert.Equal(2, calls);
        first.RasterScale = 2;
        Assert.Equal(IntPtr.Zero, replacement.Image!.Handle);
        var scaled = first.Get("A");
        Assert.Equal(initial.Metrics.AdvanceX, scaled.Metrics.AdvanceX);
        Assert.Equal(scaled.Metrics.Width * 2, scaled.Image!.Width);
        first.Dispose();
        Assert.Equal(IntPtr.Zero, scaled.Image.Handle);
        Assert.Throws<ObjectDisposedException>(() => first.Get("A"));
    }

    [Theory]
    [InlineData("j", 0, 1)]
    [InlineData("g", 4.5f, 1.5f)]
    [InlineData("f", 9, 2)]
    public void ImagesContainInkWithRoomAtRasterEdges(string text, float stroke, float scale)
    {
        using var font = new SKFont(SKTypeface.FromFamilyName("Arial"), 35.5f) { SkewX = -.38f, Subpixel = true };
        using var context = new GlyphContext(() => font) { RasterScale = scale };
        context.SuggestPaint = (_, paint) =>
        {
            paint.Style = stroke == 0 ? SKPaintStyle.Fill : SKPaintStyle.StrokeAndFill;
            paint.StrokeWidth = stroke;
            paint.BlendMode = SKBlendMode.Clear;
        };
        var glyph = context.Get(text);
        using var bitmap = SKBitmap.FromImage(glyph.Image!);
        var metrics = glyph.Metrics;
        Assert.Equal(font.MeasureText(text), metrics.AdvanceX);
        Assert.Equal(bitmap.Width / scale, metrics.Width);
        Assert.Equal(bitmap.Height / scale, metrics.Height);
        Assert.True(metrics.BearingY < 0);
        Assert.True(metrics.Ascent >= -metrics.BearingY);
        Assert.True(metrics.Descent >= metrics.BearingY + metrics.Height);
        if (text == "j") Assert.True(metrics.BearingX < 0);
        if (text == "f") Assert.True(metrics.BearingX + metrics.Width > metrics.AdvanceX);
        Assert.Contains(bitmap.Pixels, pixel => pixel.Alpha == 255);
        for (int x = 0; x < bitmap.Width; x++)
        {
            Assert.Equal(0, bitmap.GetPixel(x, 0).Alpha);
            Assert.Equal(0, bitmap.GetPixel(x, bitmap.Height - 1).Alpha);
        }
        for (int y = 0; y < bitmap.Height; y++)
        {
            Assert.Equal(0, bitmap.GetPixel(0, y).Alpha);
            Assert.Equal(0, bitmap.GetPixel(bitmap.Width - 1, y).Alpha);
        }
    }

    [Fact]
    public void LineMapsProportionalAdvancesAndGraphemeOffsets()
    {
        using var font = new SKFont(SKTypeface.FromFamilyName("Arial"), 25.5f) { Subpixel = true };
        using var context = new GlyphContext(() => font);
        var line = new GlyphLine("Wi\u0301 ", context);
        float wide = context.Get("W").Metrics.AdvanceX;
        float narrow = context.Get("i\u0301").Metrics.AdvanceX;
        float space = context.Get(" ").Metrics.AdvanceX;
        Assert.True(wide > narrow);
        Assert.True(space > 0);
        Assert.Null(context.Get(" ").Image);
        Assert.Equal(wide, line.GetCaretX(1));
        Assert.Equal(wide + narrow, line.GetCaretX(2));
        Assert.Equal(wide + narrow + space, line.Width);
        Assert.Equal(3, line.GetSourceOffset(2));
        Assert.Equal(2, line.GetInsertionIndex(2));
        Assert.Equal(0, line.HitTest(wide / 2 - .01f));
        Assert.Equal(1, line.HitTest(wide / 2 + .01f));
        Assert.Equal(2, line.HitTest(wide + .9f * narrow));
        Assert.Equal(3, line.HitTest(line.Width));
        var empty = new GlyphLine("", context);
        Assert.Equal(0, empty.HitTest(100));
        Assert.Equal(0, empty.Width);
        Assert.True(empty.Ascent > 0);
        Assert.True(empty.Descent > 0);
        var blank = new GlyphLine(" ", context);
        Assert.Equal(empty.Ascent, blank.Ascent);
        Assert.Equal(empty.Descent, blank.Descent);
    }

    private static SKColor InteriorColor(GlyphInstance glyph)
    {
        using var bitmap = SKBitmap.FromImage(glyph.Image!);
        return bitmap.Pixels.First(pixel => pixel.Alpha == 255);
    }
}
