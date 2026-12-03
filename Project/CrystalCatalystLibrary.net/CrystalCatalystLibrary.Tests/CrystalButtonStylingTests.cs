using System.Drawing;
using CrystalSkia.net;
using SkiaSharp;
using Xunit;

namespace CrystalCatalystLibrary.Tests;

public class CrystalButtonStylingTests
{
    [Fact]
    public void DefaultsAndConfigurableFramesDrawAtTheArrangedBounds()
    {
        using var button = new CrystalButton { Bounds = new RectangleF(12, 14, 33, 27) };
        using var bitmap = new SKBitmap(64, 64);
        using var canvas = new SKCanvas(bitmap);
        Assert.Equal(6, button.CornerRadius);
        Assert.Equal(1, button.BorderThickness);
        Assert.Equal(2, button.FocusBorderThickness);

        canvas.Clear(SKColors.Transparent);
        button.OnDraw(canvas);
        Assert.Equal(0, bitmap.GetPixel(12, 14).Alpha);
        Assert.Equal(button.Background, bitmap.GetPixel(25, 25));

        button.CornerRadius = 0;
        button.BorderThickness = 4;
        button.Border = SKColors.Magenta;
        button.OnDraw(canvas);
        Assert.Equal(SKColors.Magenta, bitmap.GetPixel(25, 14));
        Assert.NotEqual(0, bitmap.GetPixel(12, 14).Alpha);

        button.SetFocus(true);
        button.FocusBorderThickness = 5;
        button.FocusBorder = SKColors.Cyan;
        button.OnDraw(canvas);
        Assert.Equal(SKColors.Cyan, bitmap.GetPixel(25, 15));
        button.Background = SKColors.Transparent;
        button.FocusBorderThickness = 0;
        canvas.Clear(SKColors.Transparent);
        button.OnDraw(canvas);
        Assert.Equal(0, bitmap.GetPixel(25, 15).Alpha);
        Assert.Throws<ArgumentOutOfRangeException>(() => button.CornerRadius = -1);
        Assert.Throws<ArgumentOutOfRangeException>(() => button.BorderThickness = float.NaN);
        Assert.Throws<ArgumentOutOfRangeException>(() => button.FocusBorderThickness = float.PositiveInfinity);
    }

    [Fact]
    public void CustomFrameReplacesDefaultAndRestoresCanvasForContent()
    {
        int paintCalls = 0;
        using var text = new CrystalText("W", new AnsiSkiaRenderer(), (_, paint) =>
        {
            paintCalls++;
            paint.Color = SKColors.Red;
        });
        using var button = new CrystalButton(text);
        var plan = button.Layout.Suggest((100, 80)).First();
        button.Layout.Arrange(plan, (6, 11));
        int realized = paintCalls;
        button.Background = SKColors.Blue;
        button.CornerRadius = 0;
        bool frameCalled = false;
        button.DrawFrame = (canvas, styled) =>
        {
            frameCalled = true;
            Assert.Same(button, styled);
            Assert.Equal(6, styled.Bounds.X);
            canvas.Translate(500, 500);
            canvas.ClipRect(SKRect.Empty);
        };
        using var bitmap = new SKBitmap(100, 80);
        using var drawing = new SKCanvas(bitmap);
        drawing.Clear(SKColors.Transparent);
        button.OnDraw(drawing);
        Assert.True(frameCalled);
        Assert.Same(plan, button.Accepted);
        Assert.Equal(realized, paintCalls);
        Assert.Equal(SKMatrix.Identity, drawing.TotalMatrix);
        Assert.Contains(bitmap.Pixels, pixel => pixel == SKColors.Red);
        Assert.DoesNotContain(bitmap.Pixels, pixel => pixel == SKColors.Blue);
    }
}
