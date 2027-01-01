using System.Drawing;
using System.Text.Json.Nodes;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using CrystalSkia.net;
using SkiaSharp;

namespace CrystalTextEditorDemo;

internal sealed class EditorPanel : ICrystalPanel
{
    private readonly CrystalPanelServices services;
    private readonly AnsiSkiaRenderer renderer = new() { FontSize = 16 };
    private readonly CrystalToolBar toolbar = new();
    private readonly List<(CrystalButton Button, CrystalText Label)> commands = [];
    private readonly SKPaint statusPaint = new() { Color = new SKColor(173, 188, 207), IsAntialias = true };
    private RectangleF statusBounds;
    private string status = "Select text and scroll, then capture its state.";
    private readonly LayoutParticipant viewport;
    private CrystalTextEditor target;
    private JsonObject? savedState;
    private string committedText;
    private bool pasting;
    private int caretMode;
    private bool padded = true, regionalCursors = true;
    private readonly StandardCrystalCursor textCursor = new(CrystalCursor.Text);
    private readonly StandardCrystalCursor horizontalCursor = new(CrystalCursor.WEResize);
    private readonly StandardCrystalCursor verticalCursor = new(CrystalCursor.NSResize);
    private bool disposed;

    public EditorPanel(CrystalPanelServices services)
    {
        this.services = services;
        committedText = "Name\tCount\tNote\nA\t1\tCafé\nBeta\t12\t🙂\n" +
            "\tIndented\twith a tab\n\t\tTwo tabs\n" +
            string.Join('\n', Enumerable.Range(1, 30).Select(i =>
                $"Row {i}\tTab stops and scrolling\t{new string('·', 115)}"));
        target = CreateEditor(committedText, new() { MultiLine = true, AcceptsTab = true });

        AddCommand("Wrap", ToggleWrap);
        AddCommand("Read-only", ToggleReadOnly);
        AddCommand("Capture", Capture);
        AddCommand("Restore", () => Restore(replace: false));
        AddCommand("Replace", () => Restore(replace: true));
        AddCommand("Copy JSON", CopyJson);
        AddCommand("Caret", CycleCaret);
        AddCommand("Padding", TogglePadding);
        AddCommand("Cursors", ToggleCursors);

        var footer = new LayoutParticipant(
            (owner, offer, _) => offer.Height >= 24 ? [new LayoutProposition(owner, (offer.Width, 24), "Status")] : [],
            (plan, at) => statusBounds = new RectangleF(at.X, at.Y, plan.Size.Width, plan.Size.Height));
        viewport = new LayoutParticipant(
            (owner, offer, _) => [new LayoutProposition(owner, offer, "Editor")],
            (plan, at) => target.Bounds = new RectangleF(at.X, at.Y, plan.Size.Width, plan.Size.Height));
        Host = new CrystalLayoutHost(new LayoutGroup(new EditorLayout(),
            [new(toolbar.Layout), new(viewport), new(footer)]));
        Host.ContextFallbackProvider = (target, position) => target is CrystalTextEditor editor
            ? CrystalContextMenu.Text(editor, position, editor.Font) : null;
        Host.Bind(toolbar.Host);
        BindEditor();
        Host.Bind(footer, DrawStatus);
    }

    public CrystalLayoutHost Host { get; }

    public event Action? LayoutChanged
    {
        add => Host.LayoutChanged += value;
        remove => Host.LayoutChanged -= value;
    }

    public event Action? RedrawRequested;

    public void ShowStatus(string message)
    {
        status = message;
        RedrawRequested?.Invoke();
    }

    private void DrawStatus(SKCanvas canvas)
    {
        int save = canvas.Save();
        try
        {
            canvas.ClipRect(new SKRect(statusBounds.Left, statusBounds.Top, statusBounds.Right, statusBounds.Bottom));
            canvas.DrawText(status, statusBounds.Left, statusBounds.Bottom - 5, target.Font, statusPaint);
        }
        finally { canvas.RestoreToCount(save); }
    }

    private void AddCommand(string text, Action action)
    {
        var label = new CrystalText(text, renderer);
        var button = new CrystalButton(label) { PermittedPresentations = ButtonPresentation.Text };
        button.Activated += _ => action();
        commands.Add((button, label));
        toolbar.Add(button, useSharedStyle: true);
    }

    private CrystalTextEditor CreateEditor(string text, CrystalTextEditorOptions options)
    {
        // Each editor owns its renderer and glyph cache.
        var editor = new CrystalTextEditor(RectangleF.Empty)
        {
            Options = options,
            BackgroundColor = Color.FromArgb(24, 33, 48),
            TextColor = Color.FromArgb(232, 238, 248),
            AccentColor = Color.FromArgb(55, 100, 167),
            Text = text,
            WriteClipboardText = services.WriteClipboard
        };
        ApplyAppearance(editor);
        if (services.ReadClipboard is not null) editor.RequestClipboardText = () => Paste(editor);
        editor.ClipboardTextAvailable = () => CrystalContextMenu.HasPlainText(services.DiscoverClipboardFormats());
        editor.CommitRequested += () =>
        {
            committedText = editor.Text;
            ShowStatus("Text committed. Esc restores this version.");
        };
        return editor;
    }

    private void BindEditor() => Host.Bind(viewport, target);

    private void ToggleWrap()
    {
        var editor = target;
        editor.WordWrap = !editor.WordWrap;
        ShowStatus(editor.WordWrap ? "Word wrap on" : "Word wrap off");
        Host.FocusChild(target);
    }

    private void ToggleReadOnly()
    {
        var editor = target;
        editor.IsReadOnly = !editor.IsReadOnly;
        ShowStatus(editor.IsReadOnly ? "Read-only mode" : "Editing enabled");
        Host.FocusChild(target);
    }

    private void CycleCaret()
    {
        caretMode = (caretMode + 1) % 4;
        ApplyAppearance(target);
        string[] names = ["Default line", "Thick line", "Block", "Underline"];
        ShowStatus($"{names[caretMode]} caret");
        Host.FocusChild(target);
    }

    private void TogglePadding()
    {
        padded = !padded;
        ApplyAppearance(target);
        ShowStatus(padded ? "Five pixels of viewport padding." : "Zero viewport padding.");
        Host.FocusChild(target);
    }

    private void ToggleCursors()
    {
        regionalCursors = !regionalCursors;
        ApplyAppearance(target);
        ShowStatus(regionalCursors ? "I-beam for text. Directional cursors on the scrollbars." :
            "Text and scrollbars inherit the window cursor.");
        Host.FocusChild(target);
    }

    private void ApplyAppearance(CrystalTextEditor editor)
    {
        editor.Padding = padded ? new SizeF(5, 5) : SizeF.Empty;
        editor.DrawCaret = caretMode switch
        {
            1 => DrawThickCaret,
            2 => DrawBlockCaret,
            3 => DrawUnderlineCaret,
            _ => null
        };
        editor.Cursor = regionalCursors ? textCursor : null;
        editor.HorizontalScrollBarCursor = regionalCursors ? horizontalCursor : null;
        editor.VerticalScrollBarCursor = regionalCursors ? verticalCursor : null;
    }

    private static void DrawThickCaret(SKCanvas canvas, CrystalCaretVisual caret)
    {
        using var paint = new SKPaint { Color = caret.Color, StrokeWidth = 2 };
        canvas.DrawLine(caret.Position.X + 1, caret.LineBounds.Top + 2,
            caret.Position.X + 1, caret.LineBounds.Bottom - 2, paint);
    }

    private static void DrawBlockCaret(SKCanvas canvas, CrystalCaretVisual caret)
    {
        using var paint = new SKPaint { Color = caret.Color.WithAlpha(125) };
        canvas.DrawRect(caret.InsertionCell, paint);
    }

    private static void DrawUnderlineCaret(SKCanvas canvas, CrystalCaretVisual caret)
    {
        using var paint = new SKPaint { Color = caret.Color };
        var cell = caret.InsertionCell;
        canvas.DrawRect(new SKRect(cell.Left, cell.Bottom - 2, cell.Right, cell.Bottom), paint);
    }

    private void Capture()
    {
        savedState = target.CaptureState();
        ShowStatus("Captured editor state. Copy JSON to inspect it.");
    }

    private void Restore(bool replace)
    {
        if (savedState is null)
        {
            ShowStatus("Capture editor state first.");
            return;
        }

        if (replace)
        {
            var old = target;
            RectangleF bounds = old.Bounds;
            var replacement = CreateEditor(old.Text, old.Options);
            Host.Unbind(viewport);
            target = replacement;
            target.Bounds = bounds;
            old.Dispose();
            BindEditor();
            Host.FocusChild(target);
            target.RestoreState(savedState);
        }
        else
        {
            Host.FocusChild(target);
            target.RestoreState(savedState);
        }
        ShowStatus(replace ? "Replaced the editor and restored saved state." : "Restored saved state.");
    }

    private void CopyJson()
    {
        if (savedState is null) ShowStatus("Capture editor state first.");
        else if (services.WriteClipboard is { } write)
        {
            ShowStatus("Copied captured JSON.");
            write(savedState.ToJsonString());
        }
    }

    internal bool HandleCommand(CrystalPanelKey input)
    {
        if (input.Control || input.OtherModifiers) return false;
        switch (input.Key)
        {
            case KeyCode.F2: ToggleWrap(); break;
            case KeyCode.F3: ToggleReadOnly(); break;
            case KeyCode.F4: CycleCaret(); break;
            case KeyCode.F5: Capture(); break;
            case KeyCode.F6: Restore(replace: false); break;
            case KeyCode.F7: Restore(replace: true); break;
            case KeyCode.F8: CopyJson(); break;
            case KeyCode.F9: TogglePadding(); break;
            case KeyCode.F10: ToggleCursors(); break;
            case KeyCode.Escape:
                target.Text = committedText;
                ShowStatus("Restored the last commit.");
                break;
            default: return false;
        }
        return true;
    }

    private void Paste(CrystalTextEditor destination)
    {
        if (pasting || services.ReadClipboard is not { } read) return;
        pasting = true;
        var editor = destination;
        var before = Snapshot();
        try
        {
            string? text = read();
            if (disposed || !ReferenceEquals(target, destination) || !editor.IsFocused || before != Snapshot())
                return;
            if (string.IsNullOrEmpty(text)) ShowStatus("Clipboard has no text to paste.");
            else editor.Paste(text);
        }
        catch (ArgumentException error) { ShowStatus(error.Message); }
        finally { pasting = false; }

        (long, string, int, int, int) Snapshot() =>
            (destination.FocusVersion, editor.Text, editor.Caret, editor.SelectionStart, editor.SelectionLength);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Host.Dispose();
        toolbar.Dispose();
        foreach (var (button, label) in commands)
        {
            button.Dispose();
            label.Dispose();
        }
        statusPaint.Dispose();
        target.Dispose();
    }

    private sealed class EditorLayout : ILayoutStrategy
    {
        public IEnumerable<LayoutProposition> Compose(ILayoutParticipant owner, IReadOnlyList<LayoutChild> children,
            (float Width, float Height) offer, LayoutOrientation orientation)
        {
            const float gap = 8;
            if (offer.Height < 2 * gap) yield break;
            var footer = children[2].Participant.Suggest(offer).FirstOrDefault();
            float footerSpace = footer is null ? 0 : footer.Size.Height + gap;
            float toolbarLimit = offer.Height - footerSpace - gap - 44;
            var toolbarPlan = toolbarLimit > 0
                ? children[0].Participant.Suggest((offer.Width, toolbarLimit), LayoutOrientation.Horizontal).FirstOrDefault()
                : null;
            float editorY = toolbarPlan is null ? 0 : toolbarPlan.Size.Height + gap;
            float editorHeight = offer.Height - editorY - footerSpace;
            if (editorHeight <= 0) yield break;

            var editorPlan = children[1].Participant.Suggest((offer.Width, editorHeight)).First();
            var slots = new List<LayoutSlot>();
            if (toolbarPlan is not null) slots.Add(new(toolbarPlan, (0, 0)));
            slots.Add(new(editorPlan, (0, editorY)));
            if (footer is not null) slots.Add(new(footer, (0, editorY + editorHeight + gap)));
            yield return new LayoutProposition(owner, offer, "Editor panel", orientation, slots);
        }
    }

}
