using System.Drawing;
using CrystalCatalystLibrary.net;
using SkiaSharp;

namespace CrystalSkia.net;

public sealed record CrystalMenuEntry(string Label, string? Shortcut = null, bool Enabled = true)
{
    public SKImage? Glyph { get; init; }
    public bool SeparatorBefore { get; init; }
}

/// <summary>Menu styling is a presentation choice; the supplied font and glyphs are borrowed.</summary>
public sealed record CrystalCommandMenuStyle
{
    public float Width { get; init; } = 340;
    public float HeaderHeight { get; init; } = 42;
    public float RowHeight { get; init; } = 31;
    public float Padding { get; init; } = 10;
    public float CornerRadius { get; init; } = 14;
    public float GlyphSize { get; init; } = 18;
    public SKColor Background { get; init; } = new(22, 33, 52, 229);
    public SKColor Border { get; init; } = new(163, 188, 223, 130);
    public SKColor Foreground { get; init; } = new(246, 249, 255);
    public SKColor Disabled { get; init; } = new(165, 177, 196);
    public SKColor Highlight { get; init; } = new(63, 107, 155, 225);
    public SKColor Shortcut { get; init; } = new(147, 197, 253);
}


/// <summary>A keyboard- and pointer-operated command list for a Crystal popup.</summary>
public sealed class CrystalCommandMenu : ICrystalSkia, ICrystalInteractionTarget
{
    private readonly CrystalCommandMenuStyle style;
    private float Width => style.Width;
    private float HeaderHeight => style.HeaderHeight;
    private float RowHeight => style.RowHeight;
    private float Padding => style.Padding;
    private readonly CrystalMenuEntry[] entries;
    private readonly string title;
    private readonly SKFont font;
    private int selected = -1;
    private int pressed = -1;
    private float Height => HeaderHeight + RowHeight * entries.Length + Padding;

    public CrystalCommandMenu(string title, IEnumerable<CrystalMenuEntry> entries, SKFont font)
        : this(title, entries, font, null) { }

    public CrystalCommandMenu(string title, IEnumerable<CrystalMenuEntry> entries, SKFont font, CrystalCommandMenuStyle? style)
    {
        this.style = style ?? new();
        if (!float.IsFinite(Width) || Width <= 0 || !float.IsFinite(RowHeight) || RowHeight <= 0 ||
            !float.IsFinite(HeaderHeight) || HeaderHeight <= 0 || !float.IsFinite(Padding) ||
            Padding < 0 || Padding >= Width / 2 || !float.IsFinite(this.style.CornerRadius) ||
            this.style.CornerRadius < 0 || !float.IsFinite(this.style.GlyphSize) || this.style.GlyphSize < 0)
            throw new ArgumentException("Invalid menu dimensions.", nameof(style));
        ShortcutColor = this.style.Shortcut;
        this.title = title;
        this.entries = entries.ToArray();
        this.font = font;
        Bounds = new RectangleF(0, 0, Width, Height);
    }

    public RectangleF Bounds { get; set; }
    public float PreferredWidth => Width;
    public float PreferredHeight => Height;
    public int SelectedIndex => selected;
    public event Action<int>? Activated;
    public event Action<int>? SelectionChanged;
    public SKColor ShortcutColor { get; set; } = new SKColor(147, 197, 253);

    public RectangleF GetCenteredBounds(RectangleF area)
    {
        float scale = Math.Min(1, Math.Min(
            Math.Max(1, area.Width - 24) / Width,
            Math.Max(1, area.Height - 24) / Height));
        float width = Width * scale;
        float height = Height * scale;
        return new RectangleF(
            area.X + (area.Width - width) / 2,
            area.Y + (area.Height - height) / 2,
            width, height);
    }

    public void SetFocus(bool focused)
    {
        pressed = -1;
        SetSelected(focused ? Array.FindIndex(entries, entry => entry.Enabled) : -1);
    }

    public void CancelPointerCapture() => pressed = -1;

    public void OnIdle(double timeSeconds)
    {
    }

    public void TextInput(string text)
    {
    }

    public void KeyDown(KeyCode key, bool shift, bool control)
    {
        if (control || entries.Length == 0) return;
        if (key is KeyCode.Enter or KeyCode.KP_Enter)
        {
            if (selected >= 0) Activated?.Invoke(selected);
            return;
        }

        int direction = key switch
        {
            KeyCode.Up or KeyCode.KP_Up => -1,
            KeyCode.Down or KeyCode.KP_Down => 1,
            _ => 0
        };
        if (direction == 0 || selected < 0) return;
        int next = selected;
        do
        {
            next = (next + direction + entries.Length) % entries.Length;
        } while (!entries[next].Enabled);

        SetSelected(next);
    }

    private int HitTest(PointF position)
    {
        if (Bounds.Width <= 0 || Bounds.Height <= 0) return -1;
        float x = position.X * Width / Bounds.Width;
        float y = position.Y * Height / Bounds.Height;
        if (x < Padding || x >= Width - Padding || y < HeaderHeight) return -1;
        int index = (int)((y - HeaderHeight) / RowHeight);
        return index < entries.Length && entries[index].Enabled ? index : -1;
    }

    private void SetSelected(int index)
    {
        if (selected == index) return;
        selected = index;
        SelectionChanged?.Invoke(selected);
    }

    public void PointerDown(PointF position, CrystalMouseButton button)
    {
        if (button != CrystalMouseButton.Left) return;
        pressed = HitTest(position);
        if (pressed >= 0) SetSelected(pressed);
    }

    public void PointerMove(PointF position)
    {
        int index = HitTest(position);
        if (index >= 0) SetSelected(index);
    }

    public void PointerUp(PointF position, CrystalMouseButton button)
    {
        if (button != CrystalMouseButton.Left) return;
        int index = pressed;
        pressed = -1;
        if (index >= 0 && HitTest(position) == index) Activated?.Invoke(index);
    }

    public void OnDraw(SKCanvas canvas)
    {
        if (Bounds.Width <= 0 || Bounds.Height <= 0) return;
        canvas.Save();
        canvas.ClipRect(SKRect.Create(Bounds.X, Bounds.Y, Bounds.Width, Bounds.Height));
        canvas.Translate(Bounds.X, Bounds.Y);
        canvas.Scale(Bounds.Width / Width, Bounds.Height / Height);
        using var paint = new SKPaint { IsAntialias = true, Color = new SKColor(0, 0, 0, 70) };
        canvas.DrawRoundRect(new SKRect(2, 4, Width + 2, Height + 4), 15, 15, paint);
        paint.Color = style.Background;
        canvas.DrawRoundRect(new SKRect(0, 0, Width, Height), style.CornerRadius, style.CornerRadius, paint);
        paint.Color = style.Border;
        paint.Style = SKPaintStyle.Stroke;
        canvas.DrawRoundRect(new SKRect(0.5f, 0.5f, Width - 0.5f, Height - 0.5f), style.CornerRadius, style.CornerRadius, paint);
        paint.Style = SKPaintStyle.Fill;
        paint.Color = style.Foreground;
        canvas.DrawText(title, Padding * 2, HeaderHeight / 2 - (font.Metrics.Ascent + font.Metrics.Descent) / 2, font, paint);

        for (int i = 0; i < entries.Length; i++)
        {
            var entry = entries[i];
            float top = HeaderHeight + RowHeight * i;
            if (entry.SeparatorBefore)
            {
                paint.Color = style.Border;
                canvas.DrawLine(Padding, top, Width - Padding, top, paint);
            }
            if (i == selected)
            {
                paint.Color = style.Highlight;
                canvas.DrawRoundRect(new SKRect(Padding, top, Width - Padding, top + RowHeight - 2), 7, 7, paint);
            }

            paint.Color = entry.Enabled ? style.Foreground : style.Disabled;
            float baseline = top + RowHeight / 2 - (font.Metrics.Ascent + font.Metrics.Descent) / 2;
            float textX = Padding * 2;
            if (entry.Glyph is { } glyph)
            {
                float size = Math.Min(style.GlyphSize, RowHeight);
                canvas.DrawImage(glyph, SKRect.Create(textX, top + (RowHeight - size) / 2, size, size));
                textX += size + Padding;
            }
            float shortcutWidth = entry.Shortcut == null ? 0 : font.MeasureText(entry.Shortcut);
            canvas.Save();
            canvas.ClipRect(new SKRect(textX, top, Math.Max(textX, Width - 3 * Padding - shortcutWidth), top + RowHeight));
            canvas.DrawText(entry.Label, textX, baseline, font, paint);
            canvas.Restore();
            if (entry.Shortcut != null)
            {
                paint.Color = entry.Enabled ? ShortcutColor : style.Disabled;
                canvas.DrawText(entry.Shortcut, Width - 2 * Padding - shortcutWidth, baseline, font, paint);
            }
        }

        canvas.Restore();
    }
}