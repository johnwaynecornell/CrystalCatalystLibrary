using CrystalCatalystLibrary.net;
using CrystalOpenAL;
using CrystalOpenGL;
using CrystalSkia.net;
using Silk.NET.OpenGL;
using SkiaSharp;

namespace SlideScramble;

public partial class Window
{
    /// <summary>
    /// Set to true to use OpenGL texture presentation instead of the legacy PresentPix path.
    /// When enabled, the window is created with an OpenGL context and the Skia-rendered
    /// PixData is uploaded to a GL texture each frame.
    /// </summary>
    public const bool UseOpenGLPresentation = true;

    /// <summary>
    /// Set to true to show frame diagnostics (FPS, upload time, draw time) on the HUD.
    /// </summary>
    public const bool ShowDiagnostics = false;

    public CrystalWindow wnd;
    public Grid MyGrid { get; protected set; }
    
    public int ScrambleCount = 128;
    
    public class Animation
    {
        public Func<Window, Animation, bool>? animation;
    }
    
    public Random rand = new Random();

    public class Drag
    {
        public int startX;
        public int startY;
        public int cellX;
        public int cellY;
        internal bool slideBlocked;
    }
    
    private Drag? drag = null;

    public Queue<Animation> Animations = new Queue<Animation>();

    public int sample_count = 0;
    public int sample_index = 0;
    public double[] sample_deltas = new double[256];
    public double last_time = 0;
    
    public PixData pixelBacking;

    public bool? animationLockHoriz = null;
    public int animationOrdinal = 0;
    public float animationTileOffset = 0;

    public class TileView
    {
        public float xx { get; init; }
        public float yy { get; init; }
        public float width { get; init; }
        public float height { get; init; }
    }
    
    public TileView? tileView { get; private set; }

    public GameState State { get; } = new GameState();
    public AudioEngine Audio { get; } = new AudioEngine();
    private readonly CrystalInteraction interaction = new CrystalInteraction();
    private readonly CrystalTextEditor filenameEditor;
    private string filenameBeforeEdit = "session";
    private SessionRecordingController sessions;
    private PuzzleRuleSet activeRules = PuzzleRuleSet.CreateClassic();
    private readonly PortableLensInteractionController lensInteraction = new();
    private readonly PortableLensDoubleClickTracker lensDoubleClick = new();
    private bool controlPressed;
    private SessionRecording? savedSession;
    private int? goal;
    private double lastPlaybackTick;
    private (int X, int Y)? moveHighlight;
    private static readonly string[] mediaLabels = { "Rec", "Save", "Load", "|<", "<", ">", "Play", "Stop", "Continue" };
    private static readonly SlideScrambleLayout.Constraints layoutLimits =
        SlideScrambleLayout.Constraints.Session(mediaLabels.Length);
    private ConfirmationDialog? confirmationDialog;
    private bool showMedia;

    internal static string FormatGameScoreText(int moveCost, int? goalCost) =>
        goalCost.HasValue ? $"Move cost: {moveCost}  Goal cost: {goalCost.Value}" : $"Move cost: {moveCost}";

    internal static string FormatRecordingStatus(RecordingControllerMode mode, int primitivePosition,
        int primitiveCount) => mode switch
    {
        RecordingControllerMode.Playback => $"Primitive playback: {primitivePosition}/{primitiveCount}",
        RecordingControllerMode.Recording => $"Recorded primitives: {primitiveCount}",
        _ => $"Primitive position: {primitivePosition}/{primitiveCount}"
    };

    internal static string FormatPrimitivePosition(int primitivePosition, int primitiveCount) =>
        $"Primitive position: {primitivePosition}/{primitiveCount}";

    internal static string FormatContinueRecordingStatus(int primitivePosition) =>
        $"Recording from primitive position {primitivePosition}. Stop Rec, then Save.";

    // Popup selection integration
    private readonly CrystalPopupHost popupHost = new();
    private readonly BoardCommand[] boardCommands;
    private CrystalCommandMenu? commandMenu;

    private sealed record BoardCommand(
        CrystalMenuEntry Entry, Action? Execute = null, Func<ShortcutKeys, int, bool>? MatchShortcut = null)
    {
        public bool Matches(ShortcutKeys keys, int key) =>
            MatchShortcut?.Invoke(keys, key) ??
            (keys.AllowOrdinary && key is >= 32 and <= 126 && Entry.Shortcut is { Length: 1 } shortcut &&
             char.ToUpperInvariant((char)key) == shortcut[0]);
    }

    private enum SelectionKind { None, Session, Challenge }
    private SelectionKind selectionKind;
    private CrystalSelectionControl? selectionControl;
    private ChallengeCatalog? challengeCatalog;
    private Grid? previewGrid;
    private string selectionMessage = "";
    private SKRect previewArea;

    // OpenGL presentation
    private GL? _gl;
    private GLPixDataPresenter? _glPresenter;
    private bool _glAvailable = false;
    private string? _glError;


    // Grid setup UI state
    public bool ShowGridSetup { get; set; } = false;
    private enum ActiveSlider { None, Columns, Rows }
    private ActiveSlider activeSlider = ActiveSlider.None;

    // Cached Skia rendering resources to avoid per-frame allocations
    private readonly SKPaint bgPaint = new SKPaint
    {
        Color = new SKColor(15, 23, 42), // Slate 900
        Style = SKPaintStyle.Fill,
    };

    private readonly SKPaint boardBgPaint = new SKPaint
    {
        Color = new SKColor(30, 41, 59), // Slate 800
        Style = SKPaintStyle.Fill,
        IsAntialias = true,
    };

    private readonly SKPaint boardBorderPaint = new SKPaint
    {
        Color = new SKColor(51, 65, 85), // Slate 700
        Style = SKPaintStyle.Stroke,
        StrokeWidth = 3,
        IsAntialias = true,
    };

    private readonly SKPaint tilePaint = new SKPaint
    {
        Style = SKPaintStyle.Fill,
        Color = SKColors.White,
        IsAntialias = true,
    };

    private readonly SKPaint activeLinePaint = new SKPaint
    {
        Style = SKPaintStyle.Stroke,
        StrokeWidth = 4,
        Color = new SKColor(249, 115, 22), // Orange 500
        IsAntialias = true,
    };

    private readonly SKPaint hudBarPaint = new SKPaint
    {
        Color = new SKColor(30, 41, 59, 230),
        Style = SKPaintStyle.Fill,
        IsAntialias = true,
    };

    private readonly SKPaint hudTextPaint = new SKPaint
    {
        Color = new SKColor(241, 245, 249),
        IsAntialias = true,
        Style = SKPaintStyle.Fill,
    };

    private readonly SKPaint hudMutedPaint = new SKPaint
    {
        Color = new SKColor(148, 163, 184),
        IsAntialias = true,
        Style = SKPaintStyle.Fill,
    };

    private readonly SKPaint hudAccentPaint = new SKPaint
    {
        Color = new SKColor(56, 189, 248), // Sky 400
        IsAntialias = true,
        Style = SKPaintStyle.Fill,
    };

    private readonly SKPaint bannerBgPaint = new SKPaint
    {
        Color = new SKColor(6, 78, 59, 240), // Emerald 900
        Style = SKPaintStyle.Fill,
        IsAntialias = true,
    };

    private readonly SKPaint bannerBorderPaint = new SKPaint
    {
        Color = new SKColor(16, 185, 129), // Emerald 500
        Style = SKPaintStyle.Stroke,
        StrokeWidth = 3,
        IsAntialias = true,
    };

    private readonly SKPaint bannerTitlePaint = new SKPaint
    {
        Color = new SKColor(253, 224, 71), // Yellow 300
        IsAntialias = true,
        Style = SKPaintStyle.Fill,
    };

    private readonly SKPaint bannerTextPaint = new SKPaint
    {
        Color = new SKColor(240, 253, 244),
        IsAntialias = true,
        Style = SKPaintStyle.Fill,
    };

    private readonly SKPaint panelBgPaint = new SKPaint
    {
        Color = new SKColor(30, 41, 59, 250), // Slate 800
        Style = SKPaintStyle.Fill,
        IsAntialias = true,
    };

    private readonly SKPaint panelBorderPaint = new SKPaint
    {
        Color = new SKColor(71, 85, 105), // Slate 600
        Style = SKPaintStyle.Stroke,
        StrokeWidth = 2,
        IsAntialias = true,
    };

    private readonly SKPaint modalBackdropPaint = new SKPaint
    {
        Color = new SKColor(0, 0, 0, 120),
        Style = SKPaintStyle.Fill,
    };

    private readonly SKPaint sliderTrackPaint = new SKPaint
    {
        Color = new SKColor(51, 65, 85), // Slate 700
        Style = SKPaintStyle.Stroke,
        StrokeWidth = 4,
        StrokeCap = SKStrokeCap.Round,
        IsAntialias = true,
    };

    private readonly SKPaint sliderFillPaint = new SKPaint
    {
        Color = new SKColor(56, 189, 248), // Sky 400
        Style = SKPaintStyle.Stroke,
        StrokeWidth = 4,
        StrokeCap = SKStrokeCap.Round,
        IsAntialias = true,
    };

    private readonly SKPaint sliderThumbPaint = new SKPaint
    {
        Color = SKColors.White,
        Style = SKPaintStyle.Fill,
        IsAntialias = true,
    };

    private readonly SKPaint sliderThumbBorderPaint = new SKPaint
    {
        Color = new SKColor(56, 189, 248), // Sky 400
        Style = SKPaintStyle.Stroke,
        StrokeWidth = 2,
        IsAntialias = true,
    };

    private readonly SKPaint hudChipPaint = new SKPaint
    {
        Color = new SKColor(51, 65, 85, 180),
        Style = SKPaintStyle.Fill,
        IsAntialias = true,
    };

    private readonly SKPaint hudChipBorderPaint = new SKPaint
    {
        Color = new SKColor(71, 85, 105),
        Style = SKPaintStyle.Stroke,
        StrokeWidth = 1.5f,
        IsAntialias = true,
    };

    private readonly CrystalSkia.net.CrystalFontFileFallback fontFallback = CreateFontFallback();

    internal static CrystalSkia.net.CrystalFontFileFallback CreateFontFallback() => new(new[]
    {
        Path.Combine(AppContext.BaseDirectory, "DejaVuSans.ttf"),
        "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
        "/usr/share/fonts/truetype/liberation2/LiberationSans-Regular.ttf",
        @"C:\Windows\Fonts\arial.ttf",
        "/System/Library/Fonts/Supplemental/Arial.ttf"
    });
    private readonly SKFont hudFont;
    private readonly SKFont editorFont;
    private readonly CrystalSkia.net.AnsiSkiaRenderer editorFontResolver = new();
    private readonly SKFont hudBoldFont = new SKFont(SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold) ?? SKTypeface.Default, 15);
    private readonly SKFont bannerTitleFont = new SKFont(SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold) ?? SKTypeface.Default, 24);
    private readonly SKFont bannerTextFont = new SKFont(SKTypeface.FromFamilyName("Arial", SKFontStyle.Normal) ?? SKTypeface.Default, 14);
    private readonly SKFont footerFont;
    private readonly SKFont panelTitleFont = new SKFont(SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold) ?? SKTypeface.Default, 17);

    public Window()
    {
        settingsStore = new SlideScrambleSettingsStore(SlideScrambleSettingsStore.DefaultPath());
        if (!Settings.AudioEnabled) Audio.SetVolume(0f);
        hudFont = new SKFont(fontFallback.FindTypeface("SlideScramble 0123456789") ?? SKTypeface.Default, 14);
        footerFont = new SKFont(fontFallback.FindTypeface("[Space] Commands …") ?? hudFont.Typeface, 12);
        editorFont = new SKFont(hudFont.Typeface, hudFont.Size);
        editorFontResolver.FontFileFallback = fontFallback;
        filenameEditor = new CrystalTextEditor(System.Drawing.RectangleF.Empty, editorFont);
        filenameEditor.TypefaceForGlyph = editorFontResolver.TypefaceForGlyph;
        filenameEditor.TextColor = System.Drawing.Color.FromArgb(hudTextPaint.Color.Alpha, hudTextPaint.Color.Red, hudTextPaint.Color.Green, hudTextPaint.Color.Blue);
        filenameEditor.BackgroundColor = System.Drawing.Color.FromArgb(hudChipPaint.Color.Alpha, hudChipPaint.Color.Red, hudChipPaint.Color.Green, hudChipPaint.Color.Blue);
        filenameEditor.AccentColor = System.Drawing.Color.FromArgb(hudAccentPaint.Color.Alpha, hudAccentPaint.Color.Red, hudAccentPaint.Color.Green, hudAccentPaint.Color.Blue);
        filenameEditor.Text = "session";
        interaction.Add(popupHost);
        MyGrid = new Grid(4, 4);
        sessions = new SessionRecordingController(MyGrid, activeRules);
        UpdateTileView(850, 700);

        // Wire popup closed event
        popupHost.Closed += OnPopupClosed;

        wnd = CrystalWindow.Create(850, 700, "SlideScramble - CrystalCatalyst Showcase");
        wnd.ApplicationRetain();

        // Initialize OpenGL context if using GL presentation
        if (UseOpenGLPresentation)
        {
            try
            {
                bool success = wnd.GLInitVersioned(3, 3);
                if (success)
                {
                    wnd.GLGetVersion(out int major, out int minor);
                    _gl = GL.GetApi(wnd.GLGetProcAddress);
                    _glAvailable = true;
                    Console.WriteLine($"[GL] OpenGL {major}.{minor} context created successfully.");
                }
                else
                {
                    _glError = "GLInitVersioned(3,3) failed";
                    Console.WriteLine($"[GL] Warning: {_glError} — falling back to legacy presentation.");
                }
            }
            catch (Exception ex)
            {
                _glError = ex.Message;
                Console.WriteLine($"[GL] Warning: {_glError} — falling back to legacy presentation.");
            }
        }
        
        clipboard = new CrystalTextClipboard(wnd);
        clipboard.ProvideFailed += error =>
            ShowNotification($"Could not provide clipboard text: {error}", NotificationKind.Error);
        filenameEditor.WriteClipboardText = clipboard.WriteText;
        filenameEditor.RequestClipboardText = PasteFilename;
        wnd.OnDraw = OnDraw;
        wnd.OnIdle = OnIdle;
        wnd.OnResize = OnResize;
        wnd.OnClose = (w) =>
        {
            // Clean up GL resources while context is still available
            if (_glAvailable && _glPresenter != null)
            {
                try
                {
                    w.GLMakeCurrent();
                    _glPresenter.Dispose();
                }
                catch { /* Ignore cleanup errors */ }
            }
            _glPresenter = null;
            _gl = null;

            Audio.Dispose();
            selectionControl?.Dispose();
            filenameEditor.Dispose();
            editorFont.Dispose();
            foreach (var typeface in editorFontResolver.TypefaceCache.Values) typeface.Dispose();
            footerFont.Dispose();
            hudFont.Dispose();
            fontFallback.Dispose();
            if (pixelBacking)
            {
                pixelBacking.Dispose();
            }
            clipboard.Dispose();
            w.ApplicationRelease();
        };
        
        wnd.OnMouseDown = OnMouseDown;
        wnd.OnMouseUp = OnMouseUp;
        wnd.OnMouseMove = OnMouseMove;

        boardCommands = new BoardCommand[]
        {
            new(new CrystalMenuEntry("Edit Board"), OpenBoardEditor),
            new(new CrystalMenuEntry("Rules and Input Preferences"), ShowRulesMenu),
            new(new CrystalMenuEntry("Settings"), ShowSettingsMenu),
            new(new CrystalMenuEntry("Position Portable Lens"), BeginPortableLensPlacement),
            new(new CrystalMenuEntry("Scramble", "S"), ScrambleBoard),
            new(new CrystalMenuEntry("Generate Challenge"), ShowChallengeGenerator),
            new(new CrystalMenuEntry("Reset Board", "X"), ResetBoard),
            new(new CrystalMenuEntry("Grid Setup", "G"), ToggleGridSetup),
            new(new CrystalMenuEntry("3 × 3 Grid", "1"), () => SetGridSize(3)),
            new(new CrystalMenuEntry("4 × 4 Grid", "2"), () => SetGridSize(4)),
            new(new CrystalMenuEntry("6 × 6 Grid", "3"), () => SetGridSize(6)),
            new(new CrystalMenuEntry("8 × 8 Grid", "4"), () => SetGridSize(8)),
            new(new CrystalMenuEntry("Session Controls", "R"), () => showMedia = !showMedia),
            new(new CrystalMenuEntry("Challenges", "C"), () => ShowSelectionPopup(SelectionKind.Challenge)),
            new(new CrystalMenuEntry("Copy Board", "B"), CopyBoard),
            new(new CrystalMenuEntry("Copy Lens", "L"), CopyLens),
            new(new CrystalMenuEntry("Time Reversal", "Ctrl+Shift+R"), ReverseSession, (keys, key) => keys.IsReverse(key)),
            new(new CrystalMenuEntry("Close Menu", "Space / Esc"),
                MatchShortcut: (keys, key) => keys.AllowOrdinary && !keys.Shift && key == (int)KeyCode.Space)
        };
        var modifiers = new ShortcutKeys();
        bool spaceHeld = false;
        wnd.OnKeyUp = (handle, keycode) =>
        {
            modifiers.Release(keycode);
            controlPressed = modifiers.Control;
            if (keycode == (int)KeyCode.Space) spaceHeld = false;
            if (popupHost.IsVisible) popupHost.KeyUp((KeyCode)keycode);
        };
        wnd.OnMouseLeave = handle =>
        {
            interaction.PointerLeave();
            popupHost.PointerLeave();
            handle.QueueRedraw();
        };
        wnd.OnFocusIn = handle =>
        {
            if (popupHost.IsVisible) popupHost.SetFocus(true);
            handle.QueueRedraw();
        };
        wnd.OnFocusOut = handle =>
        {
            popupHost.SetFocus(false);
            modifiers.Clear();
            cancelFilenamePaste = true;
            controlPressed = false;
            lensInteraction.CancelGesture();
            CancelOperationAnimation();
            spaceHeld = false;
            if (inputHelpPreview != null)
            {
                popupHost.Cancel();
                handle.QueueRedraw();
            }
        };
        wnd.OnKeyDown = (handle, keycode) =>
        {
            bool modifierKey = modifiers.Press(keycode);
            controlPressed = modifiers.Control;
            if (modifierKey) return;
            if (keycode == (int)KeyCode.Escape && State.Mode == GameMode.Scrambling)
            {
                CancelScramble();
                return;
            }
            if (activeOperationAnimation != null)
            {
                if (keycode == (int)KeyCode.Escape) CancelOperationAnimation();
                return;
            }
            bool control = modifiers.Control;
            bool shift = modifiers.Shift;
            int commandKey = control && keycode >= 'A' && keycode <= 'Z' ? keycode + ('a' - 'A') : keycode;
            if (modifiers.Other) return;
            if (boardDraft != null)
            {
                if (keycode == (int)KeyCode.Escape && !control) CloseBoardEditor();
                return;
            }
            if (keycode == (int)KeyCode.Space && !control && !shift &&
                !filenameEditor.IsFocused && (commandMenu != null || !popupHost.IsVisible))
            {
                if (spaceHeld) return;
                spaceHeld = true;
                if (rulesMenuVisible) popupHost.Cancel();
                else if (commandMenu != null) DispatchBoardCommand(modifiers, keycode);
                else ShowCommandMenu();
                return;
            }
            if (commandMenu != null)
            {
                if (rulesMenuVisible || !DispatchBoardCommand(modifiers, keycode))
                    popupHost.KeyDown((KeyCode)commandKey, shift, control);
                return;
            }
            // Route to popup when visible
            if (popupHost.IsVisible)
            {
                // Printable characters must become TextInput, not KeyDown
                if (!control && !modifiers.Other && keycode >= 32 && keycode <= 126)
                {
                    popupHost.TextInput(((char)keycode).ToString());
                }
                else
                {
                    popupHost.KeyDown((KeyCode)commandKey, shift, control);
                }
                return;
            }
            if (filenameEditor.IsFocused)
            {
                if (keycode == (int)KeyCode.Escape || keycode == (int)KeyCode.Enter)
                {
                    if (keycode == (int)KeyCode.Escape) filenameEditor.Text = filenameBeforeEdit;
                    interaction.SetFocus(null);
                }
                else if (!control && !modifiers.Other && keycode >= 32 && keycode <= 126)
                    interaction.TextInput(((char)keycode).ToString());
                else
                {
                    try { interaction.KeyDown((KeyCode)commandKey, shift, control); }
                    catch (InvalidOperationException ex) when ((control && commandKey is 'c' or 'x' or 'v') ||
                        ((control || shift) && commandKey is (int)KeyCode.Insert or (int)KeyCode.KP_Insert))
                    {
                        ShowNotification($"Clipboard unavailable: {ex.Message}", NotificationKind.Error);
                    }
                }
                return;
            }
            if ((keycode == (int)KeyCode.Enter || keycode == (int)KeyCode.KP_Enter) &&
                lensInteraction.Phase == PortableLensInteractionPhase.Positioning)
            {
                if (lensInteraction.AcceptPosition())
                    ShowNotification($"Lens accepted. {LensAcceptedHint}");
                wnd.QueueRedraw();
                return;
            }
            if (keycode == (int)KeyCode.Escape && lensInteraction.Phase != PortableLensInteractionPhase.Inactive)
            {
                DismissLens();
                ShowNotification("Portable Lens cancelled");
                wnd.QueueRedraw();
                return;
            }
            if (keycode == (int)KeyCode.Escape && !control)
            {
                if (drag != null)
                {
                    drag = null;
                    if (animationLockHoriz != null && Math.Abs(animationTileOffset) > 0.001f)
                    {
                        bool horizontal = animationLockHoriz.Value;
                        int ordinal = animationOrdinal;
                        float startOffset = animationTileOffset;
                        QueueSnapAnimation(horizontal, ordinal, startOffset, 0, 0);
                    }
                    else
                    {
                        animationLockHoriz = null;
                        animationTileOffset = 0;
                        moveHighlight = null;
                    }
                    return;
                }

                if (ShowGridSetup)
                {
                    ShowGridSetup = false;
                    return;
                }

                if (showMedia)
                {
                    showMedia = false;
                    return;
                }

                return;
            }

            DispatchBoardCommand(modifiers, keycode);
        };
    }


    private bool CanChangeBoard =>
        sessions.Mode == RecordingControllerMode.Idle && State.Mode != GameMode.Scrambling &&
        drag == null && Animations.Count == 0 && activeOperationAnimation == null;

    private bool UseClassicScramble => activeRules.Name == "Classic" &&
        activeRules.ScrambleAllowed.SequenceEqual(new[] { PuzzleOperationIds.Slide }) &&
        activeRules.SolveAllowed.SequenceEqual(new[] { PuzzleOperationIds.Slide }) &&
        sessions.RuntimeUIEnabled.Contains(PuzzleOperationIds.Slide);

    private void ScrambleBoard()
    {
        if (!CanRunBoardCommand("scrambling")) return;
        if (!UseClassicScramble)
        {
            BeginRuleAwareChallenge(1, preserveBoard: true);
            return;
        }
        goal = null;
        State.StartScrambling();
        ScrambleCount = SingleScrambleMoves;
    }

    private void ResetBoard()
    {
        if (!CanRunBoardCommand("resetting the board")) return;
        MyGrid.Reset();
        State.Reset();
        goal = null;
        animationLockHoriz = null;
        animationTileOffset = 0;
    }

    public void Show(bool visible = true)
    {
        wnd.Show(visible);
    }

}
