using System.Drawing;
using CrystalSkia.net;
using SkiaSharp;
using Xunit;

namespace CrystalCatalystLibrary.Tests;

public class CrystalVisualInvalidationTests
{
    [Fact]
    public void NestedVisualChangesKeepLayoutFocusAndDetachCleanly()
    {
        using var original = MakeImage(16, SKColors.Red);
        using var replacement = MakeImage(16, SKColors.Blue);
        using var resized = MakeImage(24, SKColors.Green);
        using var image = new CrystalImage(original);
        using var button = new CrystalButton(image: image);
        using var inner = new CrystalLayoutHost(button.Layout);
        using var root = new CrystalLayoutHost(inner.Layout);
        inner.Bind(button);
        root.Bind(inner);

        int layouts = 0, redraws = 0;
        root.LayoutChanged += () => layouts++;
        root.RedrawRequested += () => redraws++;
        var accepted = root.Layout.Suggest((100, 100)).First();
        root.Layout.Arrange(accepted, (13, 17));
        root.SetFocus(true);
        var bounds = image.Bounds;

        image.Image = replacement;
        button.Background = SKColors.Transparent;
        button.DrawFrame = (_, _) => { };
        Assert.Equal(3, redraws);
        Assert.Equal(0, layouts);
        Assert.Equal(bounds, image.Bounds);
        Assert.Same(accepted, root.Accepted);
        Assert.Same(button, root.FocusedLeaf);

        image.Image = resized;
        Assert.Equal(1, layouts);
        Assert.Null(root.Accepted);
        Assert.True(inner.Unbind(button.Layout));
        button.Background = SKColors.Red;
        image.Image = original;
        Assert.Equal(3, redraws);
        Assert.Equal(1, layouts);

        // Borrowed images stay usable after replacement.
        Assert.Equal(16, replacement.Width);
    }

    [Fact]
    public void OwnedImageReplacementDisposesOnlyThePreviousImage()
    {
        using var original = MakeImage(16, SKColors.Red);
        using var replacement = MakeImage(16, SKColors.Blue);
        using var image = new CrystalImage(original, ownsImage: true);
        image.Image = original;
        Assert.NotEqual(IntPtr.Zero, original.Handle);
        image.Image = replacement;
        Assert.Equal(IntPtr.Zero, original.Handle);
        Assert.NotEqual(IntPtr.Zero, replacement.Handle);
        image.Dispose();
        image.Dispose();
        Assert.Equal(IntPtr.Zero, replacement.Handle);
    }

    [Fact]
    public void CircularFrameReadsApplicationAndInteractionState()
    {
        using var button = new CrystalButton { Bounds = new RectangleF(4, 4, 24, 24) };
        using var bitmap = new SKBitmap(32, 32);
        using var canvas = new SKCanvas(bitmap);
        bool selected = false;
        button.DrawFrame = (surface, control) =>
        {
            var bounds = control.Bounds;
            var color = !control.Enabled ? SKColors.Gray : control.IsPressed ? SKColors.Navy :
                control.IsHovered ? SKColors.Cyan : selected ? SKColors.Blue : SKColors.Silver;
            using var paint = new SKPaint { Color = color, IsAntialias = true };
            surface.DrawCircle(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2, 8, paint);
            if (control.IsFocused && control.Enabled)
            {
                paint.Color = SKColors.White;
                paint.Style = SKPaintStyle.Stroke;
                paint.StrokeWidth = 2;
                surface.DrawCircle(16, 16, 10, paint);
            }
        };

        AssertColor(SKColors.Silver);
        selected = true;
        button.RequestRedraw();
        AssertColor(SKColors.Blue);
        button.SetFocus(true);
        AssertColor(SKColors.Blue);
        Assert.Equal(SKColors.White, bitmap.GetPixel(16, 6));
        button.SetPointerOver(true);
        AssertColor(SKColors.Cyan);
        button.PointerDown(new PointF(12, 12), CrystalCatalystLibrary.net.CrystalMouseButton.Left);
        AssertColor(SKColors.Navy);
        button.Enabled = false;
        AssertColor(SKColors.Gray);

        void AssertColor(SKColor color)
        {
            canvas.Clear(SKColors.Transparent);
            button.OnDraw(canvas);
            Assert.Equal(color, bitmap.GetPixel(16, 16));
            Assert.Equal(0, bitmap.GetPixel(4, 4).Alpha);
        }
    }

    private static SKImage MakeImage(int size, SKColor color)
    {
        using var bitmap = new SKBitmap(size, size);
        bitmap.Erase(color);
        return SKImage.FromBitmap(bitmap);
    }
}
