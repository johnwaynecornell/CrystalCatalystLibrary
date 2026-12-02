using CrystalLayout;
using SkiaSharp;

namespace CrystalLayoutDemo;

internal sealed class LayoutScene
{
    private readonly Shape[] shapes;
    private readonly LayoutGroup inset;
    internal LayoutProposition? Accepted { get; private set; }
    internal IReadOnlyList<Shape> Shapes => shapes;
    internal int SuggestCalls { get; private set; }
    internal int LeafCandidates { get; private set; }
    internal int RootCandidates { get; private set; }
    internal int Placements { get; private set; }

    internal LayoutScene()
    {
        shapes =
        [
            new(this, "Circle", new SKColor(70, 204, 187), new(8, 7, 8, 7), (66, 66)),
            new(this, "Rectangle", new SKColor(248, 184, 98), new(6, 6, 6, 6), (128, 44), (72, 34), (48, 52)),
            new(this, "Triangle", new SKColor(168, 154, 251), new(8, 8, 8, 8), (92, 64), (60, 42)),
            new(this, "Bar", new SKColor(237, 117, 153), new(6, 6, 6, 6), (110, 22), (62, 14)),
            new(this, "Block", new SKColor(108, 170, 255), new(9, 7, 9, 7), (52, 72))
        ];
        inset = new LayoutGroup(new StripLayout(7),
        [
            shapes[2].Child(LayoutAlignment.Center),
            shapes[3].Child(LayoutAlignment.Center)
        ]);
    }

    internal void Negotiate((float Width, float Height) offer, LayoutOrientation orientation,
        StripDistribution distribution, float spacing, bool grouped, bool recursive)
    {
        SuggestCalls = LeafCandidates = RootCandidates = 0;
        var group = new LayoutGroup(new StripLayout(spacing, distribution),
        [
            shapes[0].Child(LayoutAlignment.Center, grouped ? LayoutAlignment.Start : null),
            shapes[1].Child(LayoutAlignment.Center, grouped ? LayoutAlignment.Center : null),
            new LayoutChild(inset, new(8, 8, 8, 8), LayoutAlignment.Center,
                grouped ? LayoutAlignment.Center : null),
            shapes[4].Child(LayoutAlignment.Center, grouped ? LayoutAlignment.End : null)
        ]);

        Accepted = group.Suggest(offer, orientation)
            .Select(candidate =>
            {
                RootCandidates++;
                return candidate;
            })
            .Where(candidate => candidate.Size.Width <= offer.Width && candidate.Size.Height <= offer.Height)
            .OrderByDescending(candidate => recursive ? candidate.RecursiveArea : candidate.ContentArea)
            .ThenBy(candidate => candidate.Area)
            .FirstOrDefault();
    }

    internal void Place((float X, float Y) origin)
    {
        if (Accepted is null) return;
        new LayoutPlacement(Accepted, origin).Arrange();
        Placements++;
    }

    internal sealed class Shape
    {
        private readonly LayoutScene scene;
        private readonly (float Width, float Height)[] sizes;
        internal LayoutParticipant Participant { get; }
        internal string Name { get; }
        internal SKColor Color { get; }
        internal LayoutMargins Margins { get; }
        internal SKRect Bounds { get; private set; }

        internal Shape(LayoutScene scene, string name, SKColor color, LayoutMargins margins,
            params (float Width, float Height)[] sizes)
        {
            this.scene = scene;
            this.sizes = sizes;
            Name = name;
            Color = color;
            Margins = margins;
            Participant = new LayoutParticipant(Suggest, Arrange);
        }

        internal LayoutChild Child(LayoutAlignment cross, LayoutAlignment? main = null) =>
            new(Participant, Margins, cross, main);

        private IEnumerable<LayoutProposition> Suggest(LayoutParticipant participant,
            (float Width, float Height) available, LayoutOrientation orientation)
        {
            scene.SuggestCalls++;
            for (int i = 0; i < sizes.Length; i++)
            {
                var size = sizes[i];
                if (size.Width > available.Width || size.Height > available.Height) continue;
                scene.LeafCandidates++;
                yield return new(participant, size, i == 0 ? Name : $"{Name} / {i + 1}");
            }
        }

        private void Arrange(LayoutProposition proposition, (float X, float Y) location) =>
            Bounds = SKRect.Create(location.X, location.Y, proposition.Size.Width, proposition.Size.Height);
    }
}
