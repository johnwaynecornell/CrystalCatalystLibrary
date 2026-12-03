using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalSkia.net;
using SkiaSharp;
using Xunit;

namespace CrystalCatalystLibrary.Tests;

public class PopupCoordinateTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BothRoutesDeliverTheSameCoordinatesAtANonzeroOrigin(bool routed)
    {
        var target = new Target { Bounds = new RectangleF(0, 0, 80, 50) };
        var popup = new CrystalPopupHost();
        popup.Show(target, new RectangleF(10, 20, 300, 200));
        var interaction = new CrystalInteraction();
        interaction.Add(popup);
        var inside = new PointF(popup.Bounds.X + 5, popup.Bounds.Y + 8);
        var outside = new PointF(popup.Bounds.X - 3, popup.Bounds.Y + 70);

        if (routed)
        {
            interaction.PointerDown(inside.X, inside.Y, CrystalMouseButton.Left);
            interaction.PointerMove(outside.X, outside.Y);
            interaction.PointerUp(outside.X, outside.Y, CrystalMouseButton.Left);
            interaction.PointerMove(outside.X, outside.Y);
        }
        else
        {
            popup.PointerDown(inside, CrystalMouseButton.Left);
            popup.PointerMove(outside);
            popup.PointerUp(outside, CrystalMouseButton.Left);
            popup.PointerMove(outside);
        }

        Assert.Equal(new[] { new PointF(5, 8), new PointF(-3, 70), new PointF(-3, 70) }, target.Positions);
    }

    private sealed class Target : ICrystalSkia
    {
        public List<PointF> Positions { get; } = [];
        public RectangleF Bounds { get; set; }
        public void PointerDown(PointF position, CrystalMouseButton button) => Positions.Add(position);
        public void PointerMove(PointF position) => Positions.Add(position);
        public void PointerUp(PointF position, CrystalMouseButton button) => Positions.Add(position);
        public void OnIdle(double timeSeconds) { }
        public void OnDraw(SKCanvas canvas) { }
        public void SetFocus(bool focused) { }
        public void KeyDown(KeyCode key, bool shift, bool control) { }
        public void TextInput(string text) { }
    }
}
