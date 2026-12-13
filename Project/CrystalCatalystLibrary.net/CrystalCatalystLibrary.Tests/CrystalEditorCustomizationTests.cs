using System.Drawing;
using CrystalCatalystLibrary.net;
using SkiaSharp;
using Xunit;

namespace CrystalCatalystLibrary.Tests;

public sealed class CrystalEditorCustomizationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CustomCaretReceivesLocalGeometryAndIsClippedAndIsolated(bool multiline)
    {
        using var editor = new CrystalTextEditor(new RectangleF(10, 8, 180, 80))
        {
            MultiLine = multiline, Padding = new SizeF(6, 5)
        };
        editor.SetFocus(true);
        int redraws = 0, draws = 0, layouts = 0;
        CrystalCaretVisual visual = default;
        ((ICrystalInvalidation)editor).LayoutChanged += () => layouts++;
        editor.RedrawRequested += () => redraws++;
        editor.DrawCaret = (canvas, state) =>
        {
            draws++;
            visual = state;
            canvas.DrawColor(SKColors.Red);
            canvas.Translate(700, 700);
            canvas.Save();
        };
        Assert.Equal(1, redraws);
        Assert.Equal(0, layouts);

        using var bitmap = new SKBitmap(220, 110);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Blue);
        var matrix = canvas.TotalMatrix;
        editor.OnDraw(canvas);
        Assert.Equal(matrix, canvas.TotalMatrix);
        Assert.Equal(1, draws);
        Assert.Equal(0, visual.TextOffset);
        Assert.Equal(6, visual.Position.X);
        Assert.Equal(SKRect.Create(6, 5, 168, 70), visual.Viewport);
        Assert.Equal(visual.Position.X, visual.InsertionCell.Left);
        Assert.True(visual.InsertionCell.Width >= 1);
        Assert.InRange(visual.Position.Y, visual.LineBounds.Top, visual.LineBounds.Bottom);
        Assert.Equal(SKColors.Black, bitmap.GetPixel(13, 14));
        Assert.Equal(SKColors.Red, bitmap.GetPixel(20, 18));
        Assert.Equal(SKColors.Blue, bitmap.GetPixel(5, 10));

        editor.OnIdle(1);
        editor.OnIdle(1.75);
        editor.OnDraw(canvas);
        Assert.Equal(1, draws);
        editor.SetFocus(false);
        editor.OnDraw(canvas);
        Assert.Equal(1, draws);
    }

    [Fact]
    public void ReadOnlyEditorScrollsOnWheelWithoutMovingCaret()
    {
        using var editor = new CrystalTextEditor(new RectangleF(0, 0, 180, 64))
        {
            MultiLine = true,
            IsReadOnly = true,
            Text = string.Join("\n", Enumerable.Repeat("Output", 40))
        };
        editor.ScrollBy(0, -float.MaxValue);
        int caret = editor.Caret;
        int redraws = 0;
        editor.RedrawRequested += () => redraws++;
        editor.PointerDown(new PointF(4, 4), CrystalMouseButton.WheelDown);
        Assert.True(editor.ScrollOffset.Y > 0);
        Assert.Equal(caret, editor.Caret);
        Assert.Equal(1, redraws);
    }

    [Fact]
    public void PaddedHitTestingAndSelectionUseTheSameInsertionCellsAsDrawing()
    {
        using var editor = new CrystalTextEditor(new RectangleF(0, 0, 300, 100))
        {
            MultiLine = true, Padding = new SizeF(25, 19), Text = "WWW\nWWW"
        };
        editor.SetFocus(true);
        editor.KeyDown(KeyCode.Home, false, true);
        CrystalCaretVisual visual = default;
        editor.DrawCaret = (_, state) => visual = state;
        using var bitmap = new SKBitmap(300, 100);
        using var canvas = new SKCanvas(bitmap);
        editor.OnDraw(canvas);
        Assert.Equal(0, visual.TextOffset);
        Assert.True(visual.Position.X >= 25);
        var start = new PointF(3, 3);
        var end = new PointF(visual.InsertionCell.Right, visual.LineBounds.MidY);
        editor.PointerDown(start, CrystalMouseButton.Left);
        editor.PointerMove(end);
        editor.PointerUp(end, CrystalMouseButton.Left);
        Assert.Equal("W", editor.SelectedText);
        editor.OnDraw(canvas);
        Assert.Equal(1, visual.TextOffset);
        Assert.InRange(visual.Position.X, end.X - .01f, end.X + .01f);
    }

    [Fact]
    public void PaddingReflowsWrappedTextAndRestoredOffsetsClampOnResize()
    {
        using var editor = new CrystalTextEditor(new RectangleF(0, 0, 180, 100))
        {
            MultiLine = true, WordWrap = true, Text = string.Join('\n', Enumerable.Repeat(new string('W', 60), 15))
        };
        float unpaddedHeight = editor.ContentSize.Height;
        editor.Padding = new SizeF(18, 8);
        Assert.True(editor.ContentSize.Height > unpaddedHeight);
        editor.WordWrap = false;
        editor.ScrollBy(45, 75);
        var saved = editor.CaptureState();
        using var replacement = new CrystalTextEditor(new RectangleF(0, 0, 180, 100))
        {
            MultiLine = true, Text = editor.Text, Padding = new SizeF(6, 5)
        };
        replacement.RestoreState(saved);
        Assert.Equal(new PointF(45, 75), replacement.ScrollOffset);
        replacement.Bounds = new RectangleF(0, 0, 1800, 1800);
        Assert.Equal(PointF.Empty, replacement.ScrollOffset);
        replacement.Padding = new SizeF(100, 100);
        replacement.Bounds = new RectangleF(0, 0, 9, 10);
        using var bitmap = new SKBitmap(9, 10);
        using var canvas = new SKCanvas(bitmap);
        replacement.OnDraw(canvas);
        replacement.PointerDown(new PointF(4, 4), CrystalMouseButton.Left);
        Assert.Equal(editor.Text, replacement.Text);
        Assert.Throws<ArgumentOutOfRangeException>(() => replacement.Padding = new SizeF(float.NaN, 1));
    }
}
