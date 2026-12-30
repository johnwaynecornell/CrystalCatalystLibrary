using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using CrystalSkia.net;
using SkiaSharp;

namespace CrystalUIShowcase;

/// <summary>Independent composition: each editor receives a different fulfillment.</summary>
internal sealed class ContextShowcase : IDisposable
{
    private readonly CrystalTextEditor[] editors;
    private readonly LayoutParticipant[] fields;
    private readonly AnsiSkiaRenderer renderer;
    private RectangleF area;
    private int constructions;
    internal CrystalLayoutHost Host { get; }

    internal ContextShowcase(AnsiSkiaRenderer renderer, CrystalPanelServices services)
    {
        this.renderer = renderer;
        var font = renderer.GetFont(renderer.GetTypeface(renderer.FontFamily), 15, false, false);
        editors = [
            Make("Select a word, then right-click or Shift+F10."),
            Make("Composer-defined actions can extend the standard menu."),
            Make("Read-only text can still be copied."),
            Make("This editor explicitly declines contextual fallback.")
        ];
        editors[2].IsReadOnly = true;
        editors[3].AllowContextFallback = false;
        editors[1].ContextMenuProvider = (editor, position) =>
        {
            constructions++;
            var actions = CrystalContextMenu.TextActions(editor).Concat([
                new CrystalContextAction("Insert specimen", () => editor.Paste("✦ Crystal ✦"), () => !editor.IsReadOnly)
                { SeparatorBefore = true }
            ]);
            return CrystalContextMenu.Create(position ?? new PointF(0, editor.Bounds.Height), "Composer's offering", actions,
                font, new() { Background = new(38, 27, 56), Highlight = new(110, 66, 144), Shortcut = new(238, 185, 252) });
        };

        fields = editors.Select(editor => new LayoutParticipant((o, s, _) => [new(o, s, "Context editor")],
            (p, at) => editor.Bounds = new(at.X, at.Y, p.Size.Width, p.Size.Height))).ToArray();
        var notes = new LayoutParticipant((o, s, _) => [new(o, s, "Context notes")],
            (p, at) => area = new(at.X, at.Y, p.Size.Width, p.Size.Height));
        Host = new(new LayoutParticipant((o, s, orientation) =>
        {
            var slots = new List<LayoutSlot> { new(notes.Suggest(s).Single(), (0, 0)) };
            float width = Math.Max(0, (s.Width >= 760 ? s.Width * .56f : s.Width) - 24);
            float stride = Math.Min(78, Math.Max(0, (s.Height - 30) / 4));
            for (int i = 0; i < fields.Length; i++)
            {
                float y = 30 + i * stride;
                float height = Math.Min(34, Math.Max(0, stride - 20));
                if (width > 0 && height > 0 && y + height <= s.Height)
                    slots.Add(new(fields[i].Suggest((width, height)).Single(), (12, y)));
            }
            return [new(o, s, "Contextual interaction", orientation, slots)];
        }, (p, at) =>
        {
            foreach (var slot in p.Children)
                slot.Proposition.Participant.Arrange(slot.Proposition, (at.X + slot.Offset.X, at.Y + slot.Offset.Y));
        })) { Background = new(21, 28, 38) };
        Host.ContextFallbackProvider = (target, position) =>
        {
            if (target is not CrystalTextEditor editor) return null;
            constructions++;
            return CrystalContextMenu.Text(editor, position, font);
        };
        Host.Bind(notes, Draw);
        for (int i = 0; i < fields.Length; i++) Host.Bind(fields[i], editors[i].OnDraw, editors[i]);

        CrystalTextEditor Make(string text)
        {
            var editor = new CrystalTextEditor(RectangleF.Empty, renderer)
            {
                Text = text, Padding = new(5, 2), WriteClipboardText = services.WriteClipboard,
                ClipboardTextAvailable = () => CrystalContextMenu.HasPlainText(services.DiscoverClipboardFormats())
            };
            if (services.ReadClipboard is { } read)
                editor.RequestClipboardText = () =>
                {
                    if (editor.IsFocused && read() is { } value)
                        editor.Paste(value.Replace("\r", "").Replace("\n", "").Replace("\0", ""));
                };
            return editor;
        }
    }

    private void Draw(SKCanvas canvas)
    {
        using var font = new SKFont(renderer.GetTypeface(renderer.FontFamily), 14);
        using var paint = new SKPaint { IsAntialias = true, Color = new SKColor(91, 210, 224) };
        var labels = new[] { "Inherited standard actions", "Specialized offering", "Read-only", "Explicitly declined context" };
        float stride = Math.Min(78, Math.Max(0, (area.Height - 30) / 4));
        for (int i = 0; i < labels.Length; i++)
            canvas.DrawText(labels[i], area.Left + 12, area.Top + 24 + i * stride, font, paint);
        float x = area.Left + (area.Width >= 760 ? area.Width * .56f + 12 : 12);
        float y = area.Top + (area.Width >= 760 ? 24 : 40 + 4 * stride);
        foreach (string line in new[] { "Constructive delegation", "Right-click / Menu key / Shift+F10", "The host supplies a contextual fallback.",
            "Local offerings override inherited ones.", "The popup borrows the menu until dismissal.",
            "Escape or outside-click withdraws it.", $"Invocations constructed: {constructions}", "See docs/CrystalObjectExperience.md." })
        {
            canvas.DrawText(line, x, y, font, paint);
            y += 22;
        }
    }

    public void Dispose()
    {
        Host.Dispose();
        foreach (var editor in editors) editor.Dispose();
    }
}
