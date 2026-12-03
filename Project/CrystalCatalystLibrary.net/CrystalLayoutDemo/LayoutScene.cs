using CrystalLayout;
using SkiaSharp;

namespace CrystalLayoutDemo;

internal sealed class LayoutScene
{
    private readonly Shape[] shapes;
    private LayoutProposition[] candidates = [];
    private int? manualIndex;
    internal LayoutProposition? Accepted => candidates.Length == 0 ? null : candidates[manualIndex ?? 0];
    internal int AlternativeNumber => (manualIndex ?? 0) + 1;
    internal bool Automatic => !manualIndex.HasValue;
    internal IReadOnlyList<Shape> Shapes => shapes;
    internal int SuggestCalls { get; private set; }
    internal int LeafCandidates { get; private set; }
    internal int RootCandidates => candidates.Length;
    internal int Placements { get; private set; }

    internal LayoutScene()
    {
        shapes =
        [
            new(this, "Circle", new SKColor(70, 204, 187), new(8, 7, 8, 7), (66, 66)),
            new(this, "Rectangle", new SKColor(248, 184, 98), new(6, 6, 6, 6), (128, 44), (72, 34), (48, 52)),
            new(this, "Triangle", new SKColor(168, 154, 251), new(8, 8, 8, 8), (92, 64), (60, 42)),
            new(this, "Bar", new SKColor(237, 117, 153), new(6, 6, 6, 6), (110, 22), (62, 14)),
            new(this, "Block", new SKColor(108, 170, 255), new(9, 7, 9, 7), (52, 72)),
            new(this, "Mint panel", new SKColor(119, 217, 155), new(5, 5, 5, 5), (78, 36), (58, 25)),
            new(this, "Violet panel", new SKColor(188, 132, 224), new(5, 5, 5, 5), (45, 84), (37, 54)),
            new(this, "Amber tab", new SKColor(237, 155, 102), new(4, 6, 4, 6), (86, 22)),
            new(this, "Blue tile", new SKColor(120, 204, 245), new(5, 5, 5, 5), (64, 54), (43, 36))
        ];
    }

    internal void Negotiate((float Width, float Height) offer, LayoutOrientation orientation,
        ILayoutStrategy strategy, bool grouped, bool mixedCross, bool recursive)
    {
        SuggestCalls = LeafCandidates = 0;
        manualIndex = null;
        var inset = new LayoutGroup(new StripLayout(7),
        [
            shapes[2].Child(Cross(LayoutAlignment.Start)),
            shapes[3].Child(Cross(LayoutAlignment.End))
        ]);
        var group = new LayoutGroup(strategy,
        [
            shapes[0].Child(Cross(LayoutAlignment.Start), Main(LayoutAlignment.Start)),
            shapes[1].Child(Cross(LayoutAlignment.Center), Main(LayoutAlignment.Center)),
            new LayoutChild(inset, new(8, 8, 8, 8), Cross(LayoutAlignment.End), Main(LayoutAlignment.Center)),
            shapes[4].Child(Cross(LayoutAlignment.End), Main(LayoutAlignment.Center)),
            shapes[5].Child(Cross(LayoutAlignment.Start), Main(LayoutAlignment.Center)),
            shapes[6].Child(Cross(LayoutAlignment.Center), Main(LayoutAlignment.Center)),
            shapes[7].Child(Cross(LayoutAlignment.End), Main(LayoutAlignment.End)),
            shapes[8].Child(Cross(LayoutAlignment.Start), Main(LayoutAlignment.End))
        ]);

        candidates = group.Suggest(offer, orientation)
            .OrderByDescending(candidate => recursive ? candidate.RecursiveArea : candidate.ContentArea)
            .ThenBy(candidate => candidate.Area)
            .ToArray();

        LayoutAlignment Cross(LayoutAlignment cue) => mixedCross ? cue : LayoutAlignment.Center;
        LayoutAlignment? Main(LayoutAlignment cue) => grouped ? cue : null;
    }

    internal bool CycleAlternative(int step)
    {
        if (candidates.Length < 2) return false;
        manualIndex = ((manualIndex ?? 0) + step + candidates.Length) % candidates.Length;
        return true;
    }

    internal bool RestoreAutomatic()
    {
        if (Automatic) return false;
        manualIndex = null;
        return true;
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
