using System.Drawing;
using System.Globalization;
using CrystalSkia.net;
using SkiaSharp;

namespace CrystalCatalystLibrary.net;

/// <summary>An unwrapped text editor whose caret and selection use UTF-16 offsets.</summary>
public sealed class CrystalTextEditor : ICrystalSkia, IDisposable
{
    private readonly AnsiSkiaRenderer renderer;
    private readonly bool ownsRenderer;
    private readonly GlyphContext glyphs;
    private SKFont? fontOverride;
    private SKFont? inheritedFont;
    private (string Family, float Size) inheritedSettings;
    private (SKFont Font, IntPtr Face, float Size, float Scale, float Skew, bool Bold,
        SKFontHinting Hinting, SKFontEdging Edging, bool Subpixel, bool LinearMetrics,
        bool Bitmaps, bool AutoHint, bool BaselineSnap) fontSettings;
    private (string Family, CrystalFontFileFallback? Files) fallbackSettings;
    private Func<string, SKTypeface?>? typefaceForGlyph;
    private Action<string, SKPaint>? suggestGlyphPaint;
    private Color textColor = Color.White;

    private string text = "";
    private string? layoutText;
    private Dictionary<string, GlyphLine> realized = new(StringComparer.Ordinal);
    private EditorLine[] lines = [];
    private float left;
    private float right;
    private float height;
    private RectangleF bounds;
    private float scrollX;
    private float scrollY;
    private bool revealCaret = true;
    private bool multiLine;
    private bool disposed;
    private int caret;
    private int anchor;
    private bool dragging;
    private float? preferredX;
    private double? blinkStart;

    private readonly record struct EditorLine(int Start, float Top, GlyphLine Glyphs)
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
            var settings = (renderer.FontFamily, renderer.FontSize);
            if (inheritedFont == null || inheritedSettings != settings)
            {
                var replacement = new SKFont(renderer.GetTypeface(settings.FontFamily), settings.FontSize);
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

    public Color BackgroundColor { get; set; } = Color.Black;
    public Color AccentColor { get; set; } = Color.DodgerBlue;
    public bool IsFocused { get; private set; }
    public bool CaretVisible { get; private set; }
    public int Caret => caret;
    public int SelectionStart => Math.Min(anchor, caret);
    public int SelectionLength => Math.Abs(anchor - caret);
    public string SelectedText => text.Substring(SelectionStart, SelectionLength);
    public event Action? Changed;

    /// <summary>Raised by Ctrl+Enter in multiline mode. The host handles commit and cancellation.</summary>
    public event Action? CommitRequested;

    /// <summary>The host writes selected text to its clipboard. Ctrl+X requires a writer.</summary>
    public Action<string>? WriteClipboardText { get; set; }

    /// <summary>The host requests clipboard text and delivers it through Paste.</summary>
    public Action? RequestClipboardText { get; set; }

    /// <summary>Multiline mode stores LF. Disabling it with line breaks present throws.</summary>
    public bool MultiLine
    {
        get => multiLine;
        set
        {
            if (multiLine == value) return;
            if (!value && text.Contains('\n'))
                throw new InvalidOperationException("Remove the line breaks before switching to single-line mode.");
            multiLine = value;
            ResetInteraction();
        }
    }

    public string Text
    {
        get => text;
        set
        {
            value = ValidateText(value);
            if (text == value) return;
            text = value;
            caret = anchor = text.Length;
            ResetInteraction();
            Changed?.Invoke();
        }
    }

    public void SetFocus(bool focused)
    {
        if (IsFocused == focused) return;
        IsFocused = focused;
        if (!focused) dragging = false;
        ResetInteraction();
    }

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
        if (layoutText == text) return;

        var updated = new Dictionary<string, GlyphLine>(StringComparer.Ordinal);
        var contents = text.Split('\n');
        lines = new EditorLine[contents.Length];
        int start = 0;
        height = left = right = 0;
        for (int i = 0; i < contents.Length; i++)
        {
            string content = contents[i];
            if (!updated.TryGetValue(content, out var line))
            {
                if (!realized.TryGetValue(content, out line)) line = new GlyphLine(content, glyphs);
                updated.Add(content, line);
            }
            lines[i] = new EditorLine(start, height, line);
            height = lines[i].Bottom;
            start += content.Length + 1;
            left = Math.Min(left, line.Left);
            right = Math.Max(right, line.Right);
        }
        realized = updated;
        layoutText = text;
    }

    private float ViewWidth => Math.Max(0, Bounds.Width);
    private float ViewHeight => Math.Max(0, Bounds.Height);
    private float TopInset => MultiLine ? 0 : Math.Max(0, (ViewHeight - height) / 2);

    private void ClampScroll()
    {
        scrollX = Math.Clamp(scrollX, 0, Math.Max(0, right - left + 1 - ViewWidth));
        scrollY = Math.Clamp(scrollY, 0, Math.Max(0, height - ViewHeight));
    }

    private void UpdateViewport()
    {
        EnsureLayout();
        ClampScroll();
        if (!revealCaret || !IsFocused || ViewWidth == 0 || ViewHeight == 0) return;
        revealCaret = false;
        var line = lines[LineAtOffset(caret)];
        float x = GetX(line, caret) - left;
        scrollX = Math.Clamp(scrollX, x + Math.Min(0, 1 - ViewWidth), x);
        // A line taller than the viewport starts at the top of the viewport.
        scrollY = Math.Clamp(scrollY, Math.Min(line.Bottom - ViewHeight, line.Top), line.Top);
        ClampScroll();
    }

    public SizeF ContentSize
    {
        get { EnsureLayout(); return new SizeF(right - left + 1, height); }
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
        scrollX += horizontal;
        scrollY += vertical;
        ClampScroll();
    }

    public void OnDraw(SKCanvas canvas)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        UpdateViewport();
        using var paint = new SKPaint { IsAntialias = true };
        canvas.Save();
        try
        {
            canvas.Translate(Bounds.X, Bounds.Y);
            var area = new SKRect(0, 0, ViewWidth, ViewHeight);
            canvas.ClipRect(area);
            paint.Color = ToSkColor(BackgroundColor);
            canvas.DrawRect(area, paint);
            float origin = -left - scrollX;
            int selectionEnd = SelectionStart + SelectionLength;
            int caretLine = LineAtOffset(caret);
            for (int i = LineAtY(scrollY - TopInset); i < lines.Length; i++)
            {
                var line = lines[i];
                float top = line.Top + TopInset - scrollY;
                if (top >= ViewHeight) break;
                float bottom = top + line.Height;
                if (IsFocused && SelectionLength > 0 && SelectionStart <= line.End && selectionEnd > line.Start)
                {
                    float start = origin + GetX(line, Math.Max(line.Start, SelectionStart));
                    float end = origin + GetX(line, Math.Min(line.End, selectionEnd));
                    if (selectionEnd > line.End) end += Math.Max(1, line.Height / 4);
                    paint.Color = ToSkColor(AccentColor);
                    canvas.DrawRect(new SKRect(start, MultiLine ? top : 0, end, MultiLine ? bottom : ViewHeight), paint);
                }
                line.Glyphs.Draw(canvas, origin, top + line.Glyphs.Ascent);
                if (CaretVisible && i == caretLine)
                {
                    paint.Color = ToSkColor(TextColor);
                    float x = origin + GetX(line, caret);
                    float inset = (MultiLine ? line.Height : ViewHeight) * .125f;
                    canvas.DrawLine(x, (MultiLine ? top : 0) + inset, x, (MultiLine ? bottom : ViewHeight) - inset, paint);
                }
            }
            paint.Style = SKPaintStyle.Stroke;
            paint.Color = ToSkColor(IsFocused ? AccentColor : TextColor);
            canvas.DrawRect(area, paint);
        }
        finally { canvas.Restore(); }
    }

    private static SKColor ToSkColor(Color color) => new(color.R, color.G, color.B, color.A);

    private void ResetInteraction()
    {
        preferredX = null;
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
        if (button != CrystalMouseButton.Left) return;
        Move(IndexAt(position), false);
        dragging = true;
    }

    public void PointerMove(PointF position)
    {
        if (!dragging) return;
        Move(IndexAt(position), true);
        UpdateViewport();
    }

    public void PointerUp(PointF position, CrystalMouseButton button)
    {
        if (button != CrystalMouseButton.Left || !dragging) return;
        Move(IndexAt(position), true);
        dragging = false;
    }

    public void KeyDown(KeyCode key, bool shift, bool control)
    {
        ResetBlink();
        if (control)
        {
            HandleShortcut(key);
            return;
        }
        EnsureLayout();
        int lineIndex = LineAtOffset(caret);
        var line = lines[lineIndex];
        switch (key)
        {
            case KeyCode.Left:
                Move(!shift && SelectionLength > 0 ? SelectionStart : Previous(line), shift);
                break;
            case KeyCode.Right:
                Move(!shift && SelectionLength > 0 ? SelectionStart + SelectionLength : Next(line), shift);
                break;
            case KeyCode.Up when MultiLine: MoveVertical(lineIndex, -1, shift); break;
            case KeyCode.Down when MultiLine: MoveVertical(lineIndex, 1, shift); break;
            case KeyCode.Home: Move(line.Start, shift); break;
            case KeyCode.End: Move(line.End, shift); break;
            case KeyCode.BackSpace:
                if (SelectionLength == 0) anchor = Previous(line);
                ReplaceSelection("");
                break;
            case KeyCode.Delete:
                if (SelectionLength == 0) anchor = Next(line);
                ReplaceSelection("");
                break;
            case KeyCode.Enter or KeyCode.KP_Enter when MultiLine:
                ReplaceSelection("\n");
                break;
        }
    }

    private void HandleShortcut(KeyCode key)
    {
        switch (key)
        {
            case KeyCode.A:
                anchor = 0;
                Move(text.Length, true);
                break;
            case KeyCode.C when SelectionLength > 0:
                WriteClipboardText?.Invoke(SelectedText);
                break;
            case KeyCode.X when SelectionLength > 0 && WriteClipboardText is { } write:
                write(SelectedText);
                ReplaceSelection("");
                break;
            case KeyCode.V:
                RequestClipboardText?.Invoke();
                break;
            case KeyCode.Enter or KeyCode.KP_Enter when MultiLine:
                CommitRequested?.Invoke();
                break;
        }
    }

    public void TextInput(string value)
    {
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
        if (value.Any(c => (char.IsControl(c) && !(MultiLine && c == '\n')) || c is '\u2028' or '\u2029'))
            throw new ArgumentException("Text contains an unsupported control character or line separator.", nameof(value));
        return value;
    }

    private void ReplaceSelection(string value)
    {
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

    private int Previous(EditorLine line) => caret == line.Start
        ? Math.Max(0, caret - 1)
        : line.Start + line.Glyphs.GetSourceOffset(line.Glyphs.GetInsertionIndex(caret - line.Start) - 1);

    private int Next(EditorLine line) => caret == line.End
        ? Math.Min(text.Length, caret + 1)
        : line.Start + line.Glyphs.GetSourceOffset(line.Glyphs.GetInsertionIndex(caret - line.Start) + 1);

    private void Move(int index, bool select)
    {
        caret = index;
        if (!select) anchor = caret;
        ResetInteraction();
    }

    private void MoveVertical(int lineIndex, int delta, bool select)
    {
        int targetIndex = lineIndex + delta;
        if (targetIndex < 0 || targetIndex >= lines.Length)
        {
            Move(delta < 0 ? 0 : text.Length, select);
            return;
        }

        float x = preferredX ?? GetX(lines[lineIndex], caret);
        var target = lines[targetIndex];
        Move(target.Start + target.Glyphs.GetSourceOffset(target.Glyphs.HitTest(x)), select);
        preferredX = x;
    }

    private static float GetX(EditorLine line, int offset) =>
        line.Glyphs.GetCaretX(line.Glyphs.GetInsertionIndex(offset - line.Start));

    private int IndexAt(PointF position)
    {
        UpdateViewport();
        var line = lines[LineAtY(position.Y + scrollY - TopInset)];
        return line.Start + line.Glyphs.GetSourceOffset(line.Glyphs.HitTest(position.X + scrollX + left));
    }

    private int LineAtOffset(int offset)
    {
        int low = 0;
        int high = lines.Length - 1;
        while (low < high)
        {
            int middle = low + (high - low) / 2;
            if (offset <= lines[middle].End) high = middle;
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
    }
}
