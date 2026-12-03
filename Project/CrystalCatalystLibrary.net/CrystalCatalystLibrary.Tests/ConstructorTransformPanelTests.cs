using System.Drawing;
using ConstructorTransformDemo;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using CrystalSkia.net;
using SkiaSharp;
using Xunit;

namespace CrystalCatalystLibrary.Tests;

public sealed class ConstructorTransformPanelTests
{
    [Fact]
    public void LiveAppearancePreservesEditingAndSeparatesPaintFromLayout()
    {
        var originalStyle = new ConstructorTransformAppearance { SuggestedFontSize = 19 };
        using var panel = new ConstructorTransformPanel(s => $"ctor({s})", appearance: originalStyle);
        var window = new CrystalInteraction();
        window.Add(panel.Host);
        var plan = panel.Host.Layout.Suggest((1000, 520)).First();
        panel.Host.Layout.Arrange(plan, (25, 30));
        var bounds = panel.Source.Bounds;
        window.PointerDown(25 + bounds.Left + 5, 30 + bounds.Top + 5, CrystalMouseButton.Left);
        window.PointerUp(25 + bounds.Left + 5, 30 + bounds.Top + 5, CrystalMouseButton.Left);
        panel.Source.Text = "gyp 😀";
        window.KeyDown((KeyCode)'a', control: true);
        var selection = (panel.Source.Caret, panel.Source.SelectionStart, panel.Source.SelectionLength);
        var status = panel.Status;

        int layouts = 0;
        int appearances = 0;
        panel.LayoutChanged += () => layouts++;
        panel.AppearanceChanged += () => appearances++;
        using var bitmap = new SKBitmap(1050, 580);
        using var canvas = new SKCanvas(bitmap);
        panel.Host.OnDraw(canvas);

        panel.Appearance = originalStyle with
        {
            StatusText = SKColors.Magenta,
            EditorBackground = Color.MidnightBlue,
            ButtonStyle = originalStyle.ButtonStyle with { CornerRadius = 0, Background = SKColors.Navy }
        };
        Assert.Same(plan, panel.Host.Accepted);
        Assert.Equal(0, layouts);
        Assert.Equal(1, appearances);
        Assert.True(panel.Source.IsFocused);
        canvas.Clear(SKColors.Transparent);
        panel.Host.OnDraw(canvas);
        Assert.Contains(bitmap.Pixels, pixel => pixel == SKColors.Magenta);

        panel.Appearance = panel.Appearance with
        {
            FontFamily = "DejaVu Serif", SuggestedFontSize = 32, Bold = true, Italic = true,
            ButtonStyle = panel.Appearance.ButtonStyle with
                { Font = new CrystalFontAppearance { SuggestedFontSize = 26, Italic = false } }
        };
        Assert.Equal(1, layouts);
        Assert.Equal(2, appearances);
        Assert.False(plan.IsCurrent);
        var updated = panel.Host.Layout.Suggest((1000, 520)).First();
        panel.Host.Layout.Arrange(updated, (25, 30));
        window.Refresh();
        Assert.True(panel.Source.IsFocused);
        Assert.Equal("gyp 😀", panel.Source.Text);
        Assert.Equal(selection, (panel.Source.Caret, panel.Source.SelectionStart, panel.Source.SelectionLength));
        Assert.Equal(status, panel.Status);
        Assert.Equal(32, panel.Source.Font.Size);
        Assert.True(panel.Source.Font.Embolden);
        Assert.True(panel.Source.Font.SkewX < 0);
        Assert.True(panel.Source.Bounds.Y > bounds.Y);

        var oldBody = plan.Children[0].Proposition;
        var newBody = updated.Children[0].Proposition;
        Assert.True(newBody.Children[^1].Proposition.Size.Height > oldBody.Children[^1].Proposition.Size.Height);
        Assert.True(newBody.Children[1].Proposition.Size.Height > oldBody.Children[1].Proposition.Size.Height);
        panel.Host.OnDraw(canvas);
        panel.Host.Layout.Arrange(updated, (35, 40));
        Assert.Same(updated, panel.Host.Accepted);

        var panelSlot = updated.Children[0];
        var toolbar = panelSlot.Proposition.Children[0];
        var content = toolbar.Proposition.Children[0];
        var first = content.Proposition.Children[0];
        float x = 35 + panelSlot.Offset.X + toolbar.Offset.X + content.Offset.X + first.Offset.X + 5;
        float y = 40 + panelSlot.Offset.Y + toolbar.Offset.Y + content.Offset.Y + first.Offset.Y + 5;
        window.PointerDown(x, y, CrystalMouseButton.Left);
        window.PointerUp(x, y, CrystalMouseButton.Left);
        Assert.Equal("ctor(gyp 😀)", panel.Constructor.Text);
    }

    [Fact]
    public void TransformsWrapAndEditThroughOneHostRegistration()
    {
        string? written = null;
        var router = new CrystalInteraction();
        bool interruptPaste = false;
        CrystalLayoutHost? panelHost = null;
        using var panel = new ConstructorTransformPanel(s => $"ctor({s})", s => s[5..^1],
            () =>
            {
                if (interruptPaste)
                {
                    router.SetFocus(null);
                    router.SetFocus(panelHost);
                    return "stale result";
                }
                return "λ clipboard 😀";
            }, s => written = s);
        panelHost = panel.Host;
        router.Add(panel.Host);
        var origin = new PointF(30, 35);
        var wide = panel.Host.Layout.Suggest((1000, 550)).First();
        panel.Host.Layout.Arrange(wide, (origin.X, origin.Y));
        Assert.Equal(panel.Source.Bounds.Top, panel.Constructor.Bounds.Top);
        Assert.Equal(panel.Source.Bounds.Top, panel.Result.Bounds.Top);
        Assert.True(panel.Source.Bounds.Right < panel.Constructor.Bounds.Left);
        Assert.True(panel.Source.MultiLine && panel.Source.WordWrap);

        Click(panel.Source.Bounds.Location, (5, 5));
        router.TextInput("first\n😀");
        Assert.Equal("first\n😀", panel.Source.Text);
        PressToolbar(wide, 0);
        Assert.Equal("ctor(first\n😀)", panel.Constructor.Text);
        Assert.True(panel.Constructor.IsFocused);
        PressToolbar(wide, 1);
        Assert.Equal("first\n😀", panel.Result.Text);
        Assert.True(panel.Result.IsFocused);

        router.KeyDown((KeyCode)'a', control: true);
        router.KeyDown((KeyCode)'c', control: true);
        Assert.Equal("first\n😀", written);
        router.KeyDown((KeyCode)'v', control: true);
        Assert.Equal("λ clipboard 😀", panel.Result.Text);
        interruptPaste = true;
        router.KeyDown((KeyCode)'a', control: true);
        router.KeyDown((KeyCode)'v', control: true);
        Assert.Equal("λ clipboard 😀", panel.Result.Text);

        var narrow = panel.Host.Layout.Suggest((350, 550)).First();
        Assert.True(Toolbar(narrow).Children[1].Offset.Y > 0);
        panel.Host.Layout.Arrange(narrow, (origin.X, origin.Y));
        router.Refresh();
        Assert.True(panel.Source.Bounds.Top > 60);
        Assert.Equal(panel.Source.Bounds.Top, panel.Result.Bounds.Top);

        panel.Source.Text = string.Join("\n", Enumerable.Range(0, 100));
        Click(panel.Source.Bounds.Location, (5, 5), CrystalMouseButton.WheelDown);
        Assert.True(panel.Source.ScrollOffset.Y > 0);

        panel.Appearance = panel.Appearance with { EditorBackground = Color.MidnightBlue, EditorAccent = Color.Gold };
        Assert.All(new[] { panel.Source, panel.Constructor, panel.Result }, editor =>
        {
            Assert.Equal(Color.MidnightBlue, editor.BackgroundColor);
            Assert.Equal(Color.Gold, editor.AccentColor);
        });
        Assert.Same(narrow, panel.Host.Accepted);

        void PressToolbar(LayoutProposition plan, int index)
        {
            var body = plan.Children[0];
            var bar = body.Proposition.Children[0];
            var content = bar.Proposition.Children[0];
            var button = content.Proposition.Children[index];
            Click(new PointF(body.Offset.X + bar.Offset.X + content.Offset.X,
                body.Offset.Y + bar.Offset.Y + content.Offset.Y), (button.Offset.X + 5, button.Offset.Y + 5));
        }

        void Click(PointF local, (float X, float Y) at, CrystalMouseButton button = CrystalMouseButton.Left)
        {
            float x = origin.X + local.X + at.X;
            float y = origin.Y + local.Y + at.Y;
            router.PointerDown(x, y, button);
            router.PointerUp(x, y, button);
        }

        static LayoutProposition Toolbar(LayoutProposition plan) =>
            plan.Children[0].Proposition.Children[0].Proposition.Children[0].Proposition;
    }

}
