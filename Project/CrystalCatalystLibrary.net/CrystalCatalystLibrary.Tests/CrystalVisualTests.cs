using System.Drawing;
using CrystalLayout;
using CrystalSkia.net;
using SkiaSharp;
using Xunit;

namespace CrystalCatalystLibrary.Tests;

public class CrystalVisualTests
{
    [Fact]
    public void FactoryInheritsRendererAndReleasesStaleGlyphImages()
    {
        using var face = SKTypeface.FromFamilyName("Arial");
        var renderer = new AnsiSkiaRenderer { FontFamily = face.FamilyName, FontSize = 25, DefaultFg = SKColors.Red };
        using var first = renderer.CreateGlyphContext();
        using var second = renderer.CreateGlyphContext((_, paint) => paint.Color = SKColors.Blue);
        var glyph = first.Get("W");
        Assert.Same(glyph, first.Get("W"));
        Assert.NotSame(glyph, second.Get("W"));
        using var font = new SKFont(renderer.TypefaceForGlyph("W"), renderer.FontSize);
        Assert.Equal(font.MeasureText("W"), glyph.Metrics.AdvanceX);
        Assert.True(glyph.Metrics.AdvanceX > first.Get("i").Metrics.AdvanceX);
        using var bitmap = SKBitmap.FromImage(glyph.Image!);
        Assert.Contains(bitmap.Pixels, p => p == SKColors.Red);

        var alternateFace = renderer.TypefaceForGlyph("😀");
        using var alternate = new SKFont(alternateFace, renderer.FontSize);
        Assert.Equal(alternate.MeasureText("😀"), first.Get("😀").Metrics.AdvanceX);

        renderer.FontSize = 44;
        var larger = first.Get("W");
        Assert.True(larger.Metrics.AdvanceX > glyph.Metrics.AdvanceX);
        Assert.Equal(IntPtr.Zero, glyph.Image!.Handle);
        var borrowed = renderer.GetFont(renderer.GetTypeface(renderer.FontFamily), 44, false, false);
        first.Dispose();
        Assert.NotEqual(IntPtr.Zero, borrowed.Handle);
    }

    [Fact]
    public void ExplicitSharedContextReusesNaturalGlyphsAndRemainsBorrowed()
    {
        using var typeface = SKTypeface.FromFamilyName("Arial");
        using var font = new SKFont(typeface, 23) { SkewX = -.25f };
        int fallbackCalls = 0;
        using var context = new GlyphContext(() => font, _ => { fallbackCalls++; return typeface; });
        var first = new CrystalText("fj Wg ", context);
        using var second = new CrystalText("fj Wg ", context);
        var plan = first.Layout.Suggest((200, 100)).First();
        var other = second.Layout.Suggest((200, 100)).First();
        Assert.True(fallbackCalls > 0);
        first.Layout.Arrange(plan, (11, 13));
        int afterFirstArrangement = fallbackCalls;
        second.Layout.Arrange(other, (25, 37));
        Assert.Equal(afterFirstArrangement, fallbackCalls);
        var line = new GlyphLine(first.Text, context);
        Assert.Equal(line.Right - line.Left, plan.Size.Width);
        Assert.Equal(line.Ascent + line.Descent, plan.Size.Height);

        first.Dispose();
        Assert.NotEqual(IntPtr.Zero, context.Get("g").Image!.Handle);
        context.Invalidate();
        Assert.Throws<InvalidOperationException>(() => second.Layout.Arrange(other, (0, 0)));
        Assert.Empty(second.Layout.Suggest((0, 0)));
    }

    [Fact]
    public void UnicodePictographAdvertisesReducedNaturalAndSubstantiallyEnlargedSizes()
    {
        var graphemes = new HashSet<string>();
        var renderer = new AnsiSkiaRenderer { FontSize = 20 };
        using var text = new CrystalText("😀", renderer, (glyph, _) => graphemes.Add(glyph))
        {
            SizeRange = new(new SizeF(6, 8), new SizeF(190, 240))
        };
        var largeOffer = text.Layout.Suggest((190, 240)).ToArray();
        var natural = largeOffer[0];
        var enlarged = largeOffer.MaxBy(p => p.Area)!;
        var reduced = largeOffer.MinBy(p => p.Area)!;
        Assert.Equal(new[] { "😀" }, graphemes);
        Assert.True(enlarged.Size.Height > natural.Size.Height * 4);
        Assert.True(reduced.Area < natural.Area);
        Assert.Equal(largeOffer.Length, largeOffer.Select(p => p.Size).Distinct().Count());
        Assert.All(largeOffer, p =>
        {
            Assert.InRange(p.Size.Width, 6, 190);
            Assert.InRange(p.Size.Height, 8, 240);
        });
        var smallOffer = text.Layout.Suggest((natural.Size.Width * .75f, natural.Size.Height * .75f)).ToArray();
        Assert.NotEmpty(smallOffer);
        Assert.All(smallOffer, p => Assert.True(p.Area < natural.Area));

        new LayoutPlacement(enlarged, (3, 4)).Arrange();
        using var target = new SKBitmap(205, 250);
        using var canvas = new SKCanvas(target);
        canvas.Clear(SKColors.Transparent);
        text.Draw(canvas);
        Assert.Contains(target.Pixels, p => p.Alpha > 0);
        Assert.Equal(new RectangleF(3, 4, enlarged.Size.Width, enlarged.Size.Height), text.Bounds);
        text.Text = "Q";
        Assert.Throws<InvalidOperationException>(() => text.Layout.Arrange(enlarged, (0, 0)));
        Assert.Throws<ArgumentException>(() => text.Text = "Two\nlines");
    }

    [Fact]
    public void ConfiguredMinimumAndMaximumHoldForImageAlternativesAndOwnership()
    {
        using var surface = SKSurface.Create(new SKImageInfo(60, 30));
        using var borrowed = surface.Snapshot();
        var visual = new CrystalImage(borrowed) { SizeRange = new(new SizeF(20, 10), new SizeF(160, 85)) };
        var candidates = visual.Layout.Suggest((140, 72)).ToArray();
        Assert.Contains(candidates, p => p.Size == (60f, 30f));
        Assert.Contains(candidates, p => p.Size == (140f, 70f));
        Assert.Contains(candidates, p => p.Size == (20f, 10f));
        Assert.All(candidates, p => Assert.Equal(p.Size.Width, 2 * p.Size.Height));
        Assert.Empty(visual.Layout.Suggest((19, 90)));

        var chosen = candidates.MaxBy(p => p.Area)!;
        visual.Layout.Arrange(chosen, (15.5f, 24));
        Assert.Equal(new RectangleF(15.5f, 24, 140, 70), visual.Bounds);
        using var replacementSurface = SKSurface.Create(new SKImageInfo(72, 36));
        using var replacement = replacementSurface.Snapshot();
        visual.Image = replacement;
        Assert.Throws<InvalidOperationException>(() => visual.Layout.Arrange(chosen, (0, 0)));
        visual.Dispose();
        Assert.NotEqual(IntPtr.Zero, borrowed.Handle);
        Assert.NotEqual(IntPtr.Zero, replacement.Handle);

        using var otherSurface = SKSurface.Create(new SKImageInfo(10, 10));
        var owned = otherSurface.Snapshot();
        using var owner = new CrystalImage(owned, ownsImage: true);
        owner.Dispose();
        Assert.Equal(IntPtr.Zero, owned.Handle);
    }
}
