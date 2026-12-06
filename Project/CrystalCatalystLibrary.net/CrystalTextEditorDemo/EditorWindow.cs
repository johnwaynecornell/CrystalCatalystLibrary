using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalSkia.net;
using SkiaSharp;

namespace CrystalTextEditorDemo;

internal sealed class EditorWindow
{
    private const int Margin = 24;
    private const int FooterHeight = 44;

    private readonly CrystalWindow window;
    private readonly CrystalInteraction interaction = new();
    private readonly CrystalTextEditor editor;
    private readonly CrystalTextClipboard clipboard;
    private readonly HashSet<KeyCode> modifiers = [];
    private readonly SKPaint footerPaint = new() { Color = new SKColor(173, 188, 207), IsAntialias = true };
    private SKBitmap? frame;
    private SKCanvas? canvas;
    private string footer = "Tab inserts  •  F2 wraps  •  Ctrl+Enter commits  •  Esc restores";
    private string committedText;
    private bool pasting;
    private int focusVersion;

    public EditorWindow()
    {
        const int width = 740, height = 460;
        window = CrystalWindow.Create(width, height, "Crystal Text Editor Demo");
        window.ApplicationRetain();

        editor = new CrystalTextEditor(RectangleF.Empty)
        {
            Options = new() { MultiLine = true, AcceptsTab = true },
            BackgroundColor = Color.FromArgb(24, 33, 48),
            TextColor = Color.FromArgb(232, 238, 248),
            AccentColor = Color.FromArgb(55, 100, 167),
            Text = "Name\tCount\tNote\nA\t1\tCafé\nBeta\t12\t🙂\n" +
                "\tIndented\twith a tab\n\t\tTwo tabs\n" +
                "  spaces\tand tabs\n\nTry Tab, then F2 to wrap."
        };
        committedText = editor.Text;

        clipboard = new CrystalTextClipboard(window);
        clipboard.ProvideFailed += ShowStatus;
        editor.WriteClipboardText = clipboard.WriteText;
        editor.RequestClipboardText = Paste;
        editor.CommitRequested += () =>
        {
            committedText = editor.Text;
            ShowStatus("Text committed. Esc restores this version.");
        };

        // CrystalInteraction owns focus and pointer capture and converts window coordinates
        // to coordinates local to the editor before it dispatches pointer events.
        interaction.Add(editor);
        interaction.SetFocus(editor);
        window.OnMouseDown = PointerDown;
        window.OnMouseMove = (w, x, y) =>
        {
            interaction.PointerMove(x, y);
            w.QueueRedraw();
        };
        window.OnMouseUp = (w, button, x, y) =>
        {
            interaction.PointerUp(x, y, (CrystalMouseButton)button);
            w.QueueRedraw();
        };
        window.OnKeyDown = KeyDown;
        window.OnKeyUp = (_, key) => modifiers.Remove((KeyCode)key);
        window.OnFocusOut = w =>
        {
            modifiers.Clear();
            interaction.SetFocus(null);
            focusVersion++;
            w.QueueRedraw();
        };
        window.OnIdle = w =>
        {
            bool wasVisible = editor.CaretVisible;
            interaction.OnIdle(w.uptimeSeconds());
            if (wasVisible != editor.CaretVisible) w.QueueRedraw();
        };
        window.OnDraw = Draw;
        window.OnResize = (_, w, h) => Resize(w, h);
        window.OnClose = w =>
        {
            interaction.Remove(editor);
            editor.Dispose();
            clipboard.Dispose();
            footerPaint.Dispose();
            canvas?.Dispose();
            frame?.Dispose();
            canvas = null;
            frame = null;
            w.ApplicationRelease();
        };
        Resize(width, height);
    }

    public void Run()
    {
        window.Show(true);
        Application.Run();
    }

    private void Resize(int width, int height)
    {
        canvas?.Dispose();
        frame?.Dispose();
        frame = null;
        canvas = null;
        if (width <= 0 || height <= 0) return;
        frame = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        canvas = new SKCanvas(frame);
        editor.Bounds = new RectangleF(Margin, Margin, Math.Max(0, width - 2 * Margin),
            Math.Max(0, height - Margin - FooterHeight));
        window.QueueRedraw();
    }

    private void Draw(CrystalWindow w)
    {
        if (canvas == null || frame == null) return;
        canvas.Clear(new SKColor(15, 22, 34));
        ((ICrystalSkia)editor).OnDraw(canvas);
        canvas.DrawText(footer, Margin, frame.Height - 16, editor.Font, footerPaint);
        canvas.Flush();
        w.PresentImage("rgba:int8", frame.GetPixels(), (IntPtr)frame.ByteCount, frame.Width, frame.Height);
    }

    private void PointerDown(CrystalWindow w, int button, int x, int y)
    {
        const int scroll = 54;
        switch ((CrystalMouseButton)button)
        {
            case CrystalMouseButton.WheelUp: editor.ScrollBy(0, -scroll); break;
            case CrystalMouseButton.WheelDown: editor.ScrollBy(0, scroll); break;
            case CrystalMouseButton.WheelLeft: editor.ScrollBy(-scroll, 0); break;
            case CrystalMouseButton.WheelRight: editor.ScrollBy(scroll, 0); break;
            default:
                interaction.PointerDown(x, y, (CrystalMouseButton)button);
                if (button == (int)CrystalMouseButton.Left) focusVersion++;
                break;
        }
        w.QueueRedraw();
    }

    private void KeyDown(CrystalWindow w, int keyCode)
    {
        var key = (KeyCode)keyCode;
        if (key is KeyCode.Control_Left or KeyCode.Control_Right or KeyCode.Shift_Left or KeyCode.Shift_Right
            or KeyCode.Alt_Left or KeyCode.Alt_Right or KeyCode.Super_Left or KeyCode.Super_Right
            or KeyCode.Meta_Left or KeyCode.Meta_Right)
        {
            modifiers.Add(key);
            return;
        }

        if (!editor.IsFocused) return;
        bool shift = modifiers.Contains(KeyCode.Shift_Left) || modifiers.Contains(KeyCode.Shift_Right);
        bool control = modifiers.Contains(KeyCode.Control_Left) || modifiers.Contains(KeyCode.Control_Right);
        if (modifiers.Any(k => k is KeyCode.Alt_Left or KeyCode.Alt_Right or KeyCode.Super_Left or KeyCode.Super_Right
                or KeyCode.Meta_Left or KeyCode.Meta_Right)) return;

        try
        {
            if (key == KeyCode.Escape)
            {
                editor.Text = committedText;
                ShowStatus("Restored the last commit.");
            }
            else if (key == KeyCode.F2 && !control)
            {
                editor.WordWrap = !editor.WordWrap;
                ShowStatus(editor.WordWrap ? "Word wrap on (F2)" : "Word wrap off (F2)");
            }
            else if (!control && keyCode is >= 32 and <= 126)
                interaction.TextInput(((char)keyCode).ToString());
            else
            {
                if (control && keyCode is >= 'A' and <= 'Z') keyCode += 'a' - 'A';
                interaction.KeyDown((KeyCode)keyCode, shift, control);
            }
        }
        catch (InvalidOperationException ex) when ((control && keyCode is 'c' or 'x' or 'v') ||
            ((control || shift) && keyCode is (int)KeyCode.Insert or (int)KeyCode.KP_Insert))
        {
            ShowStatus($"Clipboard unavailable: {ex.Message}");
        }
        w.QueueRedraw();
    }

    private void Paste()
    {
        if (pasting) return;
        pasting = true;
        var target = (focusVersion, editor.Text, editor.Caret, editor.SelectionStart, editor.SelectionLength);
        try
        {
            string? text = clipboard.ReadText();
            if (!editor.IsFocused || target !=
                (focusVersion, editor.Text, editor.Caret, editor.SelectionStart, editor.SelectionLength)) return;
            if (string.IsNullOrEmpty(text)) ShowStatus("Clipboard has no text to paste.");
            else editor.Paste(text);
        }
        catch (ArgumentException)
        {
            ShowStatus("Clipboard text contains unsupported control characters.");
        }
        finally { pasting = false; }
    }

    private void ShowStatus(string text)
    {
        footer = text;
        window.QueueRedraw();
    }
}
