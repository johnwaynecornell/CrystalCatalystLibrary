using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using SkiaSharp;

namespace CrystalSkia.net;

[Flags]
public enum ButtonPresentation
{
    None = 0,
    Text = 1,
    Image = 2,
    ImageAndText = 4,
    All = Text | Image | ImageAndText
}

/// <summary>An interaction target with borrowed, independently arranged visual content.</summary>
public sealed class CrystalButton : ICrystalSkia, ICrystalInteractionTarget, IDisposable, ICrystalInvalidation, ICrystalCursor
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

    private readonly LayoutParticipant participant;
    private LayoutGroup? combined;
    private LayoutProposition? accepted;
    private RectangleF bounds;
    private ButtonPresentation permitted = ButtonPresentation.All;
    private LayoutOrientation contentOrientation = LayoutOrientation.Either;
    private CrystalButtonStyle style = CrystalButtonStyle.Default;
    private SizeF padding => style.Padding;
    private float gap => style.ContentSpacing;
    private Action<SKCanvas, CrystalButton>? drawFrame;
    private bool enabled = true;
    private bool pointerDown;
    private bool hovered;
    private KeyCode? keyDown;
    private bool disposed;

    public CrystalButton(CrystalText? text = null, CrystalImage? image = null)
    {
        Text = text;
        Image = image;
        participant = new LayoutParticipant(Suggest, Arrange);
        if (Text is not null) Text.LayoutChanged += ContentChanged;
        if (Image is not null)
        {
            Image.LayoutChanged += ContentChanged;
            Image.RedrawRequested += RequestRedraw;
        }
    }

    public CrystalText? Text { get; }
    public CrystalImage? Image { get; }
    public ILayoutParticipant Layout => participant;
    public LayoutProposition? Accepted => accepted;
    public ButtonPresentation CurrentPresentation { get; private set; }
    public bool IsFocused { get; private set; }
    public bool IsHovered => Enabled && hovered;
    public bool IsPressed => Enabled && ((pointerDown && hovered) || keyDown.HasValue);
    public event Action<CrystalButton>? Activated;

    /// <summary>Raised when configuration or content invalidates a saved layout.</summary>
    public event Action? LayoutChanged;

    /// <summary>Raised for presentation changes that preserve the arranged geometry.</summary>
    public event Action? RedrawRequested;

    /// <summary>Requests repaint after application state used by a drawing delegate changes.</summary>
    public void RequestRedraw() => RedrawRequested?.Invoke();

    public CrystalButtonStyle Style
    {
        get => style;
        set
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            ArgumentNullException.ThrowIfNull(value);
            if (style == value) return;
            value.Validate();
            bool spacingChanged = gap != value.ContentSpacing;
            bool geometryChanged = padding != value.Padding || spacingChanged;
            style = value;
            if (spacingChanged) combined = null;
            // Applying a text override raises the existing content invalidation.
            if (Text?.ApplyFontAppearance(value.Font) == true) return;
            if (geometryChanged) ContentChanged();
            else RequestRedraw();
        }
    }

    public SKColor Background { get => style.Background; set => Style = style with { Background = value }; }
    public SKColor HoverBackground { get => style.HoverBackground; set => Style = style with { HoverBackground = value }; }
    public SKColor PressedBackground { get => style.PressedBackground; set => Style = style with { PressedBackground = value }; }
    public SKColor DisabledBackground { get => style.DisabledBackground; set => Style = style with { DisabledBackground = value }; }
    public SKColor Border { get => style.Border; set => Style = style with { Border = value }; }
    public SKColor FocusBorder { get => style.FocusBorder; set => Style = style with { FocusBorder = value }; }
    public float CornerRadius { get => style.CornerRadius; set => Style = style with { CornerRadius = value }; }
    public float BorderThickness { get => style.BorderThickness; set => Style = style with { BorderThickness = value }; }
    public float FocusBorderThickness { get => style.FocusBorderThickness; set => Style = style with { FocusBorderThickness = value }; }

    /// <summary>Replaces the default frame. Draw in the coordinate system of Bounds.</summary>
    public Action<SKCanvas, CrystalButton>? DrawFrame
    {
        get => drawFrame;
        set
        {
            if (drawFrame == value) return;
            drawFrame = value;
            RequestRedraw();
        }
    }

    public bool Enabled
    {
        get => enabled;
        set
        {
            if (enabled == value) return;
            enabled = value;
            if (!value) { hovered = false; ResetPress(); }
            RequestRedraw();
        }
    }

    bool ICrystalInteractionTarget.AcceptsInput => Enabled && !disposed;

    public RectangleF Bounds
    {
        get => bounds;
        set
        {
            if (bounds == value) return;
            if (accepted is { } plan && bounds.Size == value.Size)
                Layout.Arrange(plan, (value.X, value.Y));
            else
            {
                accepted = null;
                CurrentPresentation = ButtonPresentation.None;
                bounds = value;
                ResetPress();
            }
        }
    }

    /// <summary>Allowed content modes, independent of the selected arrangement.</summary>
    public ButtonPresentation PermittedPresentations
    {
        get => permitted;
        set
        {
            if ((value & ~ButtonPresentation.All) != 0) throw new ArgumentOutOfRangeException(nameof(value));
            if (permitted == value) return;
            permitted = value;
            ContentChanged();
        }
    }

    /// <summary>Orientation constraint for combined content, independent of its parent layout.</summary>
    public LayoutOrientation ContentOrientation
    {
        get => contentOrientation;
        set
        {
            if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value));
            if (contentOrientation == value) return;
            contentOrientation = value;
            ContentChanged();
        }
    }

    /// <summary>Horizontal and vertical padding on each side, including room for the frame.</summary>
    public SizeF Padding { get => padding; set => Style = style with { Padding = value }; }

    public float ContentSpacing { get => gap; set => Style = style with { ContentSpacing = value }; }

    private IEnumerable<LayoutProposition> Suggest(LayoutParticipant owner, (float Width, float Height) offer,
        LayoutOrientation orientation)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        Text?.Synchronize();
        var inner = (Width: offer.Width - 2 * padding.Width, Height: offer.Height - 2 * padding.Height);
        if (inner.Width < 0 || inner.Height < 0) yield break;

        if (permitted.HasFlag(ButtonPresentation.ImageAndText) && Text is not null && Image is not null &&
            (orientation == LayoutOrientation.Either || contentOrientation == LayoutOrientation.Either || orientation == contentOrientation))
        {
            combined ??= new LayoutGroup(new StripLayout(gap),
            [
                new LayoutChild(Image.Layout, CrossAlignment: LayoutAlignment.Center),
                new LayoutChild(Text.Layout, CrossAlignment: LayoutAlignment.Center)
            ]);
            var direction = contentOrientation == LayoutOrientation.Either ? orientation : contentOrientation;
            var options = combined.Suggest(inner, direction).ToArray();
            foreach (var child in options)
                if (Wrap(child, ButtonPresentation.ImageAndText) is { } plan) yield return plan;

            foreach (var axis in new[] { LayoutOrientation.Horizontal, LayoutOrientation.Vertical })
            {
                if (direction != LayoutOrientation.Either && direction != axis) continue;
                var fitted = FitCombined(combined, Image.Layout, Text.Layout, inner, axis);
                if (fitted is not null && !options.Any(option => SameContent(option, fitted)) &&
                    Wrap(fitted, ButtonPresentation.ImageAndText) is { } plan)
                    yield return plan;
            }
        }

        if (permitted.HasFlag(ButtonPresentation.Text) && Text is not null)
            foreach (var child in Text.Layout.Suggest(inner))
                if (Wrap(child, ButtonPresentation.Text) is { } plan) yield return plan;

        if (permitted.HasFlag(ButtonPresentation.Image) && Image is not null)
            foreach (var child in Image.Layout.Suggest(inner))
                if (Wrap(child, ButtonPresentation.Image) is { } plan) yield return plan;

        LayoutProposition? Wrap(LayoutProposition child, ButtonPresentation mode)
        {
            var size = (Width: (padding.Width + child.Size.Width) + padding.Width,
                Height: (padding.Height + child.Size.Height) + padding.Height);
            return size.Width <= offer.Width && size.Height <= offer.Height
                ? new LayoutProposition(owner, size, mode.ToString(), child.Orientation,
                    [new LayoutSlot(child, (padding.Width, padding.Height))])
                : null;
        }
    }

    // A bounded balanced alternative supplements the regular strip's preferred and
    // compact choices. Keep the actual leaf plans as slots of the same group.
    private LayoutProposition? FitCombined(LayoutGroup group, ILayoutParticipant image, ILayoutParticipant text,
        (float Width, float Height) offer, LayoutOrientation axis)
    {
        bool horizontal = axis == LayoutOrientation.Horizontal;
        var (main, cross) = Axes(offer.Width, offer.Height);
        if (main <= gap) return null;

        float half = (main - gap) / 2;
        var first = Largest(image, half);
        if (first is null) return null;
        var firstSize = Axes(first.Size.Width, first.Size.Height);
        var second = Largest(text, main - gap - firstSize.Main);
        if (second is null) return null;
        var secondSize = Axes(second.Size.Width, second.Size.Height);

        float next = firstSize.Main + gap;
        float crossExtent = Math.Max(firstSize.Cross, secondSize.Cross);
        var size = Axes(next + secondSize.Main, crossExtent);
        if (size.Main > offer.Width || size.Cross > offer.Height) return null;
        return new LayoutProposition(group, size, "Balanced fitted content", axis,
        [
            new LayoutSlot(first, Axes(0, (crossExtent - firstSize.Cross) / 2)),
            new LayoutSlot(second, Axes(next, (crossExtent - secondSize.Cross) / 2))
        ]);

        (float Main, float Cross) Axes(float a, float b) => horizontal ? (a, b) : (b, a);
        LayoutProposition? Largest(ILayoutParticipant participant, float extent) =>
            participant.Suggest(Axes(Math.Max(0, extent), cross)).MaxBy(plan => plan.Area);
    }

    private static bool SameContent(LayoutProposition first, LayoutProposition second) =>
        first.Orientation == second.Orientation && first.Size == second.Size &&
        first.Children.Zip(second.Children).All(pair => pair.First.Offset == pair.Second.Offset &&
            pair.First.Proposition.Size == pair.Second.Proposition.Size);

    private void Arrange(LayoutProposition plan, (float X, float Y) origin)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (plan.Children.Count != 1) throw new ArgumentException("A button plan must contain its content.", nameof(plan));
        var slot = plan.Children[0];
        var child = slot.Proposition;
        ButtonPresentation mode = ReferenceEquals(child.Participant, Text?.Layout) ? ButtonPresentation.Text
            : ReferenceEquals(child.Participant, Image?.Layout) ? ButtonPresentation.Image
            : ReferenceEquals(child.Participant, combined) ? ButtonPresentation.ImageAndText
            : throw new ArgumentException("The plan does not contain this button's content.", nameof(plan));
        if (mode != ButtonPresentation.Image) Text?.Synchronize();
        new LayoutPlacement(child, (origin.X + slot.Offset.X, origin.Y + slot.Offset.Y)).Arrange();

        var next = new RectangleF(origin.X, origin.Y, plan.Size.Width, plan.Size.Height);
        if (bounds != next) ResetPress();
        bounds = next;
        accepted = plan;
        CurrentPresentation = mode;
    }

    public void OnDraw(SKCanvas canvas)
    {
        if (disposed || bounds.IsEmpty) return;
        if (CurrentPresentation is ButtonPresentation.Text or ButtonPresentation.ImageAndText) Text?.Synchronize();
        if (bounds.IsEmpty) return;
        if (DrawFrame is { } drawFrame)
        {
            int saved = canvas.Save();
            try { drawFrame(canvas, this); }
            finally { canvas.RestoreToCount(saved); }
        }
        else DrawDefaultFrame(canvas);

        if (CurrentPresentation is ButtonPresentation.Text or ButtonPresentation.ImageAndText) Text?.Draw(canvas);
        if (CurrentPresentation is ButtonPresentation.Image or ButtonPresentation.ImageAndText) Image?.Draw(canvas);
    }

    private void DrawDefaultFrame(SKCanvas canvas)
    {
        var rect = new SKRect(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
        float radius = Math.Min(CornerRadius, Math.Min(rect.Width, rect.Height) / 2);
        using var paint = new SKPaint
        {
            IsAntialias = true,
            Color = !Enabled ? DisabledBackground : IsPressed ? PressedBackground : IsHovered ? HoverBackground : Background
        };
        canvas.DrawRoundRect(rect, radius, radius, paint);
        bool focused = IsFocused && Enabled;
        float stroke = Math.Min(focused ? FocusBorderThickness : BorderThickness, Math.Min(rect.Width, rect.Height));
        if (stroke <= 0) return;
        float inset = Math.Max(1, stroke / 2);
        rect.Inflate(-inset, -inset);
        if (rect.IsEmpty) return;

        paint.Style = SKPaintStyle.Stroke;
        paint.StrokeWidth = stroke;
        paint.Color = focused ? FocusBorder : Border;
        radius = Math.Max(0, radius - inset);
        canvas.DrawRoundRect(rect, radius, radius, paint);
    }

    public void SetFocus(bool focused)
    {
        IsFocused = focused;
        if (!focused) ResetPress();
    }

    public void SetPointerOver(bool over) => hovered = over;
    public void CancelPointerCapture() => pointerDown = false;

    public void PointerDown(PointF position, CrystalMouseButton button)
    {
        if (disposed || !Enabled || button != CrystalMouseButton.Left) return;
        hovered = Contains(position);
        pointerDown = hovered;
    }

    public void PointerMove(PointF position) => hovered = Enabled && Contains(position);

    public void PointerUp(PointF position, CrystalMouseButton button)
    {
        if (button != CrystalMouseButton.Left) return;
        bool activate = !disposed && Enabled && pointerDown && Contains(position);
        pointerDown = false;
        if (activate) Activated?.Invoke(this);
    }

    public void KeyDown(KeyCode key, bool shift, bool control)
    {
        if (key == KeyCode.Escape) { ResetPress(); return; }
        if (!disposed && Enabled && IsFocused && !control && !shift &&
            key is KeyCode.Space or KeyCode.Enter or KeyCode.KP_Enter)
            keyDown ??= key;
    }

    public void KeyUp(KeyCode key)
    {
        if (keyDown != key) return;
        keyDown = null;
        if (!disposed && Enabled && IsFocused) Activated?.Invoke(this);
    }

    public void OnIdle(double timeSeconds) { }
    public void TextInput(string text) { }

    private bool Contains(PointF point) => new RectangleF(0, 0, bounds.Width, bounds.Height).Contains(point);
    private void ResetPress() { pointerDown = false; keyDown = null; }

    private void ContentChanged()
    {
        participant.Invalidate();
        accepted = null;
        CurrentPresentation = ButtonPresentation.None;
        bounds = RectangleF.Empty;
        hovered = false;
        ResetPress();
        LayoutChanged?.Invoke();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        cursor.Dispose();
        if (Text is not null) Text.LayoutChanged -= ContentChanged;
        if (Image is not null)
        {
            Image.LayoutChanged -= ContentChanged;
            Image.RedrawRequested -= RequestRedraw;
        }
        ContentChanged();
    }
}
