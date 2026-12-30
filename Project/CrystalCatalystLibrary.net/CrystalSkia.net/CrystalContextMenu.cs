using System.Drawing;
using CrystalCatalystLibrary.net;
using SkiaSharp;

namespace CrystalSkia.net;

/// <summary>Semantic command with live availability; the optional image is borrowed.</summary>
public sealed record CrystalContextAction(string Label, Action Execute, Func<bool>? CanExecute = null,
    string? Shortcut = null)
{
    public SKImage? Glyph { get; init; }
    public bool SeparatorBefore { get; init; }
    public bool Enabled => CanExecute?.Invoke() != false;
}

/// <summary>Standard construction helpers. Composers can select, reorder, add or replace
/// actions or supply a completely different popup presentation.</summary>
public static class CrystalContextMenu
{
    public static CrystalContextRequest Create(PointF anchor, string title, IEnumerable<CrystalContextAction> actions,
        SKFont font, CrystalCommandMenuStyle? style = null)
    {
        var commands = actions.ToArray();
        return new(anchor, popup =>
        {
            var menu = new CrystalCommandMenu(title, commands.Select(a =>
                new CrystalMenuEntry(a.Label, a.Shortcut, a.Enabled)
                { Glyph = a.Glyph, SeparatorBefore = a.SeparatorBefore }), font,
                style ?? new CrystalCommandMenuStyle { Background = new SKColor(22, 33, 52) });
            menu.Activated += index =>
            {
                var action = commands[index];
                if (!action.Enabled || !popup.IsVisible) return;
                popup.Accept();
                action.Execute();
            };
            return new(menu);
        });
    }

    public static IReadOnlyList<CrystalContextAction> TextActions(CrystalTextEditor editor) =>
    [
        new("Cut", editor.CutSelection, () => editor.CanCut, "Ctrl+X"),
        new("Copy", editor.CopySelection, () => editor.CanCopy, "Ctrl+C"),
        new("Paste", editor.PasteFromClipboard, () => editor.CanPaste, "Ctrl+V"),
        new("Delete selection", editor.DeleteSelection, () => editor.CanDeleteSelection, "Del"),
        new("Select all", editor.SelectAll, () => editor.CanSelectAll, "Ctrl+A") { SeparatorBefore = true }
    ];

    public static CrystalContextRequest Text(CrystalTextEditor editor, PointF? position, SKFont font,
        CrystalCommandMenuStyle? style = null) =>
        Create(position ?? new PointF(0, editor.Bounds.Height), "Text", TextActions(editor), font, style);

    /// <summary>Recognize plain-text formats supported by Crystal's standard clipboard reader.
    /// Null enumeration means discovery is unavailable, not that the clipboard is empty.</summary>
    public static bool HasPlainText(IReadOnlyList<string>? formats) =>
        formats is null || formats.Any(f => f is "text/plain" or "text/plain;charset=utf-8" or "UTF8_STRING" or "STRING" or "TEXT");
}
