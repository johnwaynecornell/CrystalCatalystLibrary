using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalSkia.net;
using CrystalUIShowcase;
using SkiaSharp;
using Xunit;

namespace CrystalCatalystLibrary.Tests;

public sealed class PromotedControlsTests
{
    [Fact]
    public void OpenBindingKeepsExternalAuthorityAndUserOnlyNotifications()
    {
        float external = 15; int writes = 0, notifications = 0;
        using var slider = new CrystalSlider(() => external, v => { writes++; external = Math.Min(v, 8); },
            minimum: -10, maximum: 10);
        slider.UserValueChanged += _ => notifications++;
        slider.Bounds = new(0, 0, 112, 20);
        Assert.True(slider.Extended);
        Assert.Equal(10, slider.DisplayValue);
        slider.Refresh();
        slider.Mode = CrystalSliderMode.Bounded;
        Assert.False(slider.Extended);
        Assert.Equal(15, external);
        Assert.Equal(0, writes);
        slider.Mode = CrystalSliderMode.Open;
        slider.PointerDown(new(56, 10), CrystalMouseButton.Left);
        slider.PointerUp(new(56, 10), CrystalMouseButton.Left);
        Assert.Equal(0, external);
        Assert.Equal(1, writes);
        Assert.Equal(1, notifications);
        slider.KeyDown(KeyCode.End, false, false);
        Assert.Equal(8, external);
        Assert.Equal(2, notifications);
        slider.PointerDown(new(6, 10), CrystalMouseButton.Left);
        slider.CancelPointerCapture();
        int before = writes;
        slider.PointerMove(new(106, 10));
        slider.PointerUp(new(106, 10), CrystalMouseButton.Left);
        Assert.Equal(before, writes);
        slider.Dispose();
        slider.PointerMove(new(106, 10));
        Assert.Equal(before, writes);
    }

    [Fact]
    public void StandaloneModeAndLayoutDoNotRaiseUserEvents()
    {
        using var slider = new CrystalSlider(-2, 4, 6, CrystalSliderMode.Open);
        int events = 0; slider.UserValueChanged += _ => events++;
        Assert.Equal(6, slider.Value);
        Assert.Equal(4, slider.DisplayValue);
        slider.Mode = CrystalSliderMode.Bounded;
        Assert.Equal(4, slider.Value);
        slider.Value = -9;
        Assert.Equal(-2, slider.Value);
        Assert.Equal(0, events);
        slider.KeyDown(KeyCode.Home, false, false);
        Assert.Equal(0, events);
        slider.KeyDown(KeyCode.End, false, false);
        Assert.Equal(1, events);
        foreach (var size in new[] { (1f, 1f), (32f, 14f), (300f, 30f) })
        {
            var plan = Assert.Single(slider.Layout.Suggest(size));
            slider.Layout.Arrange(plan, (0, 0));
            using var bitmap = new SKBitmap((int)size.Item1, (int)size.Item2);
            using var canvas = new SKCanvas(bitmap);
            slider.OnDraw(canvas);
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => new CrystalSlider(1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => slider.Value = float.NaN);
    }

    [Theory]
    [InlineData(true, 28, 28)]
    [InlineData(false, 57, 32)]
    [InlineData(true, 14, 48)]
    public void LockGlyphSupportsImageAndLogicalRealization(bool locked, int w, int h)
    {
        using var image = CrystalLockGlyph.CreateImage(locked, SKColors.Cyan, width: w, height: h);
        Assert.Equal(w, image.Width); Assert.Equal(h, image.Height);
        using var bmp = SKBitmap.FromImage(image);
        Assert.Equal((byte)0, bmp.GetPixel(0, 0).Alpha);
        Assert.Contains(bmp.Pixels, pixel => pixel.Alpha > 0 && pixel.Green > 0);
        using var glyph = CrystalLockGlyph.Realize(locked, SKColors.Gold, width: w, height: h, rasterScale: 2);
        Assert.Equal(w, glyph.Instance.Metrics.AdvanceX);
        Assert.Equal(-h, glyph.Instance.Metrics.BearingY);
        Assert.Equal(w * 2, glyph.Instance.Image!.Width);
        Assert.Equal(h * 2, glyph.Instance.Image.Height);
    }

    [Fact]
    public void ShowcaseNativeKeysEditAuthoritativeScalarAndPreserveHostCommands()
    {
        using var panel = new ShowcasePanel(new CrystalPanelServices());
        using var session = new CrystalPanelSession(panel, false,
            new CrystalPanelWindowOptions { HandleCommand = panel.Handle }, () => { }, _ => { });
        session.Resize(1120, 760);
        session.FocusRoot();
        // The authoritative editor lies in the second specimen's left column.
        Assert.True(session.PointerDown(30, 280, CrystalMouseButton.Left));
        session.PointerUp(30, 280, CrystalMouseButton.Left);
        var editor = Assert.IsType<CrystalTextEditor>(panel.Host.FocusedLeaf);

        session.KeyDown(KeyCode.Control_Left);
        session.KeyDown((KeyCode)'A');
        session.KeyUp(KeyCode.Control_Left);
        session.KeyDown((KeyCode)'-');
        Assert.Equal("-", editor.Text); // Invalid draft is retained for further typing.
        session.KeyDown(KeyCode.KP_2);
        session.KeyDown((KeyCode)'.');
        session.KeyDown((KeyCode)'5');
        Assert.Equal("-2.5", editor.Text);

        session.KeyDown(KeyCode.BackSpace);
        Assert.Equal("-2.", editor.Text);
        session.KeyDown((KeyCode)'5');
        session.KeyDown(KeyCode.Tab);
        var slider = Assert.IsType<CrystalSlider>(panel.Host.FocusedLeaf);
        Assert.Equal(-2.5f, slider.Value);
        Assert.True(slider.Extended);
        session.KeyDown((KeyCode)'7'); // No text routing when the slider owns focus.
        Assert.Equal("-2.5", editor.Text);
        session.KeyDown(KeyCode.End);
        Assert.Equal(1f, slider.Value);
        Assert.Equal("1", editor.Text);

        session.KeyDown(KeyCode.Tab);
        var vertical = Assert.IsType<CrystalSlider>(panel.Host.FocusedLeaf);
        Assert.Equal(SliderOrientation.Vertical, vertical.Orientation);
        Assert.Equal(1f, vertical.Value);
        session.KeyDown(KeyCode.Home);
        Assert.Equal(0, vertical.Value);
        Assert.Equal(0, slider.Value);
        Assert.Equal("0", editor.Text);
        session.KeyDown(KeyCode.Up);
        Assert.Equal(.01f, slider.Value);
        Assert.Equal("0.01", editor.Text);
        session.KeyDown(KeyCode.Shift_Left);
        session.KeyDown(KeyCode.Tab);
        session.KeyUp(KeyCode.Shift_Left);
        Assert.Same(slider, panel.Host.FocusedLeaf);
        session.KeyDown(KeyCode.End);
        Assert.Equal(1f, vertical.Value);
        Assert.Equal("1", editor.Text);

        session.KeyDown(KeyCode.Shift_Left);
        session.KeyDown(KeyCode.Tab);
        session.KeyUp(KeyCode.Shift_Left);
        Assert.Same(editor, panel.Host.FocusedLeaf);
        session.KeyDown(KeyCode.Control_Left);
        session.KeyDown((KeyCode)'A');
        session.KeyUp(KeyCode.Control_Left);
        session.KeyDown((KeyCode)'2');
        Assert.True(slider.Extended);
        Assert.True(vertical.Extended);
        Assert.True(session.PointerDown(30, 320, CrystalMouseButton.Left));
        session.PointerUp(30, 320, CrystalMouseButton.Left);
        Assert.Equal(CrystalSliderMode.Bounded, slider.Mode);
        Assert.Equal(slider.Mode, vertical.Mode);
        Assert.Equal(1f, slider.Value);
        Assert.Equal(1f, vertical.Value);
        Assert.Equal("2", editor.Text);
    }

    [Fact]
    public void ShowcaseDefaultGeometryRealizesAndRoutesOverflowingHeaders()
    {
        using var panel = new ShowcasePanel(new CrystalPanelServices());
        using var session = new CrystalPanelSession(panel, false, new CrystalPanelWindowOptions(), () => { }, _ => { });
        session.Resize(1120, 760);
        session.FocusRoot();
        // The first header is in the bottom specimen, below the counters.
        Assert.True(session.PointerDown(30, 550, CrystalMouseButton.Left));
        session.PointerUp(30, 550, CrystalMouseButton.Left);
        var list = Assert.IsType<CrystalList>(panel.Host.FocusedLeaf);
        Assert.Equal(8, list.Arrangement!.Count);
        Assert.InRange(list.RealizedCount, 1, 7);
        Assert.True(list.Viewport.Height >= 32);
        Assert.True(list.ContentExtent > list.ViewportExtent);
        Assert.All(list.Arrangement, slot => Assert.NotNull(slot.Accepted));
    }

    [Fact]
    public void ShowcaseNegotiatesAndDrawsAtWideAndNarrowSizes()
    {
        using var panel = new ShowcasePanel(new CrystalPanelServices());
        foreach (var (w, h) in new[] { (1120, 760), (600, 760), (300, 250), (1120, 760) })
        {
            var plan = Assert.Single(panel.Host.Layout.Suggest((w, h)));
            panel.Host.Layout.Arrange(plan, (0, 0));
            using var bitmap = new SKBitmap(w, h);
            using var canvas = new SKCanvas(bitmap);
            panel.Host.OnDraw(canvas);
        }
    }
}
