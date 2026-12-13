using System.Drawing;
using CrystalCatalystLibrary.net;
using SkiaSharp;

namespace CrystalSkia.net;

/// <summary>
/// Orientation of a <see cref="CrystalScrollBar"/>.
/// </summary>
public enum ScrollBarOrientation
{
    /// <summary>Vertical scroll bar (scrolls up/down).</summary>
    Vertical,
    /// <summary>Horizontal scroll bar (scrolls left/right).</summary>
    Horizontal
}

/// <summary>
/// Reusable scroll bar control with a normalized offset (0.0–1.0) and color styling.
/// Implements <see cref="ICrystalSkia"/> so it can be drawn and interacted with via <see cref="CrystalInteraction"/>.
/// </summary>
public sealed class CrystalScrollBar : ICrystalSkia, ICrystalCursor, ICrystalInvalidation, ICrystalInteractionTarget, IDisposable
{
    private readonly CrystalCursorSlot cursor = new();

    /// <summary>A borrowed cursor provider. A null or None preference inherits the containing cursor.</summary>
    public ICrystalCursor? Cursor
    {
        get => cursor.Provider;
        set
        {
            if (ReferenceEquals(value, this)) throw new ArgumentException("A control cannot be its own cursor provider.", nameof(value));
            cursor.Provider = value;
        }
    }

    public event Action? CursorChanged { add => cursor.Changed += value; remove => cursor.Changed -= value; }

    public CrystalCursorKind CursorKind => ResolveCursor()?.CursorKind ?? CrystalCursorKind.None;
    public CrystalCursor GetStandardCursor() =>
        (ResolveCursor() ?? throw new NotSupportedException()).GetStandardCursor();
    public (PixData pix, int hot_x, int hot_y) GetCustomCursor() =>
        (ResolveCursor() ?? throw new NotSupportedException()).GetCustomCursor();
    public ICrystalCursor? ResolveCursor() => cursor.Resolve();

    private const float ThumbMinSize = 20f;
    private CrystalScrollBarStyle style = CrystalScrollBarStyle.Default;
    private bool disposed;
    public event Action? RedrawRequested;
    event Action? ICrystalInvalidation.LayoutChanged { add { } remove { } }
    bool ICrystalInteractionTarget.AcceptsInput => !disposed && Visible;

    public CrystalScrollBarStyle Style
    {
        get => style;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            value.Validate();
            if (style == value) return;
            style = value;
            RedrawRequested?.Invoke();
        }
    }

    // A viewport owner can commit input and placement together.
    internal Action<float>? ScrollRequested { get; set; }
    internal bool IsDragging => dragging;

    private void RequestOffset(float value)
    {
        float next = Math.Clamp(value, 0f, 1f);
        if (ScrollRequested is { } request) request(next);
        else Offset = next;
    }

    private bool dragging;
    private float dragStartPosition;
    private float dragStartOffset;

    /// <summary>Overall bounds of the scroll bar track.</summary>
    public RectangleF Bounds { get; set; }

    /// <summary>Orientation of the scroll bar.</summary>
    public ScrollBarOrientation Orientation { get; set; } = ScrollBarOrientation.Vertical;

    /// <summary>
    /// Normalized scroll offset in the range [0.0, 1.0].
    /// 0.0 means scrolled to the start, 1.0 means scrolled to the end.
    /// Readable and writable by the consumer.
    /// </summary>
    public float Offset
    {
        get => scrollOffset;
        set
        {
            var clamped = Math.Clamp(value, 0f, 1f);
            if (scrollOffset != clamped)
            {
                scrollOffset = clamped;
                Changed?.Invoke();
                RedrawRequested?.Invoke();
            }
        }
    }

    /// <summary>
    /// The ratio of visible content to total content (0.0–1.0).
    /// For example, 0.5 means the viewport shows half the content, so the thumb occupies half the track.
    /// A value of 1.0 means no scrolling is needed.
    /// </summary>
    public float ViewportRatio
    {
        get => viewportRatio;
        set
        {
            float next = Math.Clamp(value, 0f, 1f);
            if (viewportRatio == next) return;
            viewportRatio = next;
            if (!Visible)
            {
                scrollOffset = 0f;
                dragging = hovered = false;
            }
            RedrawRequested?.Invoke();
        }
    }

    /// <summary>Whether the scroll bar is visible (hidden when viewportRatio >= 1.0).</summary>
    public bool Visible => viewportRatio < 1f;

    /// <summary>Event raised when the offset changes.</summary>
    public event Action? Changed;

    public Color BackgroundColor { get => style.BackgroundColor; set => Style = style with { BackgroundColor = value }; }
    public Color ThumbColor { get => style.ThumbColor; set => Style = style with { ThumbColor = value }; }
    public Color ThumbHoverColor { get => style.ThumbHoverColor; set => Style = style with { ThumbHoverColor = value }; }

    private float scrollOffset;
    private float viewportRatio;
    private bool hovered;
    internal bool IsHovered => hovered;

    /// <summary>
    /// Creates a new scroll bar.
    /// </summary>
    /// <param name="bounds">Bounds of the scroll bar track area.</param>
    /// <param name="orientation">Vertical or horizontal orientation.</param>
    public CrystalScrollBar(RectangleF bounds, ScrollBarOrientation orientation = ScrollBarOrientation.Vertical)
    {
        Bounds = bounds;
        Orientation = orientation;
    }

    public void SetFocus(bool focused) { }

    public void OnIdle(double timeSeconds) { }

    public void OnDraw(SKCanvas canvas)
    {
        if (disposed || !Visible || Bounds.Width <= 0 || Bounds.Height <= 0) return;
        int saved = canvas.Save();
        try
        {
            canvas.Translate(Bounds.X, Bounds.Y);
            var track = SKRect.Create(Bounds.Width, Bounds.Height);
            canvas.ClipRect(track);
            float start = scrollOffset * (TrackLength - ThumbLength);
            var thumb = Orientation == ScrollBarOrientation.Vertical
                ? SKRect.Create(0, start, Bounds.Width, ThumbLength)
                : SKRect.Create(start, 0, ThumbLength, Bounds.Height);
            if (style.Draw is { } draw)
            {
                draw(canvas, new(track, thumb, Orientation, hovered, dragging));
                return;
            }

            using var paint = new SKPaint { Color = ToSkColor(BackgroundColor), IsAntialias = true };
            canvas.DrawRect(track, paint);
            var color = dragging ? style.ThumbDragColor ?? ThumbHoverColor : hovered ? ThumbHoverColor : ThumbColor;
            paint.Color = ToSkColor(color);
            canvas.DrawRoundRect(thumb, style.ThumbCornerRadius, style.ThumbCornerRadius, paint);
        }
        finally { canvas.RestoreToCount(saved); }
    }

    private float TrackLength => Math.Max(0, Orientation == ScrollBarOrientation.Vertical ? Bounds.Height : Bounds.Width);
    private float ThumbLength => Math.Min(TrackLength, Math.Max(ThumbMinSize, TrackLength * viewportRatio));

    private static SKColor ToSkColor(Color color) => new(color.R, color.G, color.B, color.A);

    public void PointerDown(PointF position, CrystalMouseButton button)
    {
        if (button != CrystalMouseButton.Left || !Visible) return;

        // Position is already local to this scroll bar's bounds (per ICrystal contract).

        // Check if click is on the thumb
        if (IsPointOnThumb(position.X, position.Y))
        {
            dragging = true;
            dragStartPosition = GetPositionAlongTrack(position.X, position.Y);
            dragStartOffset = scrollOffset;
            RedrawRequested?.Invoke();
            return;
        }

        // Click on track: jump to clicked position
        float trackLength = TrackLength;
        float thumbLength = ThumbLength;
        float available = trackLength - thumbLength;

        if (available <= 0) return;
        float clickPosition = GetPositionAlongTrack(position.X, position.Y);
        float newOffset = (clickPosition - thumbLength / 2) / available;
        RequestOffset(newOffset);
    }

    public void PointerMove(PointF position)
    {
        if (dragging)
        {
            float trackLength = TrackLength;
            float thumbLength = ThumbLength;
            float available = trackLength - thumbLength;

            if (available <= 0) return;

            float currentPosition = GetPositionAlongTrack(position.X, position.Y);
            float delta = currentPosition - dragStartPosition;
            float newOffset = dragStartOffset + delta / available;
            RequestOffset(newOffset);
        }
        else UpdatePointerOver(position);
    }

    public void PointerUp(PointF position, CrystalMouseButton button)
    {
        if (button != CrystalMouseButton.Left) return;
        CancelPointerCapture();
        UpdatePointerOver(position);
    }

    public void UpdatePointerOver(PointF? position)
    {
        bool next = Visible && position is { } point && new RectangleF(0, 0, Bounds.Width, Bounds.Height).Contains(point);
        if (next == hovered) return;
        hovered = next;
        Changed?.Invoke();
        RedrawRequested?.Invoke();
    }

    public void CancelPointerCapture()
    {
        if (!dragging) return;
        dragging = false;
        RedrawRequested?.Invoke();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        dragging = hovered = false;
        cursor.Dispose();
    }

    public void KeyDown(KeyCode key, bool shift, bool control) { }
    public void TextInput(string text) { }

    private float GetPositionAlongTrack(float localX, float localY)
    {
        return Orientation == ScrollBarOrientation.Vertical ? localY : localX;
    }

    private bool IsPointOnThumb(float localX, float localY)
    {
        float trackLength = TrackLength;
        float thumbLength = ThumbLength;
        float available = trackLength - thumbLength;
        float thumbStart = scrollOffset * available;

        if (Orientation == ScrollBarOrientation.Vertical)
        {
            return localX >= 0 && localX <= Bounds.Width &&
                   localY >= thumbStart && localY <= thumbStart + thumbLength;
        }
        else
        {
            return localX >= thumbStart && localX <= thumbStart + thumbLength &&
                   localY >= 0 && localY <= Bounds.Height;
        }
    }
}
