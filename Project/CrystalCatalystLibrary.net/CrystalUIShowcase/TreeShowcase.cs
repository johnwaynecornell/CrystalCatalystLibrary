using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using CrystalSkia.net;
using SkiaSharp;

namespace CrystalUIShowcase;

/// <summary>One artistic composition, two independent navigation experiences.</summary>
internal sealed class TreeShowcase : IDisposable
{
    private readonly CrystalTreeSource<string> source = new();
    private readonly CrystalTree<string> left, right;
    private readonly CrystalTreeNode<string> artwork, ornaments, archive;
    private readonly List<IDisposable> resources = [];
    private readonly CrystalButton[] buttons;
    private readonly SKFont font;
    private RectangleF notes;
    private int acquired, released, serial;
    private string status = "Expand the archive to discover its 300 studies.";
    internal CrystalLayoutHost Host { get; }

    internal TreeShowcase(AnsiSkiaRenderer renderer)
    {
        font = renderer.GetFont(renderer.GetTypeface(renderer.FontFamily), 15, false, false);
        artwork = source.AddRoot("Astral composition");
        var atmosphere = source.AddChild(artwork, "Atmosphere");
        source.AddChild(atmosphere, "Indigo wash");
        source.AddChild(atmosphere, "Moonlight aura");
        ornaments = source.AddChild(artwork, "Radial ornaments");
        var crystal = source.AddChild(ornaments, "Crystal crown");
        source.AddChild(crystal, "Inner prism");
        source.AddChild(crystal, "Outer facets");
        source.AddChild(ornaments, "Botanical curve");
        source.AddChild(ornaments, "Compass star");
        archive = source.AddRoot("Study archive", potential: true);
        source.AddRoot("Signature");
        left = new(source, CreateRow);
        right = new(source, CreateRow) { ConnectorColor = new(198, 137, 219), DisclosureColor = new(225, 176, 248) };
        left.SetExpanded(artwork, true);
        left.SetExpanded(ornaments, true);
        left.SetExpanded(crystal, true);
        right.SetExpanded(artwork, true);
        right.SetExpanded(atmosphere, true);
        right.DrawConnector = (canvas, connector) =>
        {
            using var effect = SKPathEffect.CreateDash([3, 3], 0);
            using var paint = new SKPaint { IsAntialias = true, Color = right.ConnectorColor,
                StrokeWidth = 1.5f, Style = SKPaintStyle.Stroke, PathEffect = effect };
            canvas.DrawLine(connector.Start, connector.End, paint);
        };
        foreach (var tree in new[] { left, right })
        {
            tree.ExpansionRequested += Discover;
            tree.Activated += node => { status = $"Activated {node.Value}"; left.InvalidateVisual(); };
            tree.ContextProvider = (node, position) =>
            {
                var at = tree.RowBounds(node);
                return new(CrystalContextMenu.Create(position ?? new PointF(at.Left, at.Bottom), node.Value,
                [
                    new("Reveal in other tree", () => Reveal(tree == left ? right : left, node), () => source.Contains(node)),
                    new("Toggle branch", () => tree.ToggleExpanded(node), () => source.Contains(node) && source.CanExpand(node)),
                    new("Add variation", () => Add(node), () => source.Contains(node)),
                    new("Remove variation", () => source.Remove(node),
                        () => source.Contains(node) && node.Value.StartsWith("Variation ", StringComparison.Ordinal))
                ], font));
            };
        }

        buttons =
        [
            MakeButton("Add variation", () => Add(ornaments)),
            MakeButton("Remove last", () =>
            {
                var last = source.GetChildren(ornaments).LastOrDefault(n => n.Value.StartsWith("Variation ", StringComparison.Ordinal));
                if (last is not null) source.Remove(last);
            }),
            MakeButton("Reorder", () =>
            {
                var children = source.GetChildren(ornaments);
                if (children.Count > 1) source.Move(children[^1], ornaments, 0);
            }),
            MakeButton("Reveal crown", () => Reveal(right, crystal))
        ];
        var labels = new LayoutParticipant((o, s, _) => [new(o, s, "Hierarchy notes")],
            (p, at) => notes = new(at.X, at.Y, p.Size.Width, p.Size.Height));
        Host = new(new LayoutParticipant((o, s, orientation) =>
        {
            var slots = new List<LayoutSlot> { new(labels.Suggest(s).Single(), (0, 0)) };
            bool wide = s.Width >= 720;
            float margin = Math.Min(8, s.Width / 20);
            float buttonHeight = Math.Min(32, s.Height / 7);
            float noteHeight = wide ? 108 : Math.Min(90, s.Height / 4);
            float top = Math.Min(s.Height, 28 + buttonHeight + (wide ? 0 : buttonHeight));
            float remaining = Math.Max(0, s.Height - top - Math.Min(noteHeight, s.Height / 3));
            int columns = wide ? 4 : 2;
            float bw = Math.Max(0, (s.Width - margin * (columns + 1)) / columns);
            for (int i = 0; i < buttons.Length; i++)
                Place(buttons[i].Layout, margin + i % columns * (bw + margin), 24 + i / columns * buttonHeight, bw, buttonHeight);
            float gap = margin * 2;
            if (wide)
            {
                float width = Math.Max(0, (s.Width - 3 * margin) / 2);
                Place(left.Layout, margin, top + 20, width, Math.Max(0, remaining - 20));
                Place(right.Layout, width + 2 * margin, top + 20, width, Math.Max(0, remaining - 20));
            }
            else
            {
                float height = Math.Max(0, (remaining - gap) / 2);
                Place(left.Layout, margin, top + 18, Math.Max(0, s.Width - 2 * margin), Math.Max(0, height - 18));
                Place(right.Layout, margin, top + height + gap + 18, Math.Max(0, s.Width - 2 * margin), Math.Max(0, height - 18));
            }
            return [new(o, s, "Hierarchy specimen", orientation, slots)];

            void Place(ILayoutParticipant participant, float x, float y, float w, float h)
            {
                if (w <= 0 || h <= 0 || x + w > s.Width || y + h > s.Height) return;
                if (participant.Suggest((w, h)).FirstOrDefault() is { } plan) slots.Add(new(plan, (x, y)));
            }
        }, (p, at) =>
        {
            foreach (var slot in p.Children)
                slot.Proposition.Participant.Arrange(slot.Proposition, (at.X + slot.Offset.X, at.Y + slot.Offset.Y));
        })) { Background = new(21, 28, 38) };
        Host.Bind(labels, DrawNotes);
        foreach (var button in buttons) Host.Bind(button);
        Host.Bind(left.Layout, left);
        Host.Bind(right.Layout, right);

        CrystalButton MakeButton(string label, Action action)
        {
            var text = new CrystalText(label, renderer);
            var button = new CrystalButton(text);
            button.Activated += _ => { action(); left.InvalidateVisual(); };
            resources.Add(text);
            resources.Add(button);
            return button;
        }
    }

    private CrystalListItem CreateRow(CrystalTreeNode<string> node)
    {
        float height = node.Value.Contains("prism", StringComparison.OrdinalIgnoreCase) ? 36 : 26;
        return new(LayoutFulfillment.FixedHeight(height), () =>
        {
            acquired++;
            RectangleF bounds = RectangleF.Empty;
            return new(LayoutFulfillment.FixedHeight(height, (p, at) =>
                bounds = new(at.X, at.Y, p.Size.Width, p.Size.Height)), canvas =>
            {
                using var paint = new SKPaint { IsAntialias = true,
                    Color = source.CanExpand(node) ? new SKColor(119, 213, 222) : new SKColor(208, 215, 225) };
                if (bounds.Width >= 10)
                {
                    float x = bounds.Left + 5, y = bounds.Top + bounds.Height / 2;
                    using var shape = new SKPath();
                    shape.MoveTo(x, y - 4); shape.LineTo(x + 4, y); shape.LineTo(x, y + 4); shape.LineTo(x - 4, y); shape.Close();
                    canvas.DrawPath(shape, paint);
                    canvas.DrawText(node.Value, bounds.Left + 15, y + 5, font, paint);
                }
            });
        }, _ => released++);
    }

    private void Discover(CrystalTreeNode<string> node)
    {
        if (node != archive || source.GetChildren(node).Count != 0) return;
        source.Batch(() =>
        {
            for (int i = 1; i <= 300; i++) source.AddChild(node, $"Study {i:000}");
            source.SetPotential(node, false);
        });
        status = "Discovered 300 logical studies; only the viewport acquires content.";
        left.InvalidateVisual();
    }

    private void Add(CrystalTreeNode<string> parent)
    {
        source.AddChild(parent, $"Variation {++serial}");
        status = $"Inserted under {parent.Value} in both trees.";
    }

    private void Reveal(CrystalTree<string> tree, CrystalTreeNode<string> node)
    {
        tree.RevealPath(node);
        tree.NavigateTo(node);
        status = $"Revealed {node.Value} without activating it.";
        left.InvalidateVisual();
    }

    private void DrawNotes(SKCanvas canvas)
    {
        using var paint = new SKPaint { IsAntialias = true, Color = new SKColor(115, 213, 222) };
        canvas.DrawText("One logical composition · independent realization", notes.Left + 8, notes.Top + 18, font, paint);
        Label(left, "A · solid connectors");
        Label(right, "B · composer-drawn dashed connectors");
        float y = Math.Max(left.Bounds.Bottom, right.Bounds.Bottom) + 20;
        paint.Color = new SKColor(225, 183, 112);
        if (notes.Width >= 720)
        {
            canvas.DrawText($"Projected A {left.ProjectedCount} / B {right.ProjectedCount}   |   Acquired {acquired} · Released {released} · Live {acquired - released}",
                notes.Left + 8, y, font, paint);
            paint.Color = new SKColor(192, 204, 217);
            canvas.DrawText("Right-click a row for contextual actions. Arrows navigate; Space chooses; Enter activates.",
                notes.Left + 8, y + 20, font, paint);
            canvas.DrawText(status, notes.Left + 8, y + 40, font, paint);
        }
        else
        {
            canvas.DrawText($"Rows {left.ProjectedCount}/{right.ProjectedCount} · Live {acquired - released}", notes.Left + 8, y, font, paint);
            canvas.DrawText($"Acquire {acquired} · Release {released}", notes.Left + 8, y + 18, font, paint);
            paint.Color = new SKColor(192, 204, 217);
            canvas.DrawText("Right-click for actions.", notes.Left + 8, y + 36, font, paint);
        }
        void Label(CrystalTree<string> tree, string text) =>
            canvas.DrawText(text, tree.Bounds.Left, tree.Bounds.Top - 5, font, paint);
    }

    internal void Withdraw() { left.WithdrawPresentation(); right.WithdrawPresentation(); }

    public void Dispose()
    {
        Host.Dispose();
        left.Dispose();
        right.Dispose();
        for (int i = resources.Count - 1; i >= 0; i--) resources[i].Dispose();
    }
}
