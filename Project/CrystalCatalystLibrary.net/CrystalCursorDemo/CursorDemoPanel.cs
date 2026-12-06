using System.Diagnostics;
using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using CrystalSkia.net;
using SkiaSharp;

namespace CrystalCursorDemo;

internal sealed class CursorDemoPanel : ICrystalPanel
{
    private readonly List<IDisposable> resources = [];
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly CursorArtwork spin;
    private readonly CrystalText status;
    private long lastFrame = -1;

    internal CursorDemoPanel()
    {
        var renderer = new AnsiSkiaRenderer { FontSize = 16 };
        var title = Keep(new CrystalText("Crystal cursors", new AnsiSkiaRenderer { FontSize = 25 }));
        var custom = Keep(new CursorArtwork("Custom Cursor"));
        spin = Keep(new CursorArtwork("Spin", animated: true));
        var position = Keep(new CursorArtwork("Left"));
        var drag = Keep(new CursorArtwork("Drag Me"));
        var parent = Keep(new CursorArtwork("Inherited"));
        var child = Keep(new CursorArtwork("Child"));
        var hand = new StandardCrystalCursor(CrystalCursor.Hand);
        var arrow = new StandardCrystalCursor(CrystalCursor.Arrow);
        var cross = new StandardCrystalCursor(CrystalCursor.Crosshair);

        var ordinary = Button("Default", null);
        var standard = Button("Standard hand", hand);
        var artwork = Button("Custom cursor", custom.Provider);
        var animated = Button("Stationary spin", spin.Provider);
        var assign = Button("Click to change my cursor", null);
        var toolbar = new LayoutGroup(new FlowLayout(8, 8),
            [new(ordinary.Layout), new(standard.Layout), new(artwork.Layout), new(animated.Layout), new(assign.Layout)]);
        var cursorChoice = 0;
        assign.Activated += _ =>
        {
            cursorChoice = (cursorChoice + 1) % 3;
            assign.Cursor = cursorChoice == 1 ? hand : cursorChoice == 2 ? custom.Provider : null;
            ShowStatus(cursorChoice == 1 ? "Runtime assignment · standard hand"
                : cursorChoice == 2 ? "Runtime assignment · custom artwork" : "Runtime assignment · inherited default");
        };

        var positionTile = Keep(new Tile(Label("Move across this tile"), position, draggingEnabled: false));
        var dragTile = Keep(new Tile(Label("Drag across the next tile"), drag, draggingEnabled: true));
        var neighbor = Button("Crosshair", cross);
        var dynamicRow = new LayoutGroup(new FlowLayout(8, 8),
            [new(positionTile.Layout), new(dragTile.Layout), new(neighbor.Layout)]);

        var inherits = Button("Inherit parent", null);
        var resets = Button("Explicit arrow", arrow);
        var replaces = Button("Custom child", child.Provider);
        var nested = Keep(new CrystalLayoutHost(new LayoutGroup(new FlowLayout(8, 8),
            [new(inherits.Layout), new(resets.Layout), new(replaces.Layout)]))
        {
            Cursor = parent.Provider, Padding = new SizeF(10, 10), CornerRadius = 9,
            Background = new SKColor(25, 44, 62)
        });
        nested.Bind(inherits);
        nested.Bind(resets);
        nested.Bind(replaces);

        var hierarchy = Label("Hierarchy · try a child, then the panel padding");
        status = Label("Hover the examples. The spin continues with the pointer still.");
        var stack = new LayoutGroup(new StripLayout(14),
            [new(title.Layout), new(toolbar, Orientation: LayoutOrientation.Horizontal),
             new(dynamicRow, Orientation: LayoutOrientation.Horizontal), new(hierarchy.Layout),
             new(nested.Layout, Orientation: LayoutOrientation.Horizontal), new(status.Layout)]);
        Host = new CrystalLayoutHost(new LayoutParticipant((owner, available, _) =>
            stack.Suggest(available, LayoutOrientation.Vertical).Select(plan =>
                new LayoutProposition(owner, plan.Size, plan.Presentation, children: [new(plan, (0, 0))])),
            (plan, origin) => stack.Arrange(plan.Children[0].Proposition, origin)));
        Host.Bind(title);
        Host.Bind(hierarchy);
        Host.Bind(status);
        foreach (var button in new[] { ordinary, standard, artwork, animated, assign, neighbor }) Host.Bind(button);
        Host.Bind(positionTile.Layout, positionTile);
        Host.Bind(dragTile.Layout, dragTile);
        Host.Bind(nested);

        CrystalText Label(string text) => Keep(new CrystalText(text, renderer));
        CrystalButton Button(string text, ICrystalCursor? cursor) =>
            Keep(new CrystalButton(Label(text)) { Cursor = cursor, Padding = new SizeF(10, 6) });
    }

    public CrystalLayoutHost Host { get; }
    public event Action? LayoutChanged;
    public event Action? RedrawRequested;

    public void ShowStatus(string message)
    {
        status.Text = message;
        LayoutChanged?.Invoke();
        RedrawRequested?.Invoke();
    }

    public void AfterIdle()
    {
        long frame = clock.ElapsedMilliseconds / 35;
        if (frame == lastFrame) return;
        lastFrame = frame;
        spin.SetAngle((frame % 60) * 6);
    }

    private T Keep<T>(T value) where T : IDisposable { resources.Add(value); return value; }

    public void Dispose()
    {
        Host.Dispose();
        for (int i = resources.Count - 1; i >= 0; i--) resources[i].Dispose();
        resources.Clear();
    }

    private sealed class Tile : ICrystalSkia, ICrystalInteractionTarget, ICrystalCursor, IDisposable
    {
        private readonly CrystalText label;
        private readonly CursorArtwork artwork;
        private readonly bool draggingEnabled;
        private readonly SKPaint paint = new() { IsAntialias = true };
        private bool dragging;
        private float thumb = .3f;

        internal Tile(CrystalText label, CursorArtwork artwork, bool draggingEnabled)
        {
            this.label = label;
            this.artwork = artwork;
            this.draggingEnabled = draggingEnabled;
            Layout = new LayoutParticipant(Suggest, Arrange);
        }

        public ILayoutParticipant Layout { get; }
        public RectangleF Bounds { get; set; }
        public CrystalCursorKind CursorKind => CrystalCursorKind.Custom;
        public (PixData pix, int hot_x, int hot_y) GetCustomCursor() => artwork.Provider.GetCustomCursor();
        public event Action? CursorChanged
        {
            add => artwork.Provider.CursorChanged += value;
            remove => artwork.Provider.CursorChanged -= value;
        }

        private IEnumerable<LayoutProposition> Suggest(LayoutParticipant owner, (float Width, float Height) offer,
            LayoutOrientation orientation)
        {
            if (offer.Width < 185 || offer.Height < 66) yield break;
            var text = label.Layout.Suggest((165, 22)).FirstOrDefault();
            if (text is not null) yield return new(owner, (185, 66), "Cursor tile", children: [new(text, (10, 8))]);
        }

        private void Arrange(LayoutProposition plan, (float X, float Y) location)
        {
            Bounds = new RectangleF(location.X, location.Y, plan.Size.Width, plan.Size.Height);
            var text = plan.Children[0];
            label.Layout.Arrange(text.Proposition, (location.X + text.Offset.X, location.Y + text.Offset.Y));
        }

        public void OnDraw(SKCanvas canvas)
        {
            paint.Color = new SKColor(27, 47, 65);
            canvas.DrawRoundRect(new SKRect(Bounds.Left, Bounds.Top, Bounds.Right, Bounds.Bottom), 8, 8, paint);
            paint.Color = new SKColor(77, 103, 123);
            canvas.DrawRect(Bounds.Left + 14, Bounds.Top + 46, Bounds.Width - 28, 3, paint);
            paint.Color = new SKColor(105, 225, 221);
            canvas.DrawCircle(Bounds.Left + 14 + thumb * (Bounds.Width - 28), Bounds.Top + 47, 6, paint);
            label.Draw(canvas);
        }

        public void UpdatePointerOver(PointF? position)
        {
            if (position is { } local) UpdatePointerPosition(local);
        }

        public void UpdatePointerPosition(PointF position)
        {
            if (!draggingEnabled)
            {
                thumb = Math.Clamp(position.X / Bounds.Width, 0, 1);
                artwork.SetText(thumb < .5f ? "Left" : "Right");
            }
        }

        public void PointerDown(PointF position, CrystalMouseButton button)
        {
            if (!draggingEnabled || button != CrystalMouseButton.Left) return;
            dragging = true;
            artwork.SetText("Dragging");
            PointerMove(position);
        }

        public void PointerMove(PointF position)
        {
            if (dragging) thumb = Math.Clamp(position.X / Bounds.Width, 0, 1);
        }

        public void PointerUp(PointF position, CrystalMouseButton button)
        {
            if (button == CrystalMouseButton.Left) CancelPointerCapture();
        }

        public void CancelPointerCapture()
        {
            if (!dragging) return;
            dragging = false;
            artwork.SetText("Drag Me");
        }

        public void OnIdle(double timeSeconds) { }
        public void SetFocus(bool focused) { }
        public void KeyDown(KeyCode key, bool shift, bool control) { }
        public void TextInput(string text) { }
        public void Dispose() => paint.Dispose();
    }
}
