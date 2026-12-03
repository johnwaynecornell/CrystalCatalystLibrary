using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using CrystalSkia.net;
using SkiaSharp;
using Xunit;

namespace CrystalCatalystLibrary.Tests;

public class CrystalButtonTests
{
    [Fact]
    public void ModesKeepExactChildPlansAndRelocateWithoutMeasurement()
    {
        using var surface = SKSurface.Create(new SKImageInfo(48, 24));
        using var image = new CrystalImage(surface.Snapshot(), ownsImage: true);
        int paintCalls = 0;
        using var text = new CrystalText("Jump", new AnsiSkiaRenderer(), (_, _) => paintCalls++);
        using var button = new CrystalButton(text, image) { Padding = new(7, 5), ContentSpacing = 11 };
        var plans = button.Layout.Suggest((250, 160)).ToArray();
        var textOnly = plans.First(p => p.Children[0].Proposition.Participant == text.Layout);
        var imageOnly = plans.First(p => p.Children[0].Proposition.Participant == image.Layout);
        var horizontal = plans.First(p => p.Orientation == LayoutOrientation.Horizontal);
        var vertical = plans.First(p => p.Orientation == LayoutOrientation.Vertical);
        Assert.True(plans.Where(p => p.Orientation == LayoutOrientation.Horizontal).Max(p => p.Area) > horizontal.Area);
        Assert.Equal(new[] { image.Layout, text.Layout }, horizontal.Children[0].Proposition.Children.Select(s => s.Proposition.Participant));

        Arrange(textOnly, ButtonPresentation.Text);
        Arrange(imageOnly, ButtonPresentation.Image);
        Arrange(horizontal, ButtonPresentation.ImageAndText);
        Assert.Equal(image.Bounds.Right + 11, text.Bounds.Left, precision: 4);
        Assert.Equal(image.Bounds.Top + image.Bounds.Height / 2, text.Bounds.Top + text.Bounds.Height / 2, precision: 4);
        int calls = paintCalls;
        var saved = text.Bounds;
        new LayoutPlacement(horizontal, (31, 51)).Arrange();
        Assert.Equal(calls, paintCalls);
        Assert.Equal(saved.X + 20, text.Bounds.X, precision: 4);
        Assert.Equal(saved.Y + 30, text.Bounds.Y, precision: 4);
        Arrange(vertical, ButtonPresentation.ImageAndText);
        Assert.Equal(image.Bounds.Bottom + 11, text.Bounds.Top, precision: 4);
        Assert.Equal(image.Bounds.Left + image.Bounds.Width / 2, text.Bounds.Left + text.Bounds.Width / 2, precision: 4);

        button.PermittedPresentations = ButtonPresentation.ImageAndText;
        button.ContentOrientation = LayoutOrientation.Vertical;
        Assert.All(button.Layout.Suggest((250, 160)), p => Assert.Equal(LayoutOrientation.Vertical, p.Orientation));
        Assert.Empty(button.Layout.Suggest((250, 160), LayoutOrientation.Horizontal));
        Assert.Throws<InvalidOperationException>(() => button.Layout.Arrange(vertical, (0, 0)));

        void Arrange(LayoutProposition p, ButtonPresentation mode)
        {
            new LayoutPlacement(p, (11, 21)).Arrange();
            Assert.Same(p, button.Accepted);
            Assert.Equal(mode, button.CurrentPresentation);
            Assert.Equal(new RectangleF(11, 21, p.Size.Width, p.Size.Height), button.Bounds);
            Assert.Equal((7f, 5f), p.Children[0].Offset);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CompositeArrangementReachesButtonsAndInvalidatesWhenTheirContentsChange(bool flow)
    {
        using var text = new CrystalText("Play", new AnsiSkiaRenderer());
        using var another = new CrystalText("Stop", new AnsiSkiaRenderer());
        using var first = new CrystalButton(text);
        using var second = new CrystalButton(another);
        ILayoutStrategy strategy = flow ? new FlowLayout(6, 4) : new StripLayout(6);
        var group = new LayoutGroup(strategy, [new(first.Layout), new(second.Layout)]);
        var plan = group.Suggest((250, 150), LayoutOrientation.Horizontal).First();
        group.Arrange(plan, (13, 21));
        Assert.Equal(ButtonPresentation.Text, first.CurrentPresentation);
        Assert.Equal(ButtonPresentation.Text, second.CurrentPresentation);
        Assert.Same(plan.Children[0].Proposition, first.Accepted);
        Assert.True(first.Bounds.Left < second.Bounds.Left);
        var untouched = second.Bounds;
        text.Text = "Now playing";
        Assert.Null(first.Accepted);
        Assert.Throws<InvalidOperationException>(() => group.Arrange(plan, (0, 0)));
        Assert.Equal(untouched, second.Bounds);
    }

    [Fact]
    public void RouterActivatesOnlyAnAcceptedPressAndClearsStateOnCancellation()
    {
        using var button = new CrystalButton { Bounds = new RectangleF(120, 80, 100, 50) };
        using var other = new CrystalButton { Bounds = new RectangleF(250, 80, 100, 50) };
        var interaction = new CrystalInteraction();
        interaction.Add(button);
        interaction.Add(other);
        int actions = 0;
        button.Activated += _ => actions++;

        interaction.PointerMove(135, 95);
        Assert.True(button.IsHovered);
        interaction.PointerDown(135, 95, CrystalMouseButton.Left);
        Assert.True(button.IsFocused && button.IsPressed);
        interaction.PointerMove(260, 95);
        Assert.False(button.IsHovered || button.IsPressed || other.IsHovered);
        interaction.PointerUp(260, 95, CrystalMouseButton.Left);
        Assert.Equal(0, actions);
        Assert.True(other.IsHovered);

        interaction.PointerDown(135, 95, CrystalMouseButton.Left);
        interaction.PointerMove(100, 5);
        interaction.PointerMove(135, 95);
        interaction.PointerUp(135, 95, CrystalMouseButton.Left);
        interaction.PointerUp(135, 95, CrystalMouseButton.Left);
        Assert.Equal(1, actions);

        interaction.PointerDown(135, 95, CrystalMouseButton.Left);
        interaction.CancelCapture();
        Assert.False(button.IsPressed);
        interaction.PointerUp(135, 95, CrystalMouseButton.Left);
        Assert.Equal(1, actions);

        interaction.PointerDown(135, 95, CrystalMouseButton.Left);
        button.Enabled = false;
        interaction.PointerUp(135, 95, CrystalMouseButton.Left);
        Assert.False(button.IsPressed || button.IsHovered);
        button.Enabled = true;
        interaction.PointerDown(135, 95, CrystalMouseButton.Left);
        interaction.Remove(button);
        Assert.False(button.IsFocused || button.IsPressed || button.IsHovered);
        interaction.PointerUp(135, 95, CrystalMouseButton.Left);
        Assert.Equal(1, actions);
    }

    [Theory]
    [InlineData(KeyCode.Space)]
    [InlineData(KeyCode.Enter)]
    public void KeyboardReleaseActivatesOnceAndFocusLossCancelsIt(KeyCode key)
    {
        using var button = new CrystalButton { Bounds = new RectangleF(0, 0, 100, 50) };
        int actions = 0;
        button.Activated += _ => actions++;
        var interaction = new CrystalInteraction();
        interaction.Add(button);
        interaction.SetFocus(button);
        interaction.KeyDown(key);
        interaction.KeyDown(key);
        Assert.True(button.IsPressed);
        Assert.Equal(0, actions);
        interaction.KeyUp(key);
        interaction.KeyUp(key);
        Assert.Equal(1, actions);
        interaction.KeyDown(key);
        interaction.SetFocus(null);
        interaction.KeyUp(key);
        Assert.Equal(1, actions);
        Assert.False(button.IsPressed);
        button.Enabled = false;
        interaction.SetFocus(button);
        Assert.Null(interaction.Focused);
    }
}
