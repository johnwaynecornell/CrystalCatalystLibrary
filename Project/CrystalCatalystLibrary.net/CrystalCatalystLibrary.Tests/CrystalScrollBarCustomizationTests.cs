using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalSkia.net;
using SkiaSharp;
using Xunit;

namespace CrystalCatalystLibrary.Tests;

public sealed class CrystalScrollBarCustomizationTests
{
    [Fact]
    public void DrawOverrideIsLocalAndClippedAndKeepsThumbInteraction()
    {
        using var bar = new CrystalScrollBar(new RectangleF(10, 8, 12, 80)) { ViewportRatio = .25f, Offset = .5f };
        int redraws = 0;
        bar.RedrawRequested += () => redraws++;
        CrystalScrollBarVisual visual = default;
        bar.Style = bar.Style with
        {
            Draw = (canvas, state) =>
            {
                visual = state;
                using var paint = new SKPaint { Color = SKColors.Red };
                canvas.DrawRect(state.Thumb, paint);
                canvas.Translate(500, 0);
            }
        };
        Assert.Equal(1, redraws);
        bar.PointerDown(new PointF(5, 35), CrystalMouseButton.Left);

        using var bitmap = new SKBitmap(40, 100);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Blue);
        var original = canvas.TotalMatrix;
        bar.OnDraw(canvas);
        Assert.Equal(original, canvas.TotalMatrix);
        Assert.Equal(SKRect.Create(0, 30, 12, 20), visual.Thumb);
        Assert.True(visual.IsDragging);
        Assert.Equal(SKColors.Blue, bitmap.GetPixel(10, 10));
        Assert.Equal(SKColors.Red, bitmap.GetPixel(13, 40));
        bar.PointerMove(new PointF(5, 50));
        Assert.Equal(.75f, bar.Offset);
        bar.CancelPointerCapture();
    }

    [Fact]
    public void EditorScrollBarStyleIsVisualAndPreservesPresentationState()
    {
        using var editor = new CrystalTextEditor(new RectangleF(0, 0, 130, 60))
        {
            MultiLine = true,
            Text = string.Join('\n', Enumerable.Repeat(new string('M', 80), 20))
        };
        int redraws = 0;
        var draws = new List<ScrollBarOrientation>();
        var state = editor.CaptureState().ToJsonString();
        editor.RedrawRequested += () => redraws++;
        editor.ScrollBarStyle = CrystalScrollBarStyle.Default with
        {
            BackgroundColor = Color.Transparent,
            Draw = (_, geometry) => draws.Add(geometry.Orientation)
        };
        Assert.Equal(1, redraws);
        Assert.Equal(state, editor.CaptureState().ToJsonString());
        using var bitmap = new SKBitmap(130, 60);
        using var canvas = new SKCanvas(bitmap);
        editor.OnDraw(canvas);
        Assert.Equal(new[] { ScrollBarOrientation.Horizontal, ScrollBarOrientation.Vertical }, draws);
    }
}
