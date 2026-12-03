using System.Drawing;
using ConstructorTransformDemo;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using CrystalSkia.net;
using Xunit;

namespace CrystalCatalystLibrary.Tests;

public sealed class ConstructorTransformPanelTests
{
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
