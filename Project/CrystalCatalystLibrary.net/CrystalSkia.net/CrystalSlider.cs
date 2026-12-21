using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using SkiaSharp;

namespace CrystalSkia.net;

/// <summary>Bounded presentation or open (extended-value) presentation. All user gestures are bounded.</summary>
public enum CrystalSliderMode { Bounded, Open }

/// <summary>Horizontal increases rightward; vertical increases upward.</summary>
public enum SliderOrientation { Horizontal, Vertical }

public sealed record CrystalSliderStyle
{
    public SKColor Track { get; init; } = new(71, 85, 105);
    public SKColor Accent { get; init; } = new(56, 189, 248);
    public SKColor Extended { get; init; } = new(148, 163, 184);
    public SKColor Focus { get; init; } = new(125, 211, 252);
    public static CrystalSliderStyle Default { get; } = new();
}

/// <summary>A scalar presentation. An optional external getter/setter remains authoritative;
/// Refresh only invalidates the presentation and never writes to that property.</summary>
public sealed class CrystalSlider : ICrystalSkia, ICrystalInteractionTarget, ICrystalInvalidation, IDisposable
{
    private readonly Func<float>? get;
    private readonly Action<float>? set;
    private float local;
    private CrystalSliderMode mode;
    private SliderOrientation orientation;
    private CrystalSliderStyle style = CrystalSliderStyle.Default;
    private bool dragging, focused, disposed;
    public RectangleF Bounds { get; set; }
    public ILayoutParticipant Layout { get; }
    public float Minimum { get; }
    public float Maximum { get; }
    public event Action? RedrawRequested;
    public event Action? LayoutChanged { add { } remove { } }
    /// <summary>Actual observed change following a user gesture; never emitted by Refresh or programmatic assignment.</summary>
    public event Action<float>? UserValueChanged;

    public CrystalSlider(float minimum = 0, float maximum = 1, float value = 0,
        CrystalSliderMode mode = CrystalSliderMode.Bounded)
        : this(null, null, minimum, maximum, mode, value) { }

    public CrystalSlider(Func<float> getter, Action<float> setter, float minimum = 0, float maximum = 1,
        CrystalSliderMode mode = CrystalSliderMode.Open)
        : this(getter ?? throw new ArgumentNullException(nameof(getter)),
            setter ?? throw new ArgumentNullException(nameof(setter)), minimum, maximum, mode, minimum) { }

    private CrystalSlider(Func<float>? getter, Action<float>? setter, float minimum, float maximum,
        CrystalSliderMode mode, float value)
    {
        if (!float.IsFinite(minimum) || !float.IsFinite(maximum) || minimum >= maximum)
            throw new ArgumentOutOfRangeException(nameof(minimum), "Expected finite minimum < maximum.");
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        if (!float.IsFinite(value)) throw new ArgumentOutOfRangeException(nameof(value));
        get = getter; set = setter; Minimum = minimum; Maximum = maximum; this.mode = mode;
        local = mode == CrystalSliderMode.Bounded ? Project(value) : value;
        Layout = new LayoutParticipant((o, s, _) => [new(o, s, "Slider")],
            (p, at) => Bounds = new(at.X, at.Y, p.Size.Width, p.Size.Height));
    }

    public CrystalSliderMode Mode
    {
        get => mode;
        set
        {
            ThrowIfDisposed();
            if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value));
            if (mode == value) return;
            mode = value;
            if (get is null && mode == CrystalSliderMode.Bounded) local = Project(local);
            Refresh();
        }
    }

    /// <summary>Presentation and interaction axis; changing it ends an active drag without changing the value.</summary>
    public SliderOrientation Orientation
    {
        get => orientation;
        set
        {
            ThrowIfDisposed();
            if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value));
            if (orientation == value) return;
            orientation = value;
            CancelPointerCapture();
            Refresh();
        }
    }

    public CrystalSliderStyle Style
    {
        get => style;
        set { ThrowIfDisposed(); style = value ?? throw new ArgumentNullException(nameof(value)); Refresh(); }
    }

    private float Raw => get?.Invoke() ?? local;
    /// <summary>The current presented value (unprojected in Open mode).
    /// Assign only for standalone sliders; for external bindings update the property then Refresh.</summary>
    public float Value
    {
        get { ThrowIfDisposed(); return mode == CrystalSliderMode.Bounded ? Project(Raw) : Raw; }
        set
        {
            ThrowIfDisposed();
            if (get is not null) throw new InvalidOperationException("Update the external property and call Refresh.");
            if (!float.IsFinite(value)) throw new ArgumentOutOfRangeException(nameof(value));
            local = mode == CrystalSliderMode.Bounded ? Project(value) : value;
            Refresh();
        }
    }

    private float Project(float value) => float.IsNaN(value) ? Minimum : Math.Clamp(value, Minimum, Maximum);
    public float DisplayValue => Project(Value);
    public bool Extended => Mode == CrystalSliderMode.Open && (!float.IsFinite(Value) || Value < Minimum || Value > Maximum);
    private double Range => (double)Maximum - Minimum;
    private bool Vertical => orientation == SliderOrientation.Vertical;
    private float TrackExtent => Vertical ? Bounds.Height : Bounds.Width;
    private float CrossExtent => Vertical ? Bounds.Width : Bounds.Height;
    private float Inset => Math.Min(6, TrackExtent / 4);
    private float TrackLength => TrackExtent - 2 * Inset;

    // Track points are in drawing coordinates; pointer positions are local to Bounds.
    private SKPoint TrackPoint(float position) => Vertical
        ? new(Bounds.Left + CrossExtent / 2, Bounds.Bottom - Inset - TrackLength * position)
        : new(Bounds.Left + Inset + TrackLength * position, Bounds.Top + CrossExtent / 2);
    public void Refresh() { ThrowIfDisposed(); RedrawRequested?.Invoke(); }
    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(disposed, this);

    public void OnDraw(SKCanvas canvas)
    {
        ThrowIfDisposed();
        if (Bounds.Width < 4 || Bounds.Height < 4) return;
        float knob = Math.Min(5, CrossExtent / 3);
        float value = Value;
        float position = (float)((Project(value) - (double)Minimum) / Range);
        bool extended = Mode == CrystalSliderMode.Open && (!float.IsFinite(value) || value < Minimum || value > Maximum);
        using var paint = new SKPaint { IsAntialias = true, Color = Style.Track, StrokeWidth = 4, StrokeCap = SKStrokeCap.Round };
        var start = TrackPoint(0);
        var end = TrackPoint(1);
        var thumb = TrackPoint(position);
        canvas.DrawLine(start, end, paint);
        paint.Color = extended ? Style.Extended : Style.Accent;
        canvas.DrawLine(start, thumb, paint);
        canvas.DrawCircle(thumb.X, thumb.Y, knob, paint);
        if (focused)
        {
            paint.Style = SKPaintStyle.Stroke; paint.StrokeWidth = 1; paint.Color = Style.Focus;
            canvas.DrawRect(new SKRect(Bounds.Left, Bounds.Top, Bounds.Right, Bounds.Bottom), paint);
        }
    }

    private void UpdateFromUser(float candidate)
    {
        float before = Raw;
        candidate = Project(candidate);
        if (before.Equals(candidate)) return;
        if (set is null) local = candidate;
        else set(candidate);
        float actual = Raw;
        Refresh();
        if (!before.Equals(actual)) UserValueChanged?.Invoke(actual);
    }

    private void Move(PointF p)
    {
        float along = Vertical ? Bounds.Height - p.Y : p.X;
        if (TrackLength > 0 && float.IsFinite(along))
            UpdateFromUser((float)(Minimum + Range * Math.Clamp((along - Inset) / TrackLength, 0, 1)));
    }

    public void PointerDown(PointF p, CrystalMouseButton button)
    { ThrowIfDisposed(); if (button == CrystalMouseButton.Left) { dragging = true; Move(p); } }
    public void PointerMove(PointF p) { if (!disposed && dragging) Move(p); }
    public void PointerUp(PointF p, CrystalMouseButton button)
    { if (!disposed && dragging && button == CrystalMouseButton.Left) { dragging = false; Move(p); } }
    public void CancelPointerCapture() => dragging = false;
    public void SetFocus(bool value) { if (disposed) return; focused = value; Refresh(); }
    public void KeyDown(KeyCode key, bool shift, bool control)
    {
        ThrowIfDisposed();
        KeyCode decrease = Vertical ? KeyCode.Down : KeyCode.Left;
        KeyCode increase = Vertical ? KeyCode.Up : KeyCode.Right;
        if (key == decrease || key == increase)
            UpdateFromUser((float)Math.Clamp(DisplayValue + (key == decrease ? -.01 : .01) * Range, Minimum, Maximum));
        else if (key == KeyCode.Home) UpdateFromUser(Minimum);
        else if (key == KeyCode.End) UpdateFromUser(Maximum);
    }
    public void TextInput(string text) { }
    public void OnIdle(double timeSeconds) { }
    public void Dispose()
    {
        if (disposed) return;
        disposed = true; dragging = focused = false;
        RedrawRequested = null; UserValueChanged = null;
    }
}
