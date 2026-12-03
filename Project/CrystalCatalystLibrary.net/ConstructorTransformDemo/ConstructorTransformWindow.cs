using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using CrystalSkia.net;
using SkiaSharp;

namespace ConstructorTransformDemo;

internal sealed class ConstructorTransformWindow
{
    private const int Margin = 16;
    private const int Shift = 36;
    private readonly CrystalWindow window;
    private readonly CrystalTextClipboard clipboard;
    private readonly ConstructorTransformPanel panel;
    private readonly CrystalLayoutHost root;
    private readonly CrystalText moveLabel;
    private readonly CrystalButton moveButton;
    private readonly CrystalInteraction input = new();
    private readonly HashSet<KeyCode> modifiers = [];
    private readonly SKTypeface face = SKTypeface.FromFamilyName("Arial");
    private readonly SKFont font;
    private readonly SKPaint ink = new() { Color = new SKColor(189, 209, 233), IsAntialias = true };
    private SKBitmap? frame;
    private SKCanvas? canvas;
    private LayoutProposition? plan;
    private bool shifted;

    internal ConstructorTransformWindow()
    {
        window = CrystalWindow.Create(1080, 630, "Constructor Transform");
        window.ApplicationRetain();
        font = new SKFont(face, 14);
        clipboard = new CrystalTextClipboard(window);
        panel = new ConstructorTransformPanel(readClipboard: clipboard.ReadText, writeClipboard: clipboard.WriteText);
        clipboard.ProvideFailed += panel.ShowStatus;

        moveLabel = new CrystalText("Relocate panel", new AnsiSkiaRenderer { FontSize = 17 })
        {
            SizeRange = new(new SizeF(30, 16), new SizeF(180, 25))
        };
        moveButton = new CrystalButton(moveLabel) { PermittedPresentations = ButtonPresentation.Text };
        moveButton.Activated += _ => { shifted = !shifted; Place(); };
        root = new CrystalLayoutHost(new LayoutGroup(new WindowStack(),
            [new(moveButton.Layout), new(panel.Host.Layout)]));
        root.Bind(moveButton);
        root.Bind(panel.Host);
        input.Add(root);

        window.OnResize = (_, width, height) => Resize(width, height);
        window.OnDraw = Draw;
        window.OnMouseDown = (w, b, x, y) => { input.PointerDown(x, y, (CrystalMouseButton)b); w.QueueRedraw(); };
        window.OnMouseMove = (w, x, y) => { input.PointerMove(x, y, InsideFrame(x, y)); w.QueueRedraw(); };
        window.OnMouseUp = (w, b, x, y) => { input.PointerUp(x, y, (CrystalMouseButton)b, InsideFrame(x, y)); w.QueueRedraw(); };
        window.OnMouseLeave = w => { input.PointerLeave(); w.QueueRedraw(); };
        window.OnFocusOut = w => { modifiers.Clear(); input.SetFocus(null); input.PointerLeave(); w.QueueRedraw(); };
        window.OnKeyDown = KeyDown;
        window.OnKeyUp = (w, code) => { modifiers.Remove((KeyCode)code); input.KeyUp((KeyCode)code); w.QueueRedraw(); };
        window.OnIdle = w =>
        {
            bool before = panel.CaretVisible;
            input.OnIdle(w.uptimeSeconds());
            if (before != panel.CaretVisible) w.QueueRedraw();
        };
        window.OnClose = Close;
        Resize(1080, 630);
        input.SetFocus(root);
    }

    internal void Run()
    {
        window.Show(true);
        Application.Run();
    }

    private void Resize(int width, int height)
    {
        ReleaseFrame();
        if (width > 0 && height > 0)
        {
            frame = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
            canvas = new SKCanvas(frame);
        }
        plan = root.Layout.Suggest((Math.Max(0, width - 2 * Margin - Shift), Math.Max(0, height - 2 * Margin - 24)))
            .FirstOrDefault();
        Place();
    }

    private void Place()
    {
        if (plan is null) root.Bounds = RectangleF.Empty;
        else
        {
            // The Relocate button reuses this exact plan.
            new LayoutPlacement(plan, (Margin + (shifted ? Shift : 0), Margin)).Arrange();
        }
        input.Refresh();
        window.QueueRedraw();
    }

    private void KeyDown(CrystalWindow w, int code)
    {
        var key = (KeyCode)code;
        if (key is KeyCode.Shift_Left or KeyCode.Shift_Right or KeyCode.Control_Left or KeyCode.Control_Right
            or KeyCode.Alt_Left or KeyCode.Alt_Right or KeyCode.Super_Left or KeyCode.Super_Right
            or KeyCode.Meta_Left or KeyCode.Meta_Right)
        {
            modifiers.Add(key);
            return;
        }
        bool shift = modifiers.Contains(KeyCode.Shift_Left) || modifiers.Contains(KeyCode.Shift_Right);
        bool control = modifiers.Contains(KeyCode.Control_Left) || modifiers.Contains(KeyCode.Control_Right);
        if (modifiers.Any(k => k is KeyCode.Alt_Left or KeyCode.Alt_Right or KeyCode.Super_Left
            or KeyCode.Super_Right or KeyCode.Meta_Left or KeyCode.Meta_Right)) return;

        try
        {
            if (key == KeyCode.Tab)
            {
                if (input.Focused is null) input.SetFocus(root);
                root.MoveFocus(shift, wrap: true);
            }
            else
            {
                if (control && code is >= 'A' and <= 'Z') key = (KeyCode)(code + 'a' - 'A');
                input.KeyDown(key, shift, control);
            }
        }
        catch (InvalidOperationException error) { panel.ShowStatus(error.Message); }
        w.QueueRedraw();
    }

    private bool InsideFrame(int x, int y) =>
        frame is { } bitmap && x >= 0 && y >= 0 && x < bitmap.Width && y < bitmap.Height;

    private void Draw(CrystalWindow w)
    {
        if (canvas is null || frame is null) return;
        canvas.Clear(new SKColor(13, 21, 33));
        root.OnDraw(canvas);
        string details = panel.Host.Accepted is { } accepted
            ? $"Panel {accepted.Size.Width:0} × {accepted.Size.Height:0}   ·   Tab / Shift+Tab crosses the panel boundary"
            : "Increase window size to fit the panel.";
        canvas.DrawText(details, Margin, frame.Height - 12, font, ink);
        canvas.Flush();
        w.PresentImage("rgba:int8", frame.GetPixels(), (IntPtr)frame.ByteCount, frame.Width, frame.Height);
    }

    private void ReleaseFrame()
    {
        canvas?.Dispose();
        frame?.Dispose();
        canvas = null;
        frame = null;
    }

    private void Close(CrystalWindow w)
    {
        input.Remove(root);
        root.Dispose();
        panel.Dispose();
        moveButton.Dispose();
        moveLabel.Dispose();
        clipboard.Dispose();
        font.Dispose();
        face.Dispose();
        ink.Dispose();
        ReleaseFrame();
        w.ApplicationRelease();
    }

    private sealed class WindowStack : ILayoutStrategy
    {
        public IEnumerable<LayoutProposition> Compose(ILayoutParticipant owner, IReadOnlyList<LayoutChild> children,
            (float Width, float Height) offer, LayoutOrientation orientation)
        {
            if (orientation == LayoutOrientation.Horizontal) yield break;
            var top = children[0].Participant.Suggest((offer.Width, Math.Min(44, offer.Height))).FirstOrDefault();
            if (top is null) yield break;
            float panelY = top.Size.Height + 12;
            var slots = new List<LayoutSlot> { new(top, (0, 0)) };
            if (panelY <= offer.Height && children[1].Participant.Suggest((offer.Width, offer.Height - panelY)).FirstOrDefault() is { } panel)
                slots.Add(new(panel, (0, panelY)));
            yield return new LayoutProposition(owner, offer, "Window composition", LayoutOrientation.Vertical, slots);
        }
    }
}
