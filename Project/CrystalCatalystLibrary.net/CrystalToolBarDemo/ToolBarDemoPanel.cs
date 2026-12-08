using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using CrystalSkia.net;
using SkiaSharp;

namespace CrystalToolBarDemo;

/// <summary>Exercises toolbar composition using a simulated test selection.</summary>
public sealed class ToolBarDemoPanel : ICrystalPanel
{
    private static readonly (string Name, ILayoutStrategy Strategy)[] Layouts =
    [
        ("Wrapped rows", new Direction(new FlowLayout(9, 9), LayoutOrientation.Horizontal)),
        ("Horizontal strip", new Direction(new StripLayout(9), LayoutOrientation.Horizontal)),
        ("Vertical strip", new Direction(new StripLayout(9), LayoutOrientation.Vertical))
    ];

    private readonly List<IDisposable> visuals = [];
    private readonly AnsiSkiaRenderer renderer = new() { FontSize = 16 };
    private readonly CrystalToolBar options = new();
    private readonly CrystalToolBar commands = new(Layouts[0].Strategy);
    private readonly CrystalToolBar selection = new(new FlowLayout(5, 5));
    private readonly CrystalButton native;
    private readonly CrystalButton managed;
    private readonly CrystalButton run;
    private readonly CrystalButton stop;
    private readonly CrystalButton extra;
    private readonly CrystalText status;
    private bool includeNative = true;
    private bool includeManaged = true;
    private bool running;
    private bool showExtra;
    private bool disposed;
    private int layoutIndex;

    public ToolBarDemoPanel()
    {
        options.Add(Command("Change layout", ChangeLayout));
        options.Add(Command("Change colors", ChangeColors));
        options.Add(Command("Add or remove Details", ToggleDetails));

        native = Selector("Native", () => includeNative, () => SetSelection(!includeNative, includeManaged));
        managed = Selector("Managed", () => includeManaged, () => SetSelection(includeNative, !includeManaged));
        selection.Add(native);
        selection.Add(managed);
        selection.Host.Padding = new SizeF(4, 4);
        selection.Host.Background = new SKColor(25, 41, 59);
        selection.Host.CornerRadius = 12;
        commands.Add(selection.Host);

        commands.Add(Command("Select all", () => SetSelection(true, true)), useSharedStyle: true);
        commands.Add(Command("Clear", () => SetSelection(false, false)), useSharedStyle: true);
        run = Command("Run", () => SetRunning(true), "▶");
        stop = Command(null, () => SetRunning(false), "■");
        stop.Style = stop.Style with { Background = new SKColor(105, 45, 53) };
        commands.Add(run, useSharedStyle: true);
        commands.Add(stop);
        extra = Command("Details", () => ShowStatus("Native and managed are sample test categories."));

        status = Keep(new CrystalText("", renderer));
        var group = new LayoutGroup(new StripLayout(12),
            [new(options.Layout), new(commands.Layout), new(status.Layout)]);
        Host = new CrystalLayoutHost(group);
        Host.Bind(options.Host);
        Host.Bind(commands.Host);
        Host.Bind(status);
        Refresh();
    }

    public CrystalLayoutHost Host { get; }
    public event Action? LayoutChanged
    {
        add => Host.LayoutChanged += value;
        remove => Host.LayoutChanged -= value;
    }
    public event Action? RedrawRequested
    {
        add => Host.RedrawRequested += value;
        remove => Host.RedrawRequested -= value;
    }

    public string Status => status.Text;

    public void ShowStatus(string message) => status.Text = message;

    private void ChangeLayout()
    {
        layoutIndex = (layoutIndex + 1) % Layouts.Length;
        commands.Strategy = Layouts[layoutIndex].Strategy;
        Refresh();
    }

    private void ChangeColors()
    {
        var accent = new SKColor(25, 97, 92);
        commands.Style = commands.Style with
        {
            Background = commands.Style.Background == accent ? CrystalButtonStyle.Default.Background : accent
        };
    }

    private void ToggleDetails()
    {
        showExtra = !showExtra;
        if (showExtra) commands.Add(extra, useSharedStyle: true);
        else commands.Remove(extra.Layout);
    }

    private void SetSelection(bool nativeSelected, bool managedSelected)
    {
        includeNative = nativeSelected;
        includeManaged = managedSelected;
        Refresh();
    }

    private void SetRunning(bool value)
    {
        running = value;
        Refresh();
    }

    private void Refresh()
    {
        int count = (includeNative ? 1 : 0) + (includeManaged ? 1 : 0);
        run.Enabled = count > 0 && !running;
        stop.Enabled = running;
        native.RequestRedraw();
        managed.RequestRedraw();
        ShowStatus($"{Layouts[layoutIndex].Name} · {count} selected · {(running ? "Running (simulated)" : "Idle")}");
    }

    private CrystalButton Command(string? label, Action activate, string? pictogram = null)
    {
        var text = label is null ? null : Keep(new CrystalText(label, renderer));
        var icon = pictogram is null ? null : Keep(new CrystalImage(Rasterize(pictogram), ownsImage: true)
        {
            SizeRange = new(new SizeF(14, 14), new SizeF(20, 20))
        });
        var button = Keep(new CrystalButton(text, icon) { Cursor = new StandardCrystalCursor(CrystalCursor.Hand) });
        button.Activated += _ => activate();
        return button;
    }

    private CrystalButton Selector(string label, Func<bool> selected, Action activate)
    {
        var button = Command(label, activate);
        button.Padding = new SizeF(15, 6);
        button.DrawFrame = (canvas, control) =>
        {
            var bounds = control.Bounds;
            float centerX = bounds.Left + 8, centerY = bounds.Top + bounds.Height / 2;
            using var paint = new SKPaint { IsAntialias = true };
            paint.Color = !control.Enabled ? SKColors.Gray : control.IsPressed ? SKColors.LightSeaGreen :
                control.IsHovered ? SKColors.Aquamarine : SKColors.LightSteelBlue;
            paint.Style = SKPaintStyle.Stroke;
            paint.StrokeWidth = 1.5f;
            canvas.DrawCircle(centerX, centerY, 5, paint);
            if (selected())
            {
                paint.Style = SKPaintStyle.Fill;
                canvas.DrawCircle(centerX, centerY, 3, paint);
            }
            if (control.Enabled && control.IsFocused)
            {
                paint.Style = SKPaintStyle.Stroke;
                paint.Color = control.FocusBorder;
                canvas.DrawRoundRect(SKRect.Create(bounds.X + 1, bounds.Y + 1, bounds.Width - 2, bounds.Height - 2),
                    7, 7, paint);
            }
        };
        return button;
    }

    private SKImage Rasterize(string symbol)
    {
        using var glyphs = renderer.CreateGlyphContext();
        var line = new GlyphLine(symbol, glyphs);
        using var surface = SKSurface.Create(new SKImageInfo(24, 24));
        surface.Canvas.Clear(SKColors.Transparent);
        line.Draw(surface.Canvas, (24 - (line.Right - line.Left)) / 2 - line.Left,
            (24 - line.Ascent - line.Descent) / 2 + line.Ascent);
        return surface.Snapshot();
    }

    private T Keep<T>(T item) where T : IDisposable
    {
        visuals.Add(item);
        return item;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Host.Dispose();
        options.Dispose();
        commands.Dispose();
        selection.Dispose();
        for (int i = visuals.Count - 1; i >= 0; i--) visuals[i].Dispose();
        renderer.TypefaceCache.Clear();
        renderer.FamilyCache.Clear();
    }

    private sealed class Direction(ILayoutStrategy strategy, LayoutOrientation direction) : ILayoutStrategy
    {
        private static readonly FlowLayout Wrapped = new(9, 9);

        public IEnumerable<LayoutProposition> Compose(ILayoutParticipant owner, IReadOnlyList<LayoutChild> children,
            (float Width, float Height) available, LayoutOrientation orientation)
        {
            if (orientation != LayoutOrientation.Either && orientation != direction) return [];
            var plans = strategy.Compose(owner, children, available, direction).ToArray();
            // Keep the layout controls reachable when a strip cannot fit the window.
            return plans.Length > 0 || strategy is FlowLayout
                ? plans : Wrapped.Compose(owner, children, available, direction);
        }
    }
}
