using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using SkiaSharp;

namespace CrystalSkia.net;

/// <summary>A proportional two-pane composition with a draggable divider.</summary>
public sealed partial class CrystalSplitter : ICrystalSkia, ICrystalInteractionTarget,
    ICrystalInvalidation, ICrystalCursor, IDisposable, ICrystalLayoutScope
{
    /// <summary>A borrowed participant and its optional drawing, input and invalidation capabilities.</summary>
    public sealed record Pane(LayoutChild Child, Action<SKCanvas>? Draw = null, ICrystal? Target = null,
        ICrystalInvalidation? Invalidation = null)
    {
        public Pane(ILayoutParticipant layout, ICrystalSkia element)
            : this(new LayoutChild(layout), element.OnDraw, element) { }
    }

    private readonly CrystalLayoutHost host;
    private readonly LayoutParticipant layout;
    private readonly LayoutParticipant interior;
    private readonly LayoutParticipant dividerLayout;
    private readonly LayoutChild[] panes;
    private readonly DividerTarget divider;
    private CrystalSplitterStyle style = CrystalSplitterStyle.Default;
    private LayoutOrientation orientation;
    private float ratio;
    private bool disposed;
    private Action<SKCanvas, CrystalSplitter>? drawFrame;
    private Action<SKCanvas, CrystalSplitter>? drawDivider;

    public CrystalSplitter(Pane a, Pane b, LayoutOrientation orientation = LayoutOrientation.Horizontal,
        float ratio = .5f)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        ArgumentNullException.ThrowIfNull(a.Child);
        ArgumentNullException.ThrowIfNull(b.Child);
        _ = new SplitLayout(orientation, ratio);
        this.orientation = orientation;
        this.ratio = ratio;
        panes = [a.Child, b.Child];
        if (ReferenceEquals(a.Child.Participant, b.Child.Participant))
            throw new ArgumentException("Each pane must have its own participant.", nameof(b));
        if (a.Target is not null && ReferenceEquals(a.Target, b.Target))
            throw new ArgumentException("Each interactive pane must have its own target.", nameof(b));

        divider = new DividerTarget(this);
        dividerLayout = new LayoutParticipant(
            (owner, offer, _) => [new(owner, offer, "Divider")],
            (plan, origin) => divider.Bounds = new RectangleF(origin.X, origin.Y, plan.Size.Width, plan.Size.Height));
        interior = new LayoutParticipant(SuggestInterior, ArrangeInterior);
        layout = new LayoutParticipant(SuggestOuter, ArrangeOuter);
        host = new CrystalLayoutHost(interior);
        host.Bind(a.Child.Participant, a.Draw, a.Target, a.Invalidation);
        host.Bind(dividerLayout, PaintDivider, divider);
        host.Bind(b.Child.Participant, b.Draw, b.Target, b.Invalidation);
        host.LayoutChanged += InvalidateLayout;
        host.RedrawRequested += RequestRedraw;
        divider.UpdateCursor();
    }

    public CrystalSplitter(CrystalLayoutHost a, CrystalLayoutHost b,
        LayoutOrientation orientation = LayoutOrientation.Horizontal, float ratio = .5f)
        : this(new Pane(a.Layout, a), new Pane(b.Layout, b), orientation, ratio) { }

    CrystalLayoutHost ICrystalLayoutScope.InteractionScope => host;
    public ILayoutParticipant Layout => layout;
    public event Action? LayoutChanged;
    public event Action? RedrawRequested;

    /// <summary>The requested portion of distributable space allocated to pane A.</summary>
    public float Ratio
    {
        get => ratio;
        set
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (!float.IsFinite(value) || value < 0 || value > 1) throw new ArgumentOutOfRangeException(nameof(value));
            if (ratio == value) return;
            ratio = value;
            if (host.Accepted is { } plan)
            {
                // This allocation remains feasible even if bounded probing misses its feasible interval.
                var revised = host.Layout.Suggest(plan.Size, plan.Orientation).FirstOrDefault() ?? plan;
                host.Layout.Arrange(revised, (host.Bounds.X, host.Bounds.Y));
                RequestRedraw();
            }
            else InvalidateLayout();
        }
    }

    public LayoutOrientation Orientation
    {
        get => orientation;
        set
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (value is not (LayoutOrientation.Horizontal or LayoutOrientation.Vertical))
                throw new ArgumentOutOfRangeException(nameof(value));
            if (orientation == value) return;
            orientation = value;
            InvalidateLayout(updateDividerCursor: true);
        }
    }

    /// <summary>The currently arranged split. Its regions are relative to the padded interior.</summary>
    public SplitLayoutProposition? AcceptedSplit =>
        host.Accepted?.Children[0].Proposition is InteriorPlan plan ? plan.Split : null;

    public float? ActualRatio => AcceptedSplit?.ActualRatio;
    /// <summary>Divider bounds in splitter-local coordinates, or empty without a current arrangement.</summary>
    public RectangleF DividerBounds => AcceptedSplit is null ? RectangleF.Empty : divider.Bounds;
    public bool IsDividerHovered => AcceptedSplit is not null && divider.Hovered;
    public bool IsDragging => AcceptedSplit is not null && divider.Dragging;
    public bool IsDividerFocused => AcceptedSplit is not null && divider.Focused;
    public bool AcceptsInput => host.AcceptsInput;
    public bool Enabled { get => host.Enabled; set => host.Enabled = value; }
    public bool Visible { get => host.Visible; set => host.Visible = value; }

    public RectangleF Bounds
    {
        get => host.Accepted is null ? RectangleF.Empty : host.Bounds;
        set => host.Bounds = value;
    }

    public CrystalSplitterStyle Style
    {
        get => style;
        set
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            ArgumentNullException.ThrowIfNull(value);
            value.Validate();
            if (style == value) return;
            bool geometryChanged = style.Padding != value.Padding || style.DividerExtent != value.DividerExtent;
            style = value;
            host.Background = value.Background;
            host.Border = value.Border;
            host.BorderThickness = value.BorderThickness;
            host.CornerRadius = value.CornerRadius;
            if (geometryChanged) InvalidateLayout();
            else RequestRedraw();
        }
    }

    /// <summary>Replaces the frame. Draw in the containing surface coordinate system using Bounds.</summary>
    public Action<SKCanvas, CrystalSplitter>? DrawFrame
    {
        get => drawFrame;
        set
        {
            if (drawFrame == value) return;
            drawFrame = value;
            host.DrawFrame = value is null ? null : (canvas, _) =>
            {
                canvas.ClipRect(Rect(Bounds));
                value(canvas, this);
            };
        }
    }

    /// <summary>Replaces divider drawing. Draw in splitter-local coordinates using DividerBounds.</summary>
    public Action<SKCanvas, CrystalSplitter>? DrawDivider
    {
        get => drawDivider;
        set
        {
            if (drawDivider == value) return;
            drawDivider = value;
            RequestRedraw();
        }
    }

    private ICrystalCursor? horizontalDividerCursor, verticalDividerCursor;

    /// <summary>Borrowed cursor for left–right splits. Null restores the west–east resize default.</summary>
    public ICrystalCursor? HorizontalDividerCursor
    {
        get => horizontalDividerCursor;
        set => SetDividerCursor(ref horizontalDividerCursor, value, Horizontal);
    }

    /// <summary>Borrowed cursor for top–bottom splits. Null restores the north–south resize default.</summary>
    public ICrystalCursor? VerticalDividerCursor
    {
        get => verticalDividerCursor;
        set => SetDividerCursor(ref verticalDividerCursor, value, !Horizontal);
    }

    /// <summary>Borrowed fallback when a child supplies no cursor. Null inherits the containing cursor.</summary>
    public ICrystalCursor? Cursor
    {
        get => host.Cursor;
        set
        {
            ValidateCursor(value);
            host.Cursor = value;
        }
    }

    private void SetDividerCursor(ref ICrystalCursor? field, ICrystalCursor? value, bool activeOrientation)
    {
        ValidateCursor(value);
        if (ReferenceEquals(field, value)) return;
        field = value;
        if (activeOrientation) divider.UpdateCursor();
    }

    private void ValidateCursor(ICrystalCursor? value)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (ReferenceEquals(value, this)) throw new ArgumentException("A control cannot provide its own cursor.", nameof(value));
    }

    public event Action? CursorChanged { add => host.CursorChanged += value; remove => host.CursorChanged -= value; }
    public CrystalCursorKind CursorKind => ResolveCursor()?.CursorKind ?? CrystalCursorKind.None;
    public CrystalCursor GetStandardCursor() =>
        (ResolveCursor() ?? throw new NotSupportedException()).GetStandardCursor();
    public (PixData pix, int hot_x, int hot_y) GetCustomCursor() =>
        (ResolveCursor() ?? throw new NotSupportedException()).GetCustomCursor();
    public ICrystalCursor? ResolveCursor() => AcceptsInput ? host.ResolveCursor() : null;

    public void OnDraw(SKCanvas canvas) => host.OnDraw(canvas);
    public void SetFocus(bool focused) => host.SetFocus(focused);
    public void UpdatePointerOver(PointF? position) => host.UpdatePointerOver(position);
    public void CancelPointerCapture() => host.CancelPointerCapture();
    public void PointerDown(PointF position, CrystalMouseButton button) => host.PointerDown(position, button);
    public void PointerDown(PointF position, CrystalMouseButton button, bool shift, bool control) =>
        host.PointerDown(position, button, shift, control);
    public void PointerMove(PointF position) => host.PointerMove(position);
    public void PointerUp(PointF position, CrystalMouseButton button) => host.PointerUp(position, button);
    public bool HandleTab(bool shift) => host.HandleTab(shift);
    public void KeyDown(KeyCode key, bool shift, bool control) => host.KeyDown(key, shift, control);
    public void KeyUp(KeyCode key) => host.KeyUp(key);
    public void TextInput(string text) => host.TextInput(text);
    public void OnIdle(double timeSeconds) => host.OnIdle(timeSeconds);

    private IEnumerable<LayoutProposition> SuggestOuter(LayoutParticipant owner,
        (float Width, float Height) offer, LayoutOrientation direction)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (host.Layout.Suggest(offer, direction).FirstOrDefault() is { } plan)
            yield return new OuterPlan(owner, plan, ratio);
    }

    private void ArrangeOuter(LayoutProposition candidate, (float X, float Y) origin)
    {
        if (candidate is not OuterPlan plan || !plan.Initial.IsCurrent)
            throw new InvalidOperationException("The splitter proposition has expired. Request a new presentation.");
        var selected = host.Accepted is { } current && current.Size == plan.Size && current.Orientation == plan.Orientation
            ? current
            : plan.Ratio == ratio ? plan.Initial : host.Layout.Suggest(plan.Size, plan.Orientation).FirstOrDefault() ?? plan.Initial;
        host.Layout.Arrange(selected, origin);
    }

    private IEnumerable<LayoutProposition> SuggestInterior(LayoutParticipant owner,
        (float Width, float Height) offer, LayoutOrientation direction)
    {
        var padding = style.Padding;
        var size = (Width: offer.Width - 2 * padding.Width, Height: offer.Height - 2 * padding.Height);
        if (size.Width < 0 || size.Height < 0) yield break;
        var strategy = new SplitLayout(orientation, ratio, style.DividerExtent);
        if (strategy.Compose(owner, panes, size, LayoutOrientation.Either).FirstOrDefault()
            is not SplitLayoutProposition split) yield break;

        var bar = split.Divider;
        var dividerPlan = dividerLayout.Suggest((bar.Width, bar.Height)).First();
        var first = split.Children[0];
        var second = split.Children[1];
        yield return new InteriorPlan(owner, offer, direction, split,
            new(first.Proposition, (first.Offset.X + padding.Width, first.Offset.Y + padding.Height)),
            new(dividerPlan, (bar.X + padding.Width, bar.Y + padding.Height)),
            new(second.Proposition, (second.Offset.X + padding.Width, second.Offset.Y + padding.Height)));
    }

    private static void ArrangeInterior(LayoutProposition plan, (float X, float Y) origin)
    {
        foreach (var slot in plan.Children)
            new LayoutPlacement(slot.Proposition, (origin.X + slot.Offset.X, origin.Y + slot.Offset.Y)).Arrange();
    }

    private void InvalidateLayout() => InvalidateLayout(updateDividerCursor: false);

    private void InvalidateLayout(bool updateDividerCursor)
    {
        layout.Invalidate();
        interior.Invalidate();
        if (updateDividerCursor) divider.UpdateCursor();
        host.RefreshInteraction();
        LayoutChanged?.Invoke();
    }

    private void RequestRedraw() => RedrawRequested?.Invoke();
    private bool Horizontal => orientation == LayoutOrientation.Horizontal;
    private float Along(PointF point) => Horizontal ? point.X : point.Y;

    private void DragTo(float pointer, float grab)
    {
        if (AcceptedSplit is not { } split) return;
        float extent = Horizontal ? split.Size.Width : split.Size.Height;
        float start = Horizontal ? style.Padding.Width : style.Padding.Height;
        float distributable = extent - style.DividerExtent;
        if (distributable > 0) Ratio = Math.Clamp((pointer - grab - start) / distributable, 0, 1);
    }

    private void PaintDivider(SKCanvas canvas)
    {
        if (DividerBounds.IsEmpty) return;
        var bounds = Rect(DividerBounds);
        canvas.ClipRect(bounds);
        if (drawDivider is { } draw) draw(canvas, this);
        else
        {
            var color = IsDragging || IsDividerFocused ? style.ActiveDivider
                : IsDividerHovered ? style.HoverDivider : style.Divider;
            if (color.Alpha != 0)
            {
                using var paint = new SKPaint { Color = color };
                canvas.DrawRect(bounds, paint);
            }
        }
    }

    private static SKRect Rect(RectangleF bounds) => new(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        layout.Invalidate();
        host.LayoutChanged -= InvalidateLayout;
        host.RedrawRequested -= RequestRedraw;
        horizontalDividerCursor = verticalDividerCursor = null;
        host.Dispose();
        divider.DisposeCursor();
        LayoutChanged?.Invoke();
    }

    private sealed class OuterPlan(ILayoutParticipant owner, LayoutProposition initial, float ratio)
        : LayoutProposition(owner, initial.Size, "Splitter", initial.Orientation)
    {
        public LayoutProposition Initial { get; } = initial;
        public float Ratio { get; } = ratio;
    }

    private sealed class InteriorPlan(ILayoutParticipant owner, (float Width, float Height) size,
        LayoutOrientation direction, SplitLayoutProposition split, LayoutSlot a, LayoutSlot divider, LayoutSlot b)
        : LayoutProposition(owner, size, "Splitter interior", direction, [a, divider, b])
    {
        public SplitLayoutProposition Split { get; } = split;
    }

    private sealed class DividerTarget(CrystalSplitter owner) : ICrystalInteractionTarget, ICrystalCursor
    {
        private const double DragInterval = 1.0 / 60;
        private readonly CrystalCursorSlot cursor = new();
        private readonly StandardCrystalCursor horizontalDefault = new(CrystalCursor.WEResize);
        private readonly StandardCrystalCursor verticalDefault = new(CrystalCursor.NSResize);
        private float? grab;
        private float? pendingPointer;
        private double? lastDragUpdate;
        public bool Hovered { get; private set; }
        public bool Focused { get; private set; }
        public bool Dragging => grab.HasValue;
        public RectangleF Bounds { get; set; }
        public bool RetainCaptureWhenBoundsChange => true;
        public CrystalCursorKind CursorKind => ResolveCursor()?.CursorKind ?? CrystalCursorKind.None;
        public ICrystalCursor? ResolveCursor() => cursor.Resolve();
        public event Action? CursorChanged { add => cursor.Changed += value; remove => cursor.Changed -= value; }
        public void UpdateCursor() => cursor.Provider = owner.Horizontal
            ? owner.HorizontalDividerCursor ?? horizontalDefault
            : owner.VerticalDividerCursor ?? verticalDefault;
        public void DisposeCursor() => cursor.Dispose();

        public void SetFocus(bool focused)
        {
            if (Focused == focused) return;
            Focused = focused;
            owner.RequestRedraw();
        }

        public void UpdatePointerOver(PointF? position)
        {
            if (Hovered == position.HasValue) return;
            Hovered = position.HasValue;
            owner.RequestRedraw();
        }

        public void PointerDown(PointF position, CrystalMouseButton button)
        {
            if (button != CrystalMouseButton.Left) return;
            grab = owner.Along(position);
            owner.RequestRedraw();
        }

        public void PointerMove(PointF position)
        {
            // The divider may move before the next sample is applied. Retain splitter-local coordinates.
            if (Dragging) pendingPointer = owner.Along(position) + owner.Along(Bounds.Location);
        }

        public void PointerUp(PointF position, CrystalMouseButton button)
        {
            if (button != CrystalMouseButton.Left) return;
            PointerMove(position);
            ApplyPendingMove();
            CancelPointerCapture();
        }

        public void CancelPointerCapture()
        {
            if (grab is null) return;
            grab = null;
            pendingPointer = null;
            lastDragUpdate = null;
            owner.RequestRedraw();
        }

        public void OnIdle(double timeSeconds)
        {
            if (pendingPointer is null) return;
            if (lastDragUpdate is double last && timeSeconds >= last && timeSeconds - last < DragInterval) return;
            lastDragUpdate = timeSeconds;
            ApplyPendingMove();
        }

        private void ApplyPendingMove()
        {
            if (grab is not float offset || pendingPointer is not float pointer) return;
            pendingPointer = null;
            owner.DragTo(pointer, offset);
        }

        public void KeyDown(KeyCode key, bool shift, bool control) => owner.AdjustFromKeyboard(key, shift, control);
        public void TextInput(string text) { }
    }
}
