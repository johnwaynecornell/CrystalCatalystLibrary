using CrystalCatalystLibrary.net;
using CrystalLayout;
using SkiaSharp;

namespace CrystalLayoutDemo;

internal sealed class LayoutWindow
{
    private const int Padding = 24;
    private const int SceneTop = 132;
    private const int InspectorWidth = 302;
    private static readonly float[] Spacings = [4, 10, 20, 32];

    private readonly CrystalWindow window;
    private readonly LayoutScene scene = new();
    private readonly SKPaint paint = new() { IsAntialias = true };
    private readonly SKTypeface typeface;
    private readonly SKFont font;
    private SKBitmap? frame;
    private SKCanvas? canvas;
    private LayoutOrientation orientation = LayoutOrientation.Either;
    private StripDistribution distribution;
    private int spacingIndex = 1;
    private int runSpacingIndex = 2;
    private bool flow;
    private bool mixedCross;
    private bool grouped;
    private bool recursive;
    private bool guides = true;
    private (float Width, float Height)? manualOffer;
    private (float Width, float Height) offer;
    private (float X, float Y) shift;
    private int negotiations;

    private (float X, float Y) Origin => (Padding + shift.X, SceneTop + shift.Y);
    private int InspectorLeft => (frame?.Width ?? 0) - InspectorWidth;
    private (float Width, float Height) MaximumOffer =>
        (Math.Max(0, InspectorLeft - Padding * 3 - 48), Math.Max(0, (frame?.Height ?? 0) - SceneTop - Padding - 48));

    public LayoutWindow()
    {
        const int width = 1080, height = 760;
        typeface = SKTypeface.FromFamilyName("Arial");
        font = new SKFont(typeface, 14);
        window = CrystalWindow.Create(width, height, "CrystalLayout Demo");
        window.ApplicationRetain();
        window.OnDraw = Draw;
        window.OnResize = (_, w, h) => Resize(w, h);
        window.OnMouseDown = PointerDown;
        window.OnKeyDown = KeyDown;
        window.OnClose = w =>
        {
            ReleaseFrame();
            paint.Dispose();
            font.Dispose();
            typeface.Dispose();
            w.ApplicationRelease();
        };
        Resize(width, height);
    }

    public void Run()
    {
        window.Show(true);
        Application.Run();
    }

    private void ReleaseFrame()
    {
        canvas?.Dispose();
        frame?.Dispose();
        canvas = null;
        frame = null;
    }

    private void Resize(int width, int height)
    {
        ReleaseFrame();
        if (width <= 0 || height <= 0) return;
        frame = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        canvas = new SKCanvas(frame);
        Negotiate();
    }

    private void Negotiate()
    {
        var max = MaximumOffer;
        var requested = manualOffer ?? max;
        offer = (Math.Min(requested.Width, max.Width), Math.Min(requested.Height, max.Height));
        ILayoutStrategy strategy = flow
            ? new FlowLayout(Spacings[spacingIndex], Spacings[runSpacingIndex], distribution)
            : new StripLayout(Spacings[spacingIndex], distribution);
        scene.Negotiate(offer, orientation, strategy, grouped, mixedCross, recursive);
        negotiations++;
        Place();
    }

    private void Place()
    {
        scene.Place(Origin);
        window.QueueRedraw();
    }

    private void PointerDown(CrystalWindow w, int button, int x, int y)
    {
        if (button != (int)CrystalMouseButton.Left || x >= InspectorLeft || y < SceneTop) return;
        var origin = Origin;
        manualOffer = (Math.Max(0, x - origin.X), Math.Max(0, y - origin.Y));
        Negotiate();
    }

    private void KeyDown(CrystalWindow w, int keyCode)
    {
        switch ((KeyCode)keyCode)
        {
            case KeyCode.F1: orientation = Next(orientation); break;
            case KeyCode.F2: distribution = Next(distribution); break;
            case KeyCode.F3: grouped = !grouped; break;
            case KeyCode.F4: recursive = !recursive; break;
            case KeyCode.F5: spacingIndex = (spacingIndex + 1) % Spacings.Length; break;
            case KeyCode.F6: guides = !guides; w.QueueRedraw(); return;
            case KeyCode.F7: flow = !flow; break;
            case KeyCode.F8: mixedCross = !mixedCross; break;
            case KeyCode.F9:
                if (!flow) return;
                runSpacingIndex = (runSpacingIndex + 1) % Spacings.Length;
                break;
            case KeyCode.F10:
                if (scene.RestoreAutomatic()) Place();
                return;
            case KeyCode.PageUp:
                if (scene.CycleAlternative(-1)) Place();
                return;
            case KeyCode.PageDown:
                if (scene.CycleAlternative(1)) Place();
                return;
            case KeyCode.Home: manualOffer = null; shift = default; break;
            case KeyCode.Left: ChangeOffer(-20, 0); break;
            case KeyCode.Right: ChangeOffer(20, 0); break;
            case KeyCode.Up: ChangeOffer(0, -20); break;
            case KeyCode.Down: ChangeOffer(0, 20); break;
            default:
                if (keyCode is >= 32 and <= 126) Shift(char.ToLowerInvariant((char)keyCode));
                return;
        }
        Negotiate();
    }

    private static T Next<T>(T value) where T : struct, Enum
    {
        var values = Enum.GetValues<T>();
        return values[(Array.IndexOf(values, value) + 1) % values.Length];
    }

    private void ChangeOffer(int width, int height)
    {
        var max = MaximumOffer;
        manualOffer = (Math.Clamp(offer.Width + width, 0, max.Width), Math.Clamp(offer.Height + height, 0, max.Height));
    }

    private void Shift(char key)
    {
        var (dx, dy) = key switch { 'a' => (-8, 0), 'd' => (8, 0), 'w' => (0, -8), 's' => (0, 8), _ => (0, 0) };
        var next = (Math.Clamp(shift.X + dx, 0, 48), Math.Clamp(shift.Y + dy, 0, 48));
        if (next == shift) return;
        shift = next;
        Place();
    }

    private void Draw(CrystalWindow w)
    {
        if (canvas == null || frame == null) return;
        canvas.Clear(new SKColor(16, 23, 37));
        Text("CrystalLayout", Padding, 39, 27, SKColors.White);
        Text("F1 Orientation   F2 Distribution   F3 Groups   F4 Area metric   F5 Item gap   F6 Guides",
            Padding, 67, 14, new SKColor(177, 198, 224));
        Text("F7 Strip / Flow   F8 Cross cues   F9 Run gap   PgUp / PgDn Plans   F10 Auto",
            Padding, 89, 14, new SKColor(177, 198, 224));
        Text("Resize, click or use arrows to change the offer · WASD moves the accepted plan · Home resets",
            Padding, 111, 14, new SKColor(177, 198, 224));

        var (x, y) = Origin;
        canvas.Save();
        canvas.ClipRect(SKRect.Create(0, SceneTop, Math.Max(0, InspectorLeft), Math.Max(0, frame.Height - SceneTop)));
        Box(SKRect.Create(x, y, offer.Width, offer.Height), new SKColor(38, 56, 79), fill: true);
        Box(SKRect.Create(x, y, offer.Width, offer.Height), new SKColor(115, 157, 200));
        if (scene.Accepted is { } accepted)
        {
            if (guides) DrawEnvelope(accepted, x, y, root: true);
            foreach (var shape in scene.Shapes) DrawShape(shape);
        }
        canvas.Restore();

        // Keep the inspector visible in a narrow window by overlaying its reserved panel.
        float inspector = Math.Max(Padding, InspectorLeft);
        DrawInspector(inspector, SceneTop + 19);
        canvas.Flush();
        w.PresentImage("rgba:int8", frame.GetPixels(), (IntPtr)frame.ByteCount, frame.Width, frame.Height);
    }

    private void DrawEnvelope(LayoutProposition proposition, float x, float y, bool root)
    {
        if (proposition.Children.Count == 0) return;
        Box(SKRect.Create(x, y, proposition.Size.Width, proposition.Size.Height),
            root ? new SKColor(255, 218, 141) : new SKColor(203, 191, 251));
        foreach (var child in proposition.Children)
            DrawEnvelope(child.Proposition, x + child.Offset.X, y + child.Offset.Y, root: false);
    }

    private void DrawShape(LayoutScene.Shape shape)
    {
        var bounds = shape.Bounds;
        var margins = shape.Margins;
        if (guides)
        {
            Box(new SKRect(bounds.Left - margins.Left, bounds.Top - margins.Top,
                bounds.Right + margins.Right, bounds.Bottom + margins.Bottom), new SKColor(115, 140, 167));
            Box(bounds, shape.Color);
        }

        paint.Color = shape.Color;
        paint.Style = SKPaintStyle.Fill;
        switch (shape.Name)
        {
            case "Circle": canvas!.DrawOval(bounds, paint); break;
            case "Triangle":
                using (var triangle = new SKPath())
                {
                    triangle.MoveTo(bounds.MidX, bounds.Top);
                    triangle.LineTo(bounds.Right, bounds.Bottom);
                    triangle.LineTo(bounds.Left, bounds.Bottom);
                    triangle.Close();
                    canvas!.DrawPath(triangle, paint);
                }
                break;
            default: canvas!.DrawRect(bounds, paint); break;
        }
    }

    private void DrawInspector(float x, float y)
    {
        var light = new SKColor(215, 227, 244);
        Line($"Offer   {offer.Width:0.#} × {offer.Height:0.#}", 17, SKColors.White);
        Line($"{(flow ? "Flow" : "Strip")}   ·   {orientation}   ·   {(mixedCross ? "Mixed cross cues" : "Centered cross")}");
        string gap = flow ? $"{Spacings[spacingIndex]} / {Spacings[runSpacingIndex]}" : $"{Spacings[spacingIndex]}";
        Line($"{(grouped ? $"Groups / {distribution}" : distribution)}   ·   Gap {gap}");
        Line($"Score   {(recursive ? "Recursive area" : "Leaf content area")}");
        Line($"Origin   ({Origin.X:0.#}, {Origin.Y:0.#})");
        Line($"Leaf suggestions / candidates   {scene.SuggestCalls} / {scene.LeafCandidates}");
        Line($"Negotiations / placements   {negotiations} / {scene.Placements}");
        y += 6;
        if (scene.Accepted is { } accepted)
        {
            Line($"Plan {scene.AlternativeNumber} / {scene.RootCandidates}   ·   {(scene.Automatic ? "Auto" : "Manual")}",
                17, new SKColor(255, 218, 141));
            Line($"Envelope {accepted.Area:0.#}   Recursive {accepted.RecursiveArea:0.#}");
            Line($"Content {accepted.ContentArea:0.#}   Density {accepted.PackingDensity:P1}");
            y += 5;
            PrintTree(accepted, 0);
        }
        else
        {
            Line("No feasible composition", 17, new SKColor(248, 184, 98));
        }

        void Line(string value, float size = 14, SKColor? color = null)
        {
            Text(value, x, y, size, color ?? light);
            y += 20;
        }

        void PrintTree(LayoutProposition node, int depth)
        {
            string name = node.Orientation == LayoutOrientation.Either
                ? node.Presentation : $"{node.Orientation} · {node.Presentation}";
            Text($"{name}   {node.Size.Width:0.#} × {node.Size.Height:0.#}", x + depth * 12, y, 12, light);
            y += 16;
            foreach (var child in node.Children) PrintTree(child.Proposition, depth + 1);
        }
    }

    private void Text(string value, float x, float y, float size, SKColor color)
    {
        font.Size = size;
        paint.Color = color;
        paint.Style = SKPaintStyle.Fill;
        canvas!.DrawText(value, x, y, font, paint);
    }

    private void Box(SKRect bounds, SKColor color, bool fill = false)
    {
        paint.Color = color;
        paint.Style = fill ? SKPaintStyle.Fill : SKPaintStyle.Stroke;
        paint.StrokeWidth = 1;
        canvas!.DrawRect(bounds, paint);
    }
}
