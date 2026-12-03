using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using CrystalSkia.net;
using SkiaSharp;

namespace CrystalButtonDemo;

internal sealed class ButtonWindow
{
    private const int Margin = 24;
    private const int ButtonTop = 354;
    private readonly CrystalWindow window;
    private readonly CrystalInteraction interaction = new();
    private readonly List<IDisposable> visuals = [];
    private readonly CrystalButton[] buttons;
    private readonly CrystalText pictograph;
    private readonly CrystalText caption;
    private readonly CrystalImage standaloneImage;
    private readonly LayoutGroup samplePair;
    private readonly SKTypeface typeface = SKTypeface.FromFamilyName("Arial");
    private readonly SKFont font;
    private readonly SKPaint paint = new() { IsAntialias = true };
    private SKBitmap? frame;
    private SKCanvas? canvas;
    private LayoutProposition[] plans = [];
    private int selected;
    private int glyphSize;
    private int activations;
    private string lastAction = "Click a button, or focus one with Tab and release Space or Enter.";
    private bool flow;
    private bool sampleVisible;
    private bool glyphVisible;
    private LayoutOrientation orientation = LayoutOrientation.Either;
    private float offerInset;
    private (float Width, float Height) offered;

    internal ButtonWindow()
    {
        const int width = 1040, height = 720;
        font = new SKFont(typeface, 15);
        window = CrystalWindow.Create(width, height, "CrystalButton Demo");
        window.ApplicationRetain();
        var renderer = new AnsiSkiaRenderer { FontFamily = typeface.FamilyName, FontSize = 21, DefaultFg = new SKColor(238, 245, 255) };
        pictograph = Keep(new CrystalText("😀", renderer, (_, glyphPaint) => glyphPaint.Color = new SKColor(255, 210, 112))
        {
            SizeRange = new(new SizeF(8, 10), new SizeF(252, 194))
        });
        caption = Keep(new CrystalText("Layout • fi / WWW / gyp", renderer));
        caption.SizeRange = new(new SizeF(48, 14), new SizeF(250, 30));
        standaloneImage = MakeImage(new SKColor(100, 204, 197));
        samplePair = new LayoutGroup(new StripLayout(14),
        [
            new LayoutChild(standaloneImage.Layout, CrossAlignment: LayoutAlignment.Center),
            new LayoutChild(caption.Layout, CrossAlignment: LayoutAlignment.Center)
        ]);

        buttons =
        [
            MakeButton("Text", "Play", ButtonPresentation.Text, LayoutOrientation.Either),
            MakeButton("Image", null, ButtonPresentation.Image, LayoutOrientation.Either),
            MakeButton("Horizontal", "Shuffle", ButtonPresentation.ImageAndText, LayoutOrientation.Horizontal),
            MakeButton("Vertical", "Record", ButtonPresentation.ImageAndText, LayoutOrientation.Vertical),
            MakeButton("Adaptive", "Library 📚", ButtonPresentation.All, LayoutOrientation.Either)
        ];

        buttons[1].CornerRadius = 0;
        buttons[1].BorderThickness = 2;
        buttons[2].CornerRadius = 18;
        buttons[2].FocusBorderThickness = 3;
        buttons[3].Background = SKColors.Transparent;
        buttons[3].HoverBackground = SKColors.Transparent;
        buttons[3].PressedBackground = SKColors.Transparent;
        buttons[3].BorderThickness = 0;
        buttons[3].FocusBorderThickness = 0;
        buttons[4].DrawFrame = DrawAccentFrame;

        window.OnDraw = Draw;
        window.OnResize = (_, w, h) => Resize(w, h);
        window.OnMouseDown = (w, button, x, y) =>
        {
            interaction.PointerDown(x, y, (CrystalMouseButton)button);
            w.QueueRedraw();
        };
        window.OnMouseMove = (w, x, y) => { interaction.PointerMove(x, y, InsideFrame(x, y)); w.QueueRedraw(); };
        window.OnMouseUp = (w, button, x, y) =>
        {
            interaction.PointerUp(x, y, (CrystalMouseButton)button, InsideFrame(x, y));
            w.QueueRedraw();
        };
        window.OnMouseLeave = w => { interaction.PointerLeave(); w.QueueRedraw(); };
        window.OnFocusOut = w => { interaction.SetFocus(null); interaction.PointerLeave(); w.QueueRedraw(); };
        window.OnKeyDown = (_, key) => KeyDown((KeyCode)key);
        window.OnKeyUp = (w, key) => { interaction.KeyUp((KeyCode)key); w.QueueRedraw(); };
        window.OnClose = w =>
        {
            foreach (var button in buttons) { interaction.Remove(button); button.Dispose(); }
            foreach (var visual in visuals) visual.Dispose();
            ReleaseFrame();
            paint.Dispose();
            font.Dispose();
            typeface.Dispose();
            w.ApplicationRelease();
        };
        Resize(width, height);

        CrystalButton MakeButton(string name, string? text, ButtonPresentation mode, LayoutOrientation axis)
        {
            var label = text is null ? null : Keep(new CrystalText(text, renderer)
            {
                SizeRange = new(new SizeF(13, 13), new SizeF(152, 50))
            });
            var icon = mode == ButtonPresentation.Text ? null : MakeImage(new SKColor(136, 187, 250));
            var result = new CrystalButton(label, icon) { PermittedPresentations = mode, ContentOrientation = axis };
            result.Activated += _ => lastAction = $"{++activations} activations · {name}";
            interaction.Add(result);
            return result;
        }
    }

    private T Keep<T>(T item) where T : IDisposable
    {
        visuals.Add(item);
        return item;
    }

    private CrystalImage MakeImage(SKColor color)
    {
        using var surface = SKSurface.Create(new SKImageInfo(52, 30));
        surface.Canvas.Clear(SKColors.Transparent);
        using var ink = new SKPaint { Color = color, IsAntialias = true };
        surface.Canvas.DrawRoundRect(new SKRect(1, 1, 51, 29), 7, 7, ink);
        ink.Color = new SKColor(27, 53, 71);
        using var triangle = new SKPath();
        triangle.MoveTo(20, 7);
        triangle.LineTo(35, 15);
        triangle.LineTo(20, 23);
        triangle.Close();
        surface.Canvas.DrawPath(triangle, ink);
        return Keep(new CrystalImage(surface.Snapshot(), ownsImage: true)
        {
            SizeRange = new(new SizeF(16, 9), new SizeF(118, 75))
        });
    }

    internal void Run()
    {
        window.Show(true);
        Application.Run();
    }

    private void Resize(int width, int height)
    {
        ReleaseFrame();
        if (width <= 0 || height <= 0) return;
        frame = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        canvas = new SKCanvas(frame);
        Negotiate();
    }

    private void ReleaseFrame()
    {
        canvas?.Dispose();
        frame?.Dispose();
        canvas = null;
        frame = null;
    }

    private void Negotiate()
    {
        float width = frame?.Width ?? 0;
        var emblemOffer = (Width: Math.Min(252, Math.Max(0, width / 3 - Margin)), Height: 194f);
        var emblem = pictograph.Layout.Suggest(emblemOffer).ToArray();
        var chosen = glyphSize switch
        {
            1 => emblem.MinBy(plan => plan.Area),
            2 => emblem.MaxBy(plan => plan.Area),
            _ => emblem.FirstOrDefault()
        };
        glyphVisible = chosen is not null;
        if (chosen is not null) new LayoutPlacement(chosen, (Margin + 12, 118)).Arrange();
        var sample = samplePair.Suggest((Math.Max(0, width - 318 - Margin), 186),
            LayoutOrientation.Horizontal).FirstOrDefault();
        sampleVisible = sample is not null;
        if (sample is not null) new LayoutPlacement(sample, (318, 150)).Arrange();

        offered = (Math.Max(0, width - 2 * Margin - offerInset), Math.Max(0, (frame?.Height ?? 0) - ButtonTop - 78));
        ILayoutStrategy strategy = flow ? new FlowLayout(12, 12) : new StripLayout(12);
        var root = new LayoutGroup(strategy, buttons.Select(button => new LayoutChild(button.Layout,
            CrossAlignment: LayoutAlignment.Center)));
        plans = root.Suggest(offered, orientation).ToArray();
        selected = 0;
        Place();
    }

    private void Place()
    {
        if (plans.Length == 0)
        {
            foreach (var button in buttons) button.Bounds = RectangleF.Empty;
            interaction.SetFocus(null);
        }
        else new LayoutPlacement(plans[selected], (Margin, ButtonTop)).Arrange();
        interaction.Refresh();
        window.QueueRedraw();
    }

    private void KeyDown(KeyCode key)
    {
        switch (key)
        {
            case KeyCode.F1: flow = !flow; break;
            case KeyCode.F2: orientation = (LayoutOrientation)(((int)orientation + 1) % 3); break;
            case KeyCode.F3: glyphSize = (glyphSize + 1) % 3; break;
            case KeyCode.F4:
                buttons[^1].Enabled = !buttons[^1].Enabled;
                interaction.Refresh();
                window.QueueRedraw();
                return;
            case KeyCode.F5:
                var button = buttons[^1];
                button.PermittedPresentations = button.PermittedPresentations switch
                {
                    ButtonPresentation.All => ButtonPresentation.Text,
                    ButtonPresentation.Text => ButtonPresentation.Image,
                    ButtonPresentation.Image => ButtonPresentation.ImageAndText,
                    _ => ButtonPresentation.All
                };
                break;
            case KeyCode.Left: offerInset = Math.Min(720, offerInset + 28); break;
            case KeyCode.Right: offerInset = Math.Max(0, offerInset - 28); break;
            case KeyCode.PageUp:
            case KeyCode.PageDown:
                if (plans.Length > 0)
                {
                    selected = (selected + (key == KeyCode.PageDown ? 1 : plans.Length - 1)) % plans.Length;
                    Place();
                }
                return;
            case KeyCode.Tab:
                var eligible = buttons.Where(item => item.Enabled && item.Accepted is not null).ToArray();
                if (eligible.Length > 0)
                    interaction.SetFocus(eligible[(Array.IndexOf<ICrystal>(eligible, interaction.Focused!) + 1) % eligible.Length]);
                window.QueueRedraw();
                return;
            default:
                interaction.KeyDown(key);
                window.QueueRedraw();
                return;
        }
        Negotiate();
    }

    private void Draw(CrystalWindow w)
    {
        if (canvas is null || frame is null) return;
        canvas.Clear(new SKColor(18, 28, 42));
        Label("CrystalButton", Margin, 37, 26);
        Label("F1 Strip / Flow   F2 Axis   F3 Glyph size   F4 Adaptive enabled   F5 Modes   PgUp / PgDn Plans", Margin, 64);
        Label("Resize or use ← / → to adjust width. Click or Tab to focus a button.", Margin, 88);
        Label($"Standalone glyph · {new[] { "Natural", "Minimum", "Fitted" }[glyphSize]}", Margin, 111);
        Label("Image and text composed independently", 318, 135);
        if (glyphVisible) pictograph.Draw(canvas);
        if (sampleVisible)
        {
            standaloneImage.Draw(canvas);
            caption.Draw(canvas);
        }

        string plan = plans.Length > 0 ? $"{selected + 1}/{plans.Length} · {plans[selected].Orientation} · {plans[selected].Size}" : "No feasible layout";
        Label($"{(flow ? "Flow" : "Strip")} / {orientation} · Offer {offered.Width:0} × {offered.Height:0} · {plan}", Margin, ButtonTop - 15);
        paint.Color = new SKColor(62, 84, 111);
        paint.Style = SKPaintStyle.Stroke;
        canvas.DrawRect(new SKRect(Margin, ButtonTop, Margin + offered.Width, ButtonTop + offered.Height), paint);
        paint.Style = SKPaintStyle.Fill;
        foreach (var button in buttons) button.OnDraw(canvas);
        string modes = string.Join("   ·   ", buttons.Where(b => b.Accepted is not null)
            .Select(b => $"{Presentation(b)} {b.Bounds.Width:0}×{b.Bounds.Height:0}"));
        Label(modes, Margin, frame.Height - 41, 12);
        Label(lastAction, Margin, frame.Height - 17);
        canvas.Flush();
        w.PresentImage("rgba:int8", frame.GetPixels(), (IntPtr)frame.ByteCount, frame.Width, frame.Height);
    }

    private bool InsideFrame(int x, int y) =>
        frame is { } bitmap && x >= 0 && y >= 0 && x < bitmap.Width && y < bitmap.Height;

    private static void DrawAccentFrame(SKCanvas canvas, CrystalButton button)
    {
        var b = button.Bounds;
        using var brush = new SKPaint
        {
            IsAntialias = true,
            Color = !button.Enabled ? new SKColor(44, 44, 53)
                : button.IsPressed ? new SKColor(77, 47, 91)
                : button.IsHovered ? new SKColor(118, 69, 135)
                : new SKColor(81, 54, 102)
        };
        canvas.DrawRoundRect(new SKRect(b.Left, b.Top, b.Right, b.Bottom), 5, 5, brush);
        brush.Color = button.IsFocused && button.Enabled ? new SKColor(255, 218, 150) : new SKColor(183, 135, 206);
        canvas.DrawRect(b.Left + 4, b.Top + 3, Math.Max(0, b.Width - 8), 2, brush);
    }

    private static string Presentation(CrystalButton button) =>
        button.CurrentPresentation == ButtonPresentation.ImageAndText
            ? $"Image+Text ({(button.Accepted!.Orientation == LayoutOrientation.Horizontal ? "H" : "V")})"
            : button.CurrentPresentation.ToString();

    private void Label(string text, float x, float y, float size = 14)
    {
        font.Size = size;
        paint.Color = new SKColor(213, 232, 252);
        canvas!.DrawText(text, x, y, font, paint);
    }
}
