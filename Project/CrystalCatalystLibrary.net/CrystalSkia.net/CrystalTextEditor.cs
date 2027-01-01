using System.Drawing;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using CrystalSkia.net;
using SkiaSharp;

namespace CrystalCatalystLibrary.net;

/// <summary>A text editor whose caret and selection use UTF-16 offsets.</summary>
public sealed class CrystalTextEditor : ICrystalSkia, ICrystalInteractionTarget, ICrystalShortcutTarget, IDisposable, ICrystalCursor,
    ICrystalStatePersist, ICrystalInvalidation, ICrystalContextTarget
{
    private readonly CrystalCursorSlot cursor = new();
    private Action? cursorChanged;
    private PointF? pointerPosition;
    private CrystalScrollBar? cursorBar;

    /// <summary>A borrowed text-region cursor and fallback for both scrollbars. Null or None inherits the host.</summary>
    public ICrystalCursor? Cursor
    {
        get => cursor.Provider;
        set
        {
            ValidateCursor(value);
            cursor.Provider = value;
        }
    }

    /// <summary>A borrowed cursor for the horizontal track. Null or None uses the editor fallback.</summary>
    public ICrystalCursor? HorizontalScrollBarCursor
    {
        get => horizontalBar.Cursor;
        set { ValidateCursor(value); horizontalBar.Cursor = value; }
    }

    /// <summary>A borrowed cursor for the vertical track. Null or None uses the editor fallback.</summary>
    public ICrystalCursor? VerticalScrollBarCursor
    {
        get => verticalBar.Cursor;
        set { ValidateCursor(value); verticalBar.Cursor = value; }
    }

    private void ValidateCursor(ICrystalCursor? value)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (ReferenceEquals(value, this)) throw new ArgumentException("A control cannot be its own cursor provider.", nameof(value));
    }

    public event Action? CursorChanged
    {
        add
        {
            if (value is null || disposed) return;
            bool first = cursorChanged is null;
            cursorChanged += value;
            if (first) ObserveCursors(true);
        }
        remove
        {
            if (cursorChanged is null) return;
            cursorChanged -= value;
            if (cursorChanged is null) ObserveCursors(false);
        }
    }

    private void ObserveCursors(bool attach)
    {
        if (attach)
        {
            cursor.Changed += NotifyTextCursorChanged;
            horizontalBar.CursorChanged += NotifyHorizontalCursorChanged;
            verticalBar.CursorChanged += NotifyVerticalCursorChanged;
        }
        else
        {
            cursor.Changed -= NotifyTextCursorChanged;
            horizontalBar.CursorChanged -= NotifyHorizontalCursorChanged;
            verticalBar.CursorChanged -= NotifyVerticalCursorChanged;
        }
    }

    private void NotifyTextCursorChanged()
    {
        if (cursorBar?.ResolveCursor() is null) cursorChanged?.Invoke();
    }
    private void NotifyHorizontalCursorChanged()
    {
        if (cursorBar == horizontalBar) cursorChanged?.Invoke();
    }
    private void NotifyVerticalCursorChanged()
    {
        if (cursorBar == verticalBar) cursorChanged?.Invoke();
    }

    public CrystalCursorKind CursorKind => ResolveCursor()?.CursorKind ?? CrystalCursorKind.None;
    public CrystalCursor GetStandardCursor() =>
        (ResolveCursor() ?? throw new NotSupportedException()).GetStandardCursor();
    public (PixData pix, int hot_x, int hot_y) GetCustomCursor() =>
        (ResolveCursor() ?? throw new NotSupportedException()).GetCustomCursor();
    public ICrystalCursor? ResolveCursor() => disposed ? null : cursorBar?.ResolveCursor() ?? cursor.Resolve();

    private readonly AnsiSkiaRenderer renderer;
    private readonly bool ownsRenderer;
    private readonly GlyphContext glyphs;
    private SKFont? fontOverride;
    private SKFont? inheritedFont;
    private (string Family, float Size, bool Bold, bool Italic) inheritedSettings;
    private (SKFont Font, IntPtr Face, float Size, float Scale, float Skew, bool Bold,
        SKFontHinting Hinting, SKFontEdging Edging, bool Subpixel, bool LinearMetrics,
        bool Bitmaps, bool AutoHint, bool BaselineSnap) fontSettings;
    private (string Family, CrystalFontFileFallback? Files) fallbackSettings;
    private Func<string, SKTypeface?>? typefaceForGlyph;
    private Action<string, SKPaint>? suggestGlyphPaint;
    private Color textColor = Color.White;

    private string text = "";
    private string? wordStartsText;
    private readonly List<int> wordStarts = [];
    private string? layoutText;
    private SizeF layoutSize;
    // A soft-wrap boundary has one text offset and two possible visual caret positions.
    private int? caretRow;
    private const float ScrollBarSize = 12;
    private const float MinTrackLength = 32;
    private readonly CrystalScrollBar horizontalBar = new(RectangleF.Empty, ScrollBarOrientation.Horizontal);
    private readonly CrystalScrollBar verticalBar = new(RectangleF.Empty);
    private CrystalScrollBar? capturedBar;
    private Dictionary<string, GlyphLine> realized = new(StringComparer.Ordinal);
    private EditorLine[] lines = [];
    private float left;
    private float right;
    private float height;
    private RectangleF bounds;
    private float scrollX;
    private float scrollY;
    private PointF? pendingScroll;
    private bool revealCaret = true;
    private CrystalTextEditorOptions options = new();
    private bool disposed;
    private int caret;
    private int anchor;
    private bool dragging;
    private float? preferredX;
    private double? blinkStart;

    private readonly record struct EditorLine(int Start, float Top, GlyphLine Glyphs, bool EndsWithNewline)
    {
        public int End => Start + Glyphs.SourceLength;
        public float Height => Math.Max(1, Glyphs.Ascent + Glyphs.Descent);
        public float Bottom => Top + Height;
    }

    /// <summary>Uses the supplied renderer's live font configuration and fallback policy.</summary>
    public CrystalTextEditor(RectangleF bounds, AnsiSkiaRenderer? renderer = null)
    {
        Bounds = bounds;
        this.renderer = renderer ?? new AnsiSkiaRenderer();
        ownsRenderer = renderer == null;
        glyphs = new GlyphContext(() => Font, ResolveTypeface);
        glyphs.SuggestPaint = (glyph, paint) =>
        {
            paint.Color = ToSkColor(TextColor);
            suggestGlyphPaint?.Invoke(glyph, paint);
        };
    }

    /// <summary>The caller owns the explicit font and any typefaces returned by its resolver.</summary>
    public CrystalTextEditor(RectangleF bounds, SKFont font) : this(bounds)
    {
        Font = font;
    }

    public RectangleF Bounds
    {
        get => bounds;
        set
        {
            if (bounds.Size != value.Size) revealCaret = true;
            bounds = value;
        }
    }
    public SKFont Font
    {
        get
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (fontOverride != null) return fontOverride;
            var settings = (renderer.FontFamily, renderer.FontSize, renderer.DefaultBold, renderer.DefaultItalic);
            if (inheritedFont == null || inheritedSettings != settings)
            {
                var replacement = new SKFont(renderer.GetTypeface(settings.FontFamily), settings.FontSize)
                {
                    Embolden = settings.DefaultBold,
                    SkewX = settings.DefaultItalic ? -0.25f : 0
                };
                inheritedFont?.Dispose();
                inheritedFont = replacement;
                inheritedSettings = settings;
            }
            return inheritedFont;
        }
        set => fontOverride = value ?? throw new ArgumentNullException(nameof(value));
    }

    public void UseRendererFont() => fontOverride = null;

    public Func<string, SKTypeface?>? TypefaceForGlyph
    {
        get => typefaceForGlyph;
        set
        {
            if (typefaceForGlyph == value) return;
            InvalidateGlyphs();
            typefaceForGlyph = value;
        }
    }

    public Color TextColor
    {
        get => textColor;
        set
        {
            if (textColor == value) return;
            InvalidateGlyphs();
            textColor = value;
            RedrawRequested?.Invoke();
        }
    }

    public Action<string, SKPaint>? SuggestGlyphPaint
    {
        get => suggestGlyphPaint;
        set
        {
            if (suggestGlyphPaint == value) return;
            InvalidateGlyphs();
            suggestGlyphPaint = value;
            RedrawRequested?.Invoke();
        }
    }

    public float GlyphRasterScale
    {
        get => glyphs.RasterScale;
        set
        {
            if (glyphs.RasterScale == value) return;
            if (!float.IsFinite(value) || value <= 0) throw new ArgumentOutOfRangeException(nameof(value));
            DiscardLines();
            glyphs.RasterScale = value;
        }
    }

    public void InvalidateGlyphs()
    {
        DiscardLines();
        glyphs.Invalidate();
    }

    private void DiscardLines()
    {
        lines = [];
        realized.Clear();
        layoutText = null;
        preferredX = null;
        revealCaret = true;
    }

    private SKTypeface? ResolveTypeface(string glyph)
    {
        if (fontOverride == null && typefaceForGlyph == null)
            return renderer.TypefaceForGlyph(glyph);
        if (!Font.ContainsGlyphs(glyph))
            return typefaceForGlyph?.Invoke(glyph) ?? renderer.TypefaceForGlyph(glyph);
        return fontOverride == null ? renderer.TypefaceForGlyph(glyph) : null;
    }

    private Color backgroundColor = Color.Black, accentColor = Color.DodgerBlue;
    private Color? caretColor, selectionColor;

    public Color BackgroundColor { get => backgroundColor; set => SetVisual(ref backgroundColor, value); }
    public Color AccentColor { get => accentColor; set => SetVisual(ref accentColor, value); }
    public Color? CaretColor { get => caretColor; set => SetVisual(ref caretColor, value); }
    public Color? SelectionColor { get => selectionColor; set => SetVisual(ref selectionColor, value); }

    private SizeF padding;
    private Action<SKCanvas, CrystalCaretVisual>? drawCaret;

    /// <summary>Symmetric interior padding in logical pixels. Scrollbars retain their outer tracks.</summary>
    public SizeF Padding
    {
        get => padding;
        set
        {
            if (!float.IsFinite(value.Width) || !float.IsFinite(value.Height) || value.Width < 0 || value.Height < 0)
                throw new ArgumentOutOfRangeException(nameof(value));
            if (padding == value) return;
            padding = value;
            layoutText = null;
            revealCaret = true;
            RedrawRequested?.Invoke();
        }
    }

    /// <summary>Replaces the visible caret paint in editor-local coordinates, clipped to the text viewport.</summary>
    public Action<SKCanvas, CrystalCaretVisual>? DrawCaret
    {
        get => drawCaret;
        set => SetVisual(ref drawCaret, value);
    }

    /// <summary>Appearance of both owned scrollbars. Scroll and input remain under editor control.</summary>
    public CrystalScrollBarStyle ScrollBarStyle
    {
        get => horizontalBar.Style;
        set
        {
            if (horizontalBar.Style == value) return;
            horizontalBar.Style = value;
            verticalBar.Style = value;
            RedrawRequested?.Invoke();
        }
    }

    private void SetVisual<T>(ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        RedrawRequested?.Invoke();
    }
    public bool IsFocused { get; private set; }
    /// <summary>Changes on every focus transition, including loss followed by restoration.
    /// Hosts can reject stale clipboard results even when the editor regained focus.</summary>
    public long FocusVersion { get; private set; }
    public bool CaretVisible { get; private set; }
    public int Caret => caret;
    public int SelectionStart => Math.Min(anchor, caret);
    public int SelectionLength => Math.Abs(anchor - caret);
    public string SelectedText => text.Substring(SelectionStart, SelectionLength);
    public event Action? Changed;

    // Presentation state changes keep the host's assigned geometry valid.
    event Action? ICrystalInvalidation.LayoutChanged { add { } remove { } }
    public event Action? RedrawRequested;

    /// <summary>Raised by Ctrl+Enter in multiline mode. The host handles commit and cancellation.</summary>
    public event Action? CommitRequested;

    /// <summary>The host writes selected text to its clipboard. Ctrl+X requires a writer.</summary>
    public Action<string>? WriteClipboardText { get; set; }

    /// <summary>The host requests clipboard text and delivers it through Paste.</summary>
    public Action? RequestClipboardText { get; set; }

    /// <summary>Composer-owned local contextual fulfillment. Null delegates to the
    /// containing composition, if it supplies a fallback.</summary>
    public Func<CrystalTextEditor, PointF?, CrystalContextRequest?>? ContextMenuProvider { get; set; }

    /// <summary>Allow inherited contextual fulfillment when the local provider does not
    /// produce a request. False explicitly declines the gesture in that case.</summary>
    public bool AllowContextFallback { get; set; } = true;

    public CrystalContextRequest? GetContextRequest(PointF? position) => ResolveContext(position, null).Request;

    public CrystalContextResolution ResolveContext(PointF? position, CrystalContextFallback? fallback)
    {
        if (disposed || (position is { } point && !new RectangleF(PointF.Empty, Bounds.Size).Contains(point))) return default;
        var provider = ContextMenuProvider;
        var request = provider?.Invoke(this, position);
        bool delegated = request is null;
        if (delegated)
        {
            if (!AllowContextFallback) return CrystalContextResolution.Decline;
            request = fallback?.Invoke(this, position);
        }
        if (request is null) return default;
        // Right-click does not move the caret or change selection, even outside the selection.
        return new(request with { IsCurrent = () => !disposed && ReferenceEquals(ContextMenuProvider, provider) &&
            (!delegated || AllowContextFallback) && request.Current });
    }

    public bool CanCopy => !disposed && SelectionLength > 0 && WriteClipboardText is not null;
    public bool CanCut => !IsReadOnly && CanCopy;
    public bool CanDeleteSelection => !disposed && !IsReadOnly && SelectionLength > 0;
    public bool CanSelectAll => !disposed && text.Length > 0 && SelectionLength != text.Length;
    /// <summary>Optional inexpensive content discovery; absent means availability is unknown.</summary>
    public Func<bool>? ClipboardTextAvailable { get; set; }
    public bool CanPaste => !disposed && !IsReadOnly && RequestClipboardText is not null &&
        ClipboardTextAvailable?.Invoke() != false;

    public void SelectAll() { if (disposed) return; anchor = 0; Move(text.Length, true); }
    public void CopySelection() { if (CanCopy) WriteClipboardText?.Invoke(SelectedText); }
    public void CutSelection() { if (CanCut) { CopySelection(); DeleteSelection(); } }
    public void DeleteSelection() { if (CanDeleteSelection) ReplaceSelection(""); }
    // The actual request still validates clipboard data and uses the established paste policy.
    public void PasteFromClipboard() { if (!disposed && !IsReadOnly) RequestClipboardText?.Invoke(); }

    public CrystalTextEditorOptions Options
    {
        get => options;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value.TabSize, nameof(value.TabSize));
            if (options == value) return;
            if (!value.MultiLine && text.Contains('\n'))
                throw new InvalidOperationException("Remove the line breaks before switching to single-line mode.");

            var previous = options;
            options = value;
            if (previous.TabSize != value.TabSize)
            {
                foreach (var line in realized.Keys)
                    if (line.Contains('\t')) realized.Remove(line);
                layoutText = null;
                revealCaret = true;
            }
            if (previous.MultiLine != value.MultiLine || previous.WordWrap != value.WordWrap)
            {
                layoutText = null;
                ResetInteraction();
            }
        }
    }

    /// <summary>Multiline mode stores LF. Disabling it with line breaks present throws.</summary>
    public bool MultiLine
    {
        get => Options.MultiLine;
        set => Options = Options with { MultiLine = value };
    }

    /// <summary>Soft-wraps multiline text without adding newline characters.</summary>
    public bool WordWrap
    {
        get => Options.WordWrap;
        set => Options = Options with { WordWrap = value };
    }

    /// <summary>Prevents user edits while preserving navigation, selection, and copy.</summary>
    public bool IsReadOnly
    {
        get => Options.IsReadOnly;
        set => Options = Options with { IsReadOnly = value };
    }

    /// <summary>Whether plain Tab inserts a literal tab via keyboard input.</summary>
    public bool AcceptsTab
    {
        get => Options.AcceptsTab;
        set => Options = Options with { AcceptsTab = value };
    }

    /// <summary>Distance between tab stops in space advances.</summary>
    public int TabSize
    {
        get => Options.TabSize;
        set => Options = Options with { TabSize = value };
    }

    private bool Wraps => MultiLine && WordWrap;

    public string Text
    {
        get => text;
        set
        {
            value = ValidateText(value);
            if (text == value) return;
            pendingScroll = null;
            text = value;
            caret = anchor = text.Length;
            ResetInteraction();
            Changed?.Invoke();
        }
    }

    /// <summary>Captures UTF-16 endpoints and logical pixel scroll offsets.</summary>
    public JsonObject CaptureState()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        PointF offset = pendingScroll ?? new PointF(scrollX, scrollY);
        return new JsonObject
        {
            ["version"] = 1,
            ["caret"] = caret,
            ["selectionAnchor"] = anchor,
            ["horizontalOffset"] = offset.X,
            ["verticalOffset"] = offset.Y
        };
    }

    /// <summary>Restores presentation state against the current text and viewport.</summary>
    public void RestoreState(JsonObject state)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentNullException.ThrowIfNull(state);
        if (!TryReadInt(state["version"], out int version) || version != 1 ||
            !TryReadInt(state["caret"], out int restoredCaret) ||
            !TryReadInt(state["selectionAnchor"], out int restoredAnchor) ||
            !TryReadOffset(state["horizontalOffset"], out float horizontal) ||
            !TryReadOffset(state["verticalOffset"], out float vertical))
            throw new ArgumentException("Invalid or unsupported CrystalTextEditor state.", nameof(state));

        caret = BoundaryAtOrAfter(Math.Clamp(restoredCaret, 0, text.Length));
        anchor = BoundaryAtOrAfter(Math.Clamp(restoredAnchor, 0, text.Length));
        ResetInteraction();
        pendingScroll = new PointF(horizontal, vertical);
        if (Bounds.Width > 0 && Bounds.Height > 0) UpdateViewport();
        RedrawRequested?.Invoke();
    }

    private static bool TryReadInt(JsonNode? node, out int number)
    {
        number = 0;
        return node is JsonValue value && value.TryGetValue(out number);
    }

    private static bool TryReadOffset(JsonNode? node, out float offset)
    {
        offset = 0;
        if (node is not JsonValue value) return false;
        if (value.TryGetValue(out offset)) return float.IsFinite(offset);
        // A JsonObject built in memory can store a different CLR numeric type.
        if (value.TryGetValue<double>(out double number) && double.IsFinite(number) &&
            number >= -float.MaxValue && number <= float.MaxValue)
        {
            offset = (float)number;
            return true;
        }
        if (!value.TryGetValue<int>(out int integer)) return false;
        offset = integer;
        return true;
    }

    public void SetFocus(bool focused)
    {
        if (IsFocused == focused) return;
        IsFocused = focused;
        FocusVersion++;
        ResetInteraction();
        if (!focused) CancelPointerCapture();
    }

    internal void CancelPointerCapture()
    {
        dragging = false;
        capturedBar?.CancelPointerCapture();
        capturedBar = null;
        RefreshCursorRegion();
    }

    void ICrystalInteractionTarget.CancelPointerCapture() => CancelPointerCapture();

    /// <summary>Updates the caret blink using the host's monotonic time in seconds.</summary>
    public void OnIdle(double timeSeconds)
    {
        if (!IsFocused) return;
        if (blinkStart == null || timeSeconds < blinkStart.Value) blinkStart = timeSeconds;
        CaretVisible = (timeSeconds - blinkStart.Value) % 1.0 < 0.5;
    }

    private void EnsureLayout()
    {
        var font = Font;
        var currentFont = (font, font.Typeface?.Handle ?? IntPtr.Zero, font.Size, font.ScaleX, font.SkewX,
            font.Embolden, font.Hinting, font.Edging, font.Subpixel, font.LinearMetrics,
            font.EmbeddedBitmaps, font.ForceAutoHinting, font.BaselineSnap);
        var currentFallback = (renderer.FontFamily, renderer.FontFileFallback);
        if (fontSettings != currentFont || fallbackSettings != currentFallback)
        {
            InvalidateGlyphs();
            fontSettings = currentFont;
            fallbackSettings = currentFallback;
        }
        if (layoutText == text && layoutSize == Bounds.Size) return;

        var updated = new Dictionary<string, GlyphLine>(StringComparer.Ordinal);
        var logicalLines = new List<(int Start, GlyphLine Glyphs)>();
        int start = 0;
        foreach (string content in text.Split('\n'))
        {
            if (!updated.TryGetValue(content, out var line))
            {
                if (!realized.TryGetValue(content, out line)) line = new GlyphLine(content, glyphs, TabSize);
                updated.Add(content, line);
            }
            logicalLines.Add((start, line));
            start += content.Length + 1;
        }
        realized = updated;

        float width = Math.Max(0, Bounds.Width);
        float availableHeight = Math.Max(0, Bounds.Height);
        bool horizontal = false, vertical = false;
        // Reserving one track can make the other necessary. Each pass only adds tracks.
        while (true)
        {
            trackWidth = width - (vertical ? ScrollBarSize : 0);
            trackHeight = availableHeight - (horizontal ? ScrollBarSize : 0);
            viewLeft = Math.Min(padding.Width, trackWidth / 2);
            viewTop = Math.Min(padding.Height, trackHeight / 2);
            ViewWidth = trackWidth - 2 * viewLeft;
            ViewHeight = trackHeight - 2 * viewTop;
            BuildRows(logicalLines);
            bool needVertical = MultiLine && width >= 2 * ScrollBarSize &&
                width - ScrollBarSize > 2.0 * padding.Width && ViewHeight > 0 && availableHeight >= MinTrackLength + ScrollBarSize && height > ViewHeight;
            bool needHorizontal = width >= MinTrackLength + ScrollBarSize && ScrollWidth > ViewWidth &&
                availableHeight >= ScrollBarSize + (MultiLine ? ScrollBarSize : height) + 2.0 * padding.Height &&
                ViewWidth > 0;
            if ((!needVertical || vertical) && (!needHorizontal || horizontal)) break;
            vertical |= needVertical;
            horizontal |= needHorizontal;
        }

        horizontalBar.Bounds = horizontal ? new RectangleF(0, trackHeight, trackWidth, ScrollBarSize) : RectangleF.Empty;
        verticalBar.Bounds = vertical ? new RectangleF(trackWidth, 0, ScrollBarSize, trackHeight) : RectangleF.Empty;
        caretRow = null;
        preferredX = null;
        layoutText = text;
        layoutSize = Bounds.Size;
    }

    private void BuildRows(List<(int Start, GlyphLine Glyphs)> logicalLines)
    {
        var rows = new List<EditorLine>();
        height = left = right = 0;
        foreach (var (start, line) in logicalLines)
        {
            int offset = start;
            foreach (var row in Wraps ? line.Wrap(Math.Max(0, ViewWidth - 1)) : [line])
            {
                int end = offset + row.SourceLength;
                var placed = new EditorLine(offset, height, row, end < text.Length && text[end] == '\n');
                rows.Add(placed);
                height = placed.Bottom;
                offset = end;
                left = Wraps ? 0 : Math.Min(left, row.Left);
                right = Math.Max(right, Wraps ? row.Right - row.Left : row.Right);
            }
        }
        lines = rows.ToArray();
    }

    private float trackWidth, trackHeight, viewLeft, viewTop;
    private float ViewWidth { get; set; }
    private float ViewHeight { get; set; }
    private float ScrollWidth => right - left + 1;
    private float MaxScrollX => Math.Max(0, ScrollWidth - ViewWidth);
    private float MaxScrollY => Math.Max(0, height - ViewHeight);
    private float RowOrigin(EditorLine line) => Wraps ? -line.Glyphs.Left : -left;
    private float TopInset => MultiLine ? 0 : Math.Max(0, (ViewHeight - height) / 2);

    private void ClampScroll()
    {
        scrollX = Math.Clamp(scrollX, 0, MaxScrollX);
        scrollY = Math.Clamp(scrollY, 0, MaxScrollY);
        SetBarViewport(horizontalBar, ViewWidth, ScrollWidth, scrollX, MaxScrollX);
        SetBarViewport(verticalBar, ViewHeight, height, scrollY, MaxScrollY);
    }

    private static void SetBarViewport(CrystalScrollBar bar, float view, float content, float offset, float range)
    {
        bar.ViewportRatio = bar.Bounds.IsEmpty || range == 0 ? 1 : view / content;
        bar.Offset = bar.Visible ? offset / range : 0;
    }

    private int CurrentRow => caretRow ?? LineAtOffset(caret);

    private void UpdateViewport()
    {
        EnsureLayout();
        if (pendingScroll is { } offset && ViewWidth > 0 && ViewHeight > 0)
        {
            scrollX = offset.X;
            scrollY = offset.Y;
            pendingScroll = null;
            revealCaret = false;
        }
        ClampScroll();
        if (revealCaret && IsFocused && ViewWidth > 0 && ViewHeight > 0)
        {
            revealCaret = false;
            var line = lines[CurrentRow];
            float x = GetX(line, caret) + RowOrigin(line);
            scrollX = Math.Clamp(scrollX, x + Math.Min(0, 1 - ViewWidth), x);
            // A line taller than the viewport starts at the top of the viewport.
            scrollY = Math.Clamp(scrollY, Math.Min(line.Bottom - ViewHeight, line.Top), line.Top);
            ClampScroll();
        }
        if (capturedBar is { Visible: false })
        {
            capturedBar.CancelPointerCapture();
            capturedBar = null;
        }
        RefreshCursorRegion();
    }

    public SizeF ContentSize
    {
        get { EnsureLayout(); return new SizeF(ScrollWidth, height); }
    }

    public PointF ScrollOffset
    {
        get { UpdateViewport(); return new PointF(scrollX, scrollY); }
    }

    /// <summary>Scrolls the viewport by logical pixels without moving the caret.</summary>
    public void ScrollBy(float horizontal, float vertical)
    {
        if (!float.IsFinite(horizontal)) throw new ArgumentOutOfRangeException(nameof(horizontal));
        if (!float.IsFinite(vertical)) throw new ArgumentOutOfRangeException(nameof(vertical));
        UpdateViewport();
        pendingScroll = null;
        scrollX += horizontal;
        scrollY += vertical;
        ClampScroll();
    }

    public void OnDraw(SKCanvas canvas)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        UpdateViewport();
        using var paint = new SKPaint { IsAntialias = true };
        int saved = canvas.Save();
        try
        {
            canvas.Translate(Bounds.X, Bounds.Y);
            var outer = SKRect.Create(trackWidth, trackHeight);
            var area = SKRect.Create(viewLeft, viewTop, ViewWidth, ViewHeight);
            paint.Color = ToSkColor(BackgroundColor);
            canvas.DrawRect(new SKRect(0, 0, Math.Max(0, Bounds.Width), Math.Max(0, Bounds.Height)), paint);
            canvas.Save();
            canvas.ClipRect(outer);
            int textLayer = canvas.Save();
            canvas.ClipRect(area);
            int selectionEnd = SelectionStart + SelectionLength;
            int caretLine = CurrentRow;
            for (int i = LineAtY(scrollY - TopInset); i < lines.Length; i++)
            {
                var line = lines[i];
                float origin = viewLeft + RowOrigin(line) - scrollX;
                float top = viewTop + line.Top + TopInset - scrollY;
                if (top >= area.Bottom || area.IsEmpty) break;
                float bottom = top + line.Height;
                if (IsFocused && SelectionLength > 0 && SelectionStart <= line.End && selectionEnd > line.Start)
                {
                    float start = origin + GetX(line, Math.Max(line.Start, SelectionStart));
                    float end = origin + GetX(line, Math.Min(line.End, selectionEnd));
                    if (line.EndsWithNewline && selectionEnd > line.End) end += Math.Max(1, line.Height / 4);
                    paint.Color = ToSkColor(SelectionColor ?? AccentColor);
                    canvas.DrawRect(new SKRect(start, MultiLine ? top : area.Top, end, MultiLine ? bottom : area.Bottom), paint);
                }
                line.Glyphs.Draw(canvas, origin, top + line.Glyphs.Ascent);
                if (CaretVisible && i == caretLine)
                {
                    paint.Color = ToSkColor(CaretColor ?? TextColor);
                    float x = origin + GetX(line, caret);
                    if (drawCaret is { } draw)
                    {
                        int index = line.Glyphs.GetInsertionIndex(caret - line.Start);
                        float advance = index < line.Glyphs.Glyphs.Count
                            ? line.Glyphs.GetCaretX(index + 1) - line.Glyphs.GetCaretX(index)
                            : Font.MeasureText(" ");
                        var visual = new CrystalCaretVisual(caret, new SKPoint(x, top + line.Glyphs.Ascent),
                            new SKRect(area.Left, top, area.Right, bottom),
                            SKRect.Create(x, top, Math.Max(1, advance), line.Height), area, paint.Color);
                        int caretLayer = canvas.Save();
                        try { draw(canvas, visual); }
                        finally { canvas.RestoreToCount(caretLayer); }
                    }
                    else
                    {
                        float inset = (MultiLine ? line.Height : ViewHeight) * .125f;
                        canvas.DrawLine(x, (MultiLine ? top : area.Top) + inset, x,
                            (MultiLine ? bottom : area.Bottom) - inset, paint);
                    }
                }
            }
            canvas.RestoreToCount(textLayer);
            paint.Style = SKPaintStyle.Stroke;
            paint.Color = ToSkColor(IsFocused ? AccentColor : TextColor);
            canvas.DrawRect(outer, paint);
            canvas.Restore();
            horizontalBar.OnDraw(canvas);
            verticalBar.OnDraw(canvas);
        }
        finally { canvas.RestoreToCount(saved); }
    }

    private static SKColor ToSkColor(Color color) => new(color.R, color.G, color.B, color.A);

    private void ResetInteraction()
    {
        preferredX = null;
        caretRow = null;
        revealCaret = true;
        ResetBlink();
    }

    private void ResetBlink()
    {
        blinkStart = null;
        CaretVisible = IsFocused;
    }

    public void PointerDown(PointF position, CrystalMouseButton button)
    {
        if (button != CrystalMouseButton.Left)
        {
            if (new RectangleF(PointF.Empty, Bounds.Size).Contains(position)) TryScrollWheel(button);
            return;
        }
        UpdateViewport();
        pointerPosition = position;
        capturedBar = BarAt(position);
        if (capturedBar is { } bar)
        {
            bar.PointerDown(Local(bar, position), button);
            ApplyBarOffset(bar);
            RefreshCursorRegion();
            return;
        }
        if (ViewWidth <= 0 || ViewHeight <= 0 || position.X >= trackWidth || position.Y >= trackHeight) return;
        MoveToPoint(position, false);
        dragging = true;
        RefreshCursorRegion();
    }

    internal bool TryScrollWheel(CrystalMouseButton button)
    {
        (float x, float y) wheel = button switch
        {
            CrystalMouseButton.WheelUp => (0, -48),
            CrystalMouseButton.WheelDown => (0, 48),
            CrystalMouseButton.WheelLeft => (-48, 0),
            CrystalMouseButton.WheelRight => (48, 0),
            _ => (0, 0)
        };
        if (wheel == (0, 0)) return false;
        var previous = ScrollOffset;
        ScrollBy(wheel.x, wheel.y);
        if (ScrollOffset == previous) return false;
        RedrawRequested?.Invoke();
        return true;
    }

    private CrystalScrollBar? BarAt(PointF position) =>
        verticalBar.Visible && verticalBar.Bounds.Contains(position) ? verticalBar :
        horizontalBar.Visible && horizontalBar.Bounds.Contains(position) ? horizontalBar : null;

    private void RefreshCursorRegion()
    {
        var next = capturedBar ?? (!dragging && pointerPosition is { } point ? BarAt(point) : null);
        if (ReferenceEquals(cursorBar, next)) return;
        cursorBar = next;
        cursorChanged?.Invoke();
    }

    public void UpdatePointerOver(PointF? position)
    {
        pointerPosition = position;
        bool horizontalWasHovered = horizontalBar.IsHovered, verticalWasHovered = verticalBar.IsHovered;
        horizontalBar.UpdatePointerOver(position is { } point ? Local(horizontalBar, point) : null);
        verticalBar.UpdatePointerOver(position is { } other ? Local(verticalBar, other) : null);
        RefreshCursorRegion();
        if (horizontalWasHovered != horizontalBar.IsHovered || verticalWasHovered != verticalBar.IsHovered)
            RedrawRequested?.Invoke();
    }

    public void PointerMove(PointF position)
    {
        UpdatePointerOver(position);
        if (capturedBar is { } bar)
        {
            UpdateViewport();
            if (bar.Visible)
            {
                bar.PointerMove(Local(bar, position));
                ApplyBarOffset(bar);
            }
            return;
        }
        if (!dragging) return;
        UpdateViewport();
        MoveToPoint(position, true);
        UpdateViewport();
    }

    public void PointerUp(PointF position, CrystalMouseButton button)
    {
        if (button != CrystalMouseButton.Left) return;
        if (capturedBar is { } bar)
        {
            bar.PointerUp(Local(bar, position), button);
            capturedBar = null;
            UpdatePointerOver(position);
            return;
        }
        if (!dragging) return;
        UpdateViewport();
        MoveToPoint(position, true);
        dragging = false;
        UpdatePointerOver(position);
    }

    private static PointF Local(CrystalScrollBar bar, PointF position) =>
        new(position.X - bar.Bounds.X, position.Y - bar.Bounds.Y);

    private void ApplyBarOffset(CrystalScrollBar bar)
    {
        revealCaret = false;
        if (bar == horizontalBar) scrollX = bar.Offset * MaxScrollX;
        else scrollY = bar.Offset * MaxScrollY;
    }

    public bool HandleTab(bool shift)
    {
        if (shift || IsReadOnly || !AcceptsTab) return false;
        ReplaceSelection("\t");
        return true;
    }

    public bool ClaimsShortcut(KeyCode key, bool shift, bool control) =>
        (control && key is (KeyCode.A or KeyCode.C or KeyCode.X or KeyCode.V or
            KeyCode.Left or KeyCode.Right or KeyCode.KP_Left or KeyCode.KP_Right or
            KeyCode.Home or KeyCode.End or KeyCode.KP_Home or KeyCode.KP_End or
            KeyCode.Insert or KeyCode.KP_Insert)) ||
        (control && MultiLine && key is (KeyCode.Enter or KeyCode.KP_Enter)) ||
        (!control && shift && key is (KeyCode.Insert or KeyCode.KP_Insert));

    public void KeyDown(KeyCode key, bool shift, bool control)
    {
        if (key == KeyCode.Tab && !control)
        {
            HandleTab(shift);
            return;
        }
        ResetBlink();
        if (control || (shift && key is (KeyCode.Insert or KeyCode.KP_Insert)))
        {
            HandleShortcut(key, shift, control);
            return;
        }
        EnsureLayout();
        int lineIndex = CurrentRow;
        var line = lines[lineIndex];
        switch (key)
        {
            case KeyCode.Left:
                Move(!shift && SelectionLength > 0 ? SelectionStart : Previous(lineIndex), shift);
                break;
            case KeyCode.Right:
                Move(!shift && SelectionLength > 0 ? SelectionStart + SelectionLength : Next(lineIndex), shift);
                break;
            case KeyCode.Up when MultiLine: MoveVertical(lineIndex, -1, shift); break;
            case KeyCode.Down when MultiLine: MoveVertical(lineIndex, 1, shift); break;
            case KeyCode.Home: Move(line.Start, shift, lineIndex); break;
            case KeyCode.End: Move(line.End, shift, lineIndex); break;
            case KeyCode.BackSpace when !IsReadOnly:
                if (SelectionLength == 0) anchor = Previous(lineIndex);
                ReplaceSelection("");
                break;
            case KeyCode.Delete when !IsReadOnly:
                if (SelectionLength == 0) anchor = Next(lineIndex);
                DeleteSelection();
                break;
            case KeyCode.Enter or KeyCode.KP_Enter when MultiLine:
                ReplaceSelection("\n");
                break;
        }
    }

    private void HandleShortcut(KeyCode key, bool shift, bool control)
    {
        switch (key)
        {
            case KeyCode.Left or KeyCode.KP_Left:
                Move(WordStart(forward: false), shift);
                break;
            case KeyCode.Right or KeyCode.KP_Right:
                Move(WordStart(forward: true), shift);
                break;
            case KeyCode.Home or KeyCode.KP_Home:
                Move(0, shift);
                break;
            case KeyCode.End or KeyCode.KP_End:
                Move(text.Length, shift);
                break;
            case KeyCode.A:
                SelectAll();
                break;
            case KeyCode.C or KeyCode.Insert or KeyCode.KP_Insert when control && SelectionLength > 0:
                CopySelection();
                break;
            case KeyCode.X:
                CutSelection();
                break;
            case KeyCode.V:
            case KeyCode.Insert or KeyCode.KP_Insert when shift && !control:
                PasteFromClipboard();
                break;
            case KeyCode.Enter or KeyCode.KP_Enter when MultiLine:
                CommitRequested?.Invoke();
                break;
        }
    }

    private int WordStart(bool forward)
    {
        if (wordStartsText != text)
        {
            wordStarts.Clear();
            bool inWord = false;
            var elements = StringInfo.GetTextElementEnumerator(text);
            while (elements.MoveNext())
            {
                int offset = elements.ElementIndex;
                Rune.TryGetRuneAt(text, offset, out var rune);
                bool isWord = Rune.IsLetterOrDigit(rune) ||
                    Rune.GetUnicodeCategory(rune) == UnicodeCategory.ConnectorPunctuation;
                if (isWord && !inWord) wordStarts.Add(offset);
                inWord = isWord;
            }
            wordStartsText = text;
        }

        int index = wordStarts.BinarySearch(caret);
        if (forward)
        {
            int next = index >= 0 ? index + 1 : ~index;
            return next < wordStarts.Count ? wordStarts[next] : text.Length;
        }
        int previous = (index >= 0 ? index : ~index) - 1;
        return previous >= 0 ? wordStarts[previous] : 0;
    }

    public void TextInput(string value)
    {
        if (IsReadOnly) return;
        value = ValidateText(value);
        ResetBlink();
        if (value.Length != 0) ReplaceSelection(value);
    }

    /// <summary>Inserts clipboard text at the current selection.</summary>
    public void Paste(string value) => TextInput(value);

    private string ValidateText(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (MultiLine)
            value = value.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        if (value.Any(c => (char.IsControl(c) && c != '\t' && !(MultiLine && c == '\n')) || c is '\u2028' or '\u2029'))
            throw new ArgumentException("Text contains an unsupported control character or line separator.", nameof(value));
        return value;
    }

    private void ReplaceSelection(string value)
    {
        if (IsReadOnly) return;
        int start = SelectionStart;
        string updated = text.Remove(start, SelectionLength).Insert(start, value);
        bool changed = updated != text;
        text = updated;
        Move(BoundaryAtOrAfter(start + value.Length), false);
        if (changed) Changed?.Invoke();
    }

    private int BoundaryAtOrAfter(int offset)
    {
        // An edit can join neighboring graphemes. Snap forward using the logical text,
        // so a change can complete before the next realization of the edited line.
        if (offset == 0 || offset == text.Length || text[offset - 1] == '\n' || text[offset] == '\n')
            return offset;
        int start = text.LastIndexOf('\n', offset - 1) + 1;
        int end = text.IndexOf('\n', offset);
        if (end < 0) end = text.Length;
        while (start < offset)
            start += StringInfo.GetNextTextElementLength(text.AsSpan(start, end - start));
        return start;
    }

    private int Previous(int row)
    {
        if (caret == lines[row].Start)
        {
            if (row == 0 || lines[row - 1].EndsWithNewline) return Math.Max(0, caret - 1);
            row--;
        }
        var line = lines[row];
        return line.Start + line.Glyphs.GetSourceOffset(line.Glyphs.GetInsertionIndex(caret - line.Start) - 1);
    }

    private int Next(int row)
    {
        if (caret == lines[row].End)
        {
            if (row == lines.Length - 1 || lines[row].EndsWithNewline) return Math.Min(text.Length, caret + 1);
            row++;
        }
        var line = lines[row];
        return line.Start + line.Glyphs.GetSourceOffset(line.Glyphs.GetInsertionIndex(caret - line.Start) + 1);
    }

    private void Move(int index, bool select, int? row = null)
    {
        pendingScroll = null;
        caret = index;
        if (!select) anchor = caret;
        ResetInteraction();
        caretRow = row;
    }

    private void MoveVertical(int lineIndex, int delta, bool select)
    {
        int targetIndex = lineIndex + delta;
        if (targetIndex < 0 || targetIndex >= lines.Length)
        {
            Move(delta < 0 ? 0 : text.Length, select);
            return;
        }

        var source = lines[lineIndex];
        float x = preferredX ?? (RowOrigin(source) + GetX(source, caret));
        var target = lines[targetIndex];
        Move(target.Start + target.Glyphs.GetSourceOffset(target.Glyphs.HitTest(x - RowOrigin(target))), select, targetIndex);
        preferredX = x;
    }

    private static float GetX(EditorLine line, int offset) =>
        line.Glyphs.GetCaretX(line.Glyphs.GetInsertionIndex(offset - line.Start));

    private void MoveToPoint(PointF position, bool select)
    {
        // Interior margins pick the closest edge of the text viewport. During capture
        // positions outside the editor still extend the selection normally.
        float x = position.X - viewLeft, y = position.Y - viewTop;
        if (position.X >= 0 && position.X < trackWidth) x = Math.Clamp(x, 0, ViewWidth);
        if (position.Y >= 0 && position.Y < trackHeight) y = Math.Clamp(y, 0, ViewHeight);
        int row = LineAtY(y + scrollY - TopInset);
        var line = lines[row];
        int index = line.Glyphs.HitTest(x + scrollX - RowOrigin(line));
        Move(line.Start + line.Glyphs.GetSourceOffset(index), select, row);
    }

    private int LineAtOffset(int offset)
    {
        int low = 0;
        int high = lines.Length - 1;
        while (low < high)
        {
            int middle = low + (high - low) / 2;
            if (offset < lines[middle + 1].Start) high = middle;
            else low = middle + 1;
        }
        return low;
    }

    private int LineAtY(float y)
    {
        int low = 0;
        int high = lines.Length - 1;
        while (low < high)
        {
            int middle = low + (high - low) / 2;
            if (y < lines[middle].Bottom) high = middle;
            else low = middle + 1;
        }
        return low;
    }

    public void Dispose()
    {
        if (disposed) return;
        DiscardLines();
        glyphs.Dispose();
        inheritedFont?.Dispose();
        if (ownsRenderer)
            foreach (var face in renderer.TypefaceCache.Values) face.Dispose();
        disposed = true;
        var listeners = cursorChanged;
        cursorChanged = null;
        if (listeners is not null) ObserveCursors(false);
        horizontalBar.Dispose();
        verticalBar.Dispose();
        cursor.Dispose();
        listeners?.Invoke();
    }
}
