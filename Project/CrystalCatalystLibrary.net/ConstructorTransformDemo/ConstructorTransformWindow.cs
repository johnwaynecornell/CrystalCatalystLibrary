using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using CrystalOpenGL;
using CrystalSkia.net;
using SkiaSharp;

namespace ConstructorTransformDemo;

internal static class ConstructorTransformWindow
{
    private const int Margin = 16;
    private const int Shift = 36;
    private static readonly ConstructorTransformAppearance DefaultAppearance = new();
    private static readonly (string Name, ConstructorTransformAppearance Appearance)[] Appearances =
    [
        ("Default", DefaultAppearance),
        ("Contrast", DefaultAppearance with
        {
            EditorBackground = Color.FromArgb(40, 27, 52),
            EditorAccent = Color.FromArgb(191, 130, 219),
            PanelBackground = new SKColor(36, 25, 46),
            PanelBorder = new SKColor(130, 90, 153),
            ButtonStyle = CrystalButtonStyle.Default with
            {
                Background = new SKColor(104, 60, 121),
                HoverBackground = new SKColor(129, 73, 148),
                PressedBackground = new SKColor(80, 41, 95),
                CornerRadius = 0,
                BorderThickness = 2
            }
        }),
        ("Large type", DefaultAppearance with
        {
            FontFamily = "DejaVu Sans",
            SuggestedFontSize = 26,
            Italic = true,
            ButtonStyle = CrystalButtonStyle.Default with
            {
                CornerRadius = 13,
                Font = new CrystalFontAppearance
                {
                    Family = "DejaVu Serif", SuggestedFontSize = 22, Bold = true, Italic = false
                }
            }
        })
    ];
    internal static int Run(bool glPresent, TimeSpan resizeDebounce, TimeSpan resizeDebounceTimeout)
    {
        DemoPanel? demo = null;
        GLWindowPixDataPresenter? presenter = null;
        using var window = new CrystalPanelWindow(services => demo = new DemoPanel(services),
            "Constructor Transform", 1080, 630, new CrystalPanelWindowOptions
            {
                ResizeDebounce = resizeDebounce,
                ResizeDebounceTimeout = resizeDebounceTimeout,
                Margins = new LayoutMargins(Margin, Margin, Margin + Shift, Margin + 24),
                PresentOverride = glPresent ? PresentWithOpenGL : null,
                ReleasePresenter = glPresent ? ReleasePresenter : null,
                PlaceRoot = (_, area) => new PointF(area.X + (demo!.Shifted ? Shift : 0), area.Y),
                HandleCommand = key => demo!.HandleCommand(key),
                AfterDraw = (canvas, size) => demo!.DrawFooter(canvas, size, presenter is not null)
            });
        if (glPresent)
        {
            try { presenter = new GLWindowPixDataPresenter(window.Window); }
            catch (Exception error) when (CanFallback(error))
            {
                demo!.ShowStatus($"OpenGL unavailable: {error.Message}");
            }
        }

        demo!.RelocationRequested += window.Relocate;
        try { return window.Run(); }
        finally { demo.RelocationRequested -= window.Relocate; }

        bool PresentWithOpenGL(CrystalWindow _, SKBitmap frame)
        {
            if (presenter is not { } active) return false;

            string? error;
            try
            {
                if (active.Present(frame.GetPixels(), (IntPtr)frame.ByteCount, frame.Width, frame.Height))
                    return true;
                error = active.LastError;
            }
            catch (Exception exception) when (CanFallback(exception)) { error = exception.Message; }

            ReleasePresenter();
            demo!.ShowStatus($"OpenGL presentation failed: {error ?? "unknown error"}");
            return false;
        }

        void ReleasePresenter()
        {
            var active = presenter;
            presenter = null;
            active?.Dispose();
        }

        static bool CanFallback(Exception error) =>
            error is not (OutOfMemoryException or AccessViolationException);
    }

    // The outer panel owns the independent relocation button and embeds the app panel.
    private sealed class DemoPanel : ICrystalPanel
    {
        private readonly ConstructorTransformPanel panel;
        private readonly AnsiSkiaRenderer buttonRenderer = new() { FontSize = 17 };
        private readonly CrystalText moveLabel;
        private readonly CrystalButton moveButton;
        private readonly SKTypeface face = SKTypeface.FromFamilyName("Arial");
        private readonly SKFont font;
        private readonly SKPaint ink = new() { Color = new SKColor(189, 209, 233), IsAntialias = true };
        private int appearanceIndex;
        private bool disposed;

        internal DemoPanel(CrystalPanelServices services)
        {
            font = new SKFont(face, 14);
            panel = new ConstructorTransformPanel(readClipboard: services.ReadClipboard,
                writeClipboard: services.WriteClipboard,
                clipboardTextAvailable: () => CrystalContextMenu.HasPlainText(services.DiscoverClipboardFormats()));
            moveLabel = new CrystalText("Relocate panel", buttonRenderer)
            {
                SizeRange = new(new SizeF(30, 16), new SizeF(180, 25))
            };
            moveButton = new CrystalButton(moveLabel) { PermittedPresentations = ButtonPresentation.Text };
            moveButton.Activated += _ => { Shifted = !Shifted; RelocationRequested?.Invoke(); };
            Host = new CrystalLayoutHost(new LayoutGroup(new WindowStack(),
                [new(moveButton.Layout), new(panel.Host.Layout)]));
            Host.Bind(moveButton);
            Host.Bind(panel.Host);
        }

        public CrystalLayoutHost Host { get; }
        internal bool Shifted { get; private set; }
        internal event Action? RelocationRequested;

        // Forward embedded notifications. The shell removes its handlers on close.
        public event Action? LayoutChanged
        {
            add => panel.LayoutChanged += value;
            remove => panel.LayoutChanged -= value;
        }

        public event Action? RedrawRequested
        {
            add => panel.RedrawRequested += value;
            remove => panel.RedrawRequested -= value;
        }

        public void ShowStatus(string message) => panel.ShowStatus(message);
        public void AfterIdle() => panel.AfterIdle();

        internal bool HandleCommand(CrystalPanelKey key)
        {
            if (key.Key != KeyCode.F2 || key.Control || key.OtherModifiers) return false;
            appearanceIndex = (appearanceIndex + 1) % Appearances.Length;
            panel.Appearance = Appearances[appearanceIndex].Appearance;
            return true;
        }

        internal void DrawFooter(SKCanvas canvas, Size size, bool glActive)
        {
            string details = panel.Host.Accepted is { } accepted
                ? $"F2 Appearance · {Appearances[appearanceIndex].Name}   |   Panel {accepted.Size.Width:0} × {accepted.Size.Height:0}   |   Tab edits · Shift+Tab moves   |   {(glActive ? "OpenGL" : "CPU")}"
                : "Increase window size to fit the panel.";
            canvas.DrawText(details, Margin, size.Height - 12, font, ink);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Host.Dispose();
            panel.Dispose();
            moveButton.Dispose();
            moveLabel.Dispose();
            buttonRenderer.TypefaceCache.Clear();
            buttonRenderer.FamilyCache.Clear();
            font.Dispose();
            face.Dispose();
            ink.Dispose();
        }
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
