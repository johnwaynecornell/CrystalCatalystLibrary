using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalSkia.net;
using SkiaSharp;
using Xunit;

namespace CrystalCatalystLibrary.Tests;

public sealed class SliderOrientationTests
{
    [Theory]
    [InlineData(SliderOrientation.Horizontal)]
    [InlineData(SliderOrientation.Vertical)]
    public void LocalPointerAndDirectionalKeysUseTheSameBoundedAxis(SliderOrientation orientation)
    {
        bool vertical = orientation == SliderOrientation.Vertical;
        float external = 15;
        int writes = 0;
        var changes = new List<float>();
        using var slider = new CrystalSlider(() => external, v => { writes++; external = Math.Min(v, 8); },
            minimum: -10, maximum: 10) { Orientation = orientation };
        slider.Bounds = vertical ? new(20, 30, 20, 112) : new(20, 30, 112, 20);
        slider.UserValueChanged += changes.Add;
        Assert.True(slider.Extended);
        Assert.Equal(10, slider.DisplayValue);

        // Positions are local even when the drawing rectangle is translated.
        PointF At(float along) => vertical ? new(10, 112 - along) : new(along, 10);
        slider.PointerDown(At(56), CrystalMouseButton.Left);
        slider.PointerUp(At(56), CrystalMouseButton.Left);
        Assert.Equal(0, external);
        Assert.Equal(1, writes);
        slider.PointerDown(At(6), CrystalMouseButton.Left);
        Assert.Equal(-10, external);
        slider.PointerMove(At(150)); // captured pointer beyond maximum
        Assert.Equal(8, external); // normalized by authoritative setter
        slider.CancelPointerCapture();
        int before = writes;
        slider.PointerMove(At(6));
        slider.PointerUp(At(6), CrystalMouseButton.Left);
        Assert.Equal(before, writes);
        Assert.Equal(new[] { 0f, -10f, 8f }, changes);

        slider.KeyDown(KeyCode.Home, false, false);
        Assert.Equal(-10, external);
        slider.KeyDown(vertical ? KeyCode.Up : KeyCode.Right, false, false);
        Assert.Equal(-9.8f, external, 4);
        slider.KeyDown(vertical ? KeyCode.Down : KeyCode.Left, false, false);
        Assert.Equal(-10, external, 4);
        before = writes;
        slider.KeyDown(vertical ? KeyCode.Right : KeyCode.Up, false, false);
        Assert.Equal(before, writes);
        slider.KeyDown(KeyCode.End, false, false);
        Assert.Equal(8, external);

        external = -15;
        before = writes;
        int count = changes.Count;
        slider.Mode = CrystalSliderMode.Bounded;
        slider.Refresh();
        Assert.False(slider.Extended);
        Assert.Equal(-10, slider.Value);
        Assert.Equal(-15, external);
        Assert.Equal(before, writes);
        Assert.Equal(count, changes.Count);
        slider.Mode = CrystalSliderMode.Open;
        Assert.True(slider.Extended);
        Assert.Equal(-15, slider.Value);
    }

    [Fact]
    public void OrientationChangesOnlyPresentationAndEndsCurrentDrag()
    {
        using var slider = new CrystalSlider(value: 1.5f, mode: CrystalSliderMode.Open);
        Assert.Equal(SliderOrientation.Horizontal, slider.Orientation);
        slider.Bounds = new(10, 20, 100, 100);
        int changes = 0, redraws = 0;
        slider.UserValueChanged += _ => changes++;
        slider.RedrawRequested += () => redraws++;
        slider.Orientation = SliderOrientation.Vertical;
        Assert.Equal(1.5f, slider.Value);
        Assert.True(slider.Extended);
        Assert.Equal(0, changes);
        Assert.Equal(1, redraws);
        slider.Orientation = SliderOrientation.Vertical;
        Assert.Equal(1, redraws);
        Assert.Throws<ArgumentOutOfRangeException>(() => slider.Orientation = (SliderOrientation)999);

        slider.PointerDown(new(50, 50), CrystalMouseButton.Left);
        Assert.Equal(.5f, slider.Value);
        slider.Orientation = SliderOrientation.Horizontal;
        slider.PointerMove(new(90, 10));
        slider.PointerUp(new(90, 10), CrystalMouseButton.Left);
        Assert.Equal(.5f, slider.Value);
        Assert.Equal(1, changes);
        slider.Dispose();
        Assert.Throws<ObjectDisposedException>(() => slider.Orientation = SliderOrientation.Vertical);
    }

    [Theory]
    [InlineData(SliderOrientation.Horizontal)]
    [InlineData(SliderOrientation.Vertical)]
    public void TrackPaintsFromMinimumTowardMaximumAndShowsExtendedValues(SliderOrientation orientation)
    {
        bool vertical = orientation == SliderOrientation.Vertical;
        using var slider = new CrystalSlider(value: .25f, mode: CrystalSliderMode.Open)
        {
            Orientation = orientation,
            Style = new CrystalSliderStyle { Track = SKColors.Red, Accent = SKColors.Lime, Extended = SKColors.Blue }
        };
        using var bitmap = new SKBitmap(150, 150);
        using var canvas = new SKCanvas(bitmap);
        foreach (var size in new[] { (1f, 1f), (4f, 12f), vertical ? (20f, 112f) : (112f, 20f) })
        {
            var plan = Assert.Single(slider.Layout.Suggest(size));
            slider.Layout.Arrange(plan, (10, 10));
            slider.OnDraw(canvas);
        }
        canvas.Clear(SKColors.Transparent);
        slider.OnDraw(canvas);
        SKColor At(int along) => vertical ? bitmap.GetPixel(20, 122 - along) : bitmap.GetPixel(10 + along, 20);
        Assert.Equal(SKColors.Lime, At(15));
        Assert.Equal(SKColors.Lime, At(31)); // 25% thumb
        Assert.Equal(SKColors.Red, At(85));
        slider.Value = 2;
        canvas.Clear(SKColors.Transparent);
        slider.OnDraw(canvas);
        Assert.Equal(SKColors.Blue, At(85));
        slider.Value = -2;
        canvas.Clear(SKColors.Transparent);
        slider.OnDraw(canvas);
        Assert.Equal(SKColors.Blue, At(6)); // extended minimum thumb
        Assert.Equal(SKColors.Red, At(85));
    }
}
