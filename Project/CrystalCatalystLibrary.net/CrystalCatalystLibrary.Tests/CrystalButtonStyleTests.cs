using System.Drawing;
using CrystalSkia.net;
using SkiaSharp;
using Xunit;

namespace CrystalCatalystLibrary.Tests;

public sealed class CrystalButtonStyleTests
{
    [Fact]
    public void SharedFrameStyleAndLegacySettersPreserveLayoutAndRealization()
    {
        int paints = 0;
        var renderer = new AnsiSkiaRenderer();
        using var label = new CrystalText("One", renderer, (_, _) => paints++);
        using var a = new CrystalButton(label);
        using var b = new CrystalButton();
        Assert.Same(CrystalButtonStyle.Default, a.Style);
        var plan = a.Layout.Suggest((120, 60)).First();
        a.Layout.Arrange(plan, (0, 0));
        int before = paints;
        int changes = 0;
        a.LayoutChanged += () => changes++;
        var shared = a.Style with { Background = SKColors.Red, CornerRadius = 0, FocusBorderThickness = 3 };
        a.Style = b.Style = shared;
        a.Style = shared with { };
        a.HoverBackground = SKColors.Blue;
        Assert.Equal(SKColors.Blue, a.Style.HoverBackground);
        Assert.Same(shared, b.Style);
        Assert.Same(plan, a.Accepted);
        Assert.Equal(0, changes);
        using var bitmap = new SKBitmap(120, 60);
        using var canvas = new SKCanvas(bitmap);
        a.OnDraw(canvas);
        Assert.Equal(before, paints);

        a.Padding = new SizeF(14, 8);
        Assert.False(plan.IsCurrent);
        Assert.Null(a.Accepted);
        Assert.Equal(1, changes);
    }

    [Fact]
    public void SuggestedFontSizeUsesIndependentMetricsAndRemainsAdaptive()
    {
        var renderer = new AnsiSkiaRenderer { FontSize = 17, DefaultFg = SKColors.Black };
        using var label = new CrystalText("Wide glyph", renderer);
        using var other = new CrystalText("Wide glyph", renderer);
        using var a = new CrystalButton(label);
        using var b = new CrystalButton(other);
        var previous = a.Layout.Suggest((280, 100)).First();
        var otherPlan = b.Layout.Suggest((280, 100)).First();
        b.Layout.Arrange(otherPlan, (0, 0));
        float original = label.MeasureNaturalSize().Height;

        a.Style = a.Style with { Font = new CrystalFontAppearance
            { Family = "DejaVu Serif", SuggestedFontSize = 35, Bold = true, Italic = true, Foreground = SKColors.Crimson } };
        float larger = label.MeasureNaturalSize().Height;
        Assert.True(larger > original * 1.5f);
        Assert.False(previous.IsCurrent);
        Assert.True(otherPlan.IsCurrent);
        Assert.Same(otherPlan, b.Accepted);
        Assert.Equal(17, renderer.FontSize);
        Assert.Equal(SKColors.Black, renderer.DefaultFg);
        Assert.Equal(original, other.MeasureNaturalSize().Height);

        var generous = label.Layout.Suggest((420, 100)).ToArray();
        Assert.Contains(generous, p => p.Presentation == "Natural text");
        Assert.NotEqual("Natural text", generous[0].Presentation);
        Assert.Contains(generous, p => p.Size.Height > larger);
        Assert.Contains(label.Layout.Suggest((90, 25)), p => p.Size.Height < larger);
    }

    [Fact]
    public void ExplicitGlyphPolicyAndImageOnlyButtonsCanIgnoreFontStyles()
    {
        using var face = SKTypeface.FromFamilyName("Arial");
        using var font = new SKFont(face, 15);
        using var context = new GlyphContext(() => font);
        using var label = new CrystalText("Label", context);
        using var explicitButton = new CrystalButton(label);
        using var surface = SKSurface.Create(new SKImageInfo(20, 10));
        using var image = new CrystalImage(surface.Snapshot(), ownsImage: true);
        using var imageButton = new CrystalButton(image: image);
        var textPlan = explicitButton.Layout.Suggest((200, 70)).First();
        var imagePlan = imageButton.Layout.Suggest((200, 70)).First();
        explicitButton.Layout.Arrange(textPlan, (0, 0));
        imageButton.Layout.Arrange(imagePlan, (0, 0));
        var glyph = context.Get("L");
        var style = CrystalButtonStyle.Default with
            { Font = new CrystalFontAppearance { SuggestedFontSize = 49, Foreground = SKColors.Orange } };
        explicitButton.Style = imageButton.Style = style;
        Assert.Same(textPlan, explicitButton.Accepted);
        Assert.Same(imagePlan, imageButton.Accepted);
        Assert.Same(glyph, context.Get("L"));
        Assert.Equal(15, font.Size);
    }

    [Fact]
    public void RendererGlyphContextsRefreshWithoutDisposingBorrowedFonts()
    {
        var renderer = new AnsiSkiaRenderer { FontFamily = "DejaVu Sans", FontSize = 16 };
        using var context = renderer.CreateGlyphContext();
        var borrowed = renderer.GetFont(renderer.GetTypeface(renderer.FontFamily), renderer.FontSize, false, false);
        var small = context.Get("Å");
        Assert.Same(small, context.Get("Å"));
        renderer.FontFamily = "DejaVu Serif";
        renderer.FontSize = 33;
        renderer.DefaultBold = true;
        renderer.DefaultItalic = true;
        renderer.DefaultFg = SKColors.Crimson;
        var large = context.Get("Å");
        Assert.True(large.Metrics.Height > small.Metrics.Height);
        Assert.Equal(IntPtr.Zero, small.Image!.Handle);
        using var bitmap = SKBitmap.FromImage(large.Image!);
        Assert.Contains(bitmap.Pixels, pixel => pixel == SKColors.Crimson);
        Assert.NotEqual(IntPtr.Zero, borrowed.Handle);
    }
}
