using System.Drawing;
using CrystalCatalystLibrary.net;
using SkiaSharp;

namespace CrystalSkia.net;

/// <summary>
/// Describes how a popup was closed.
/// </summary>
public enum PopupResultType
{
    /// <summary>The popup was accepted (OK/Enter).</summary>
    Accepted,

    /// <summary>The popup was cancelled (Cancel button or Escape).</summary>
    Cancelled,

    /// <summary>The popup was closed without explicit acceptance (e.g., external close).</summary>
    Closed
}

/// <summary>
/// Result returned when a popup closes.
/// </summary>
public sealed class PopupResult
{
    /// <summary>How the popup was closed.</summary>
    public PopupResultType Type { get; }

    /// <summary>The result text from the popup content (may be empty for Accepted).</summary>
    public string? ResultText { get; }

    /// <summary>The selected index from the popup content, or -1 if not applicable.</summary>
    public int SelectedIndex { get; }

    public PopupResult(PopupResultType type, string? resultText = null, int selectedIndex = -1)
    {
        Type = type;
        ResultText = resultText;
        SelectedIndex = selectedIndex;
    }
}

/// <summary>
/// Generic popup host that displays compatible Crystal interactive content as an in-window modal overlay.
/// 
/// The popup owns its lifecycle, routes localized pointer and keyboard input, coordinates focus,
/// and provides acceptance, cancellation, and closure behavior.
/// 
/// Use <see cref="Show"/> to display the popup, then read <see cref="Result"/> after <see cref="IsVisible"/>
/// becomes false.
/// </summary>
public sealed class CrystalPopupHost : ICrystalSkia, ICrystalInteractionTarget, ICrystalContextTarget
{
    private ICrystalSkia? content;
    private bool visible;
    private PopupResult? result;
    private readonly CrystalInteraction input = new();
    private RectangleF windowBounds;

    // Styling
    public Color BackdropColor { get; set; } = Color.FromArgb(0, 0, 0, 120);
    public Color BorderColor { get; set; } = Color.FromArgb(71, 85, 105);

    /// <summary>Whether the popup is currently visible.</summary>
    public bool IsVisible => visible;

    /// <summary>The result after the popup closes. Null while visible.</summary>
    public PopupResult? Result => result;

    /// <summary>Event raised when the popup closes.</summary>
    public event Action<PopupResult>? Closed;

    /// <summary>
    /// Shows the popup with the given content, centered within the provided window bounds.
    /// </summary>
    /// <param name="content">The interactive content to display.</param>
    /// <param name="windowBounds">The parent window bounds for centering.</param>
    public void Show(ICrystalSkia content, RectangleF windowBounds)
    {
        ArgumentNullException.ThrowIfNull(content);
        DetachContent();
        this.content = content;
        visible = true;
        result = null;
        this.windowBounds = windowBounds;

        // Center the popup within the window
        float popupWidth = Math.Min(content.Bounds.Width, windowBounds.Width * 0.7f);
        float popupHeight = content.Bounds.Height;
        float x = windowBounds.X + (windowBounds.Width - popupWidth) / 2;
        float y = windowBounds.Y + (windowBounds.Height - popupHeight) / 2;

        // Clamp to window bounds
        x = Math.Max(windowBounds.X, Math.Min(x, windowBounds.X + windowBounds.Width - popupWidth));
        y = Math.Max(windowBounds.Y, Math.Min(y, windowBounds.Y + windowBounds.Height - popupHeight));

        var popupBounds = new RectangleF(x, y, popupWidth, popupHeight);
        Bounds = popupBounds;

        // Set content bounds so it draws at the popup position
        content.Bounds = popupBounds;

        // Give focus to the content
        input.Add(content);
        input.SetFocus(content);
    }

    /// <summary>Positions visible content within a resized window.</summary>
    public void SetLayout(RectangleF windowBounds, RectangleF contentBounds)
    {
        this.windowBounds = windowBounds;
        Bounds = contentBounds;
        if (content != null) content.Bounds = contentBounds;
        input.Refresh();
    }

    /// <summary>
    /// Closes the popup with an accepted result.
    /// </summary>
    /// <param name="resultText">The result text (from a selection control, for example).</param>
    /// <param name="selectedIndex">The selected index.</param>
    public void Accept(string? resultText = null, int selectedIndex = -1)
    {
        Finish(new PopupResult(PopupResultType.Accepted, resultText, selectedIndex));
    }

    /// <summary>Closes the popup with a cancelled result.</summary>
    public void Cancel() => Finish(new PopupResult(PopupResultType.Cancelled));

    /// <summary>Closes the popup without accepting or cancelling.</summary>
    public void Close() => Finish(new PopupResult(PopupResultType.Closed));

    private void Finish(PopupResult outcome)
    {
        if (!visible) return;
        visible = false;
        Bounds = RectangleF.Empty;
        result = outcome;
        DetachContent();
        Closed?.Invoke(outcome);
    }

    private void DetachContent()
    {
        input.PointerLeave();
        if (content is { } child)
        {
            content = null;
            input.Remove(child);
        }
    }

    public RectangleF Bounds { get; set; }

    bool ICrystalInteractionTarget.AcceptsInput => visible;

    public void SetFocus(bool focused)
    {
        if (!focused)
        {
            input.CancelCapture();
            input.PointerLeave();
        }
        input.SetFocus(focused && visible ? content : null);
    }

    /// <summary>Reconciles the content after its geometry or input eligibility changes.</summary>
    public void RefreshInteraction() => input.Refresh();

    /// <summary>Clears content hover when a manual dispatcher leaves the containing surface.</summary>
    public void PointerLeave() => input.PointerLeave();

    public void OnIdle(double timeSeconds)
    {
        content?.OnIdle(timeSeconds);
    }

    public void OnDraw(SKCanvas canvas)
    {
        if (!visible || content == null) return;

        using var backdropPaint = new SKPaint { Color = ToSkColor(BackdropColor), IsAntialias = true };
        using var borderPaint = new SKPaint { Color = ToSkColor(BorderColor), Style = SKPaintStyle.Stroke, StrokeWidth = 2, IsAntialias = true };

        // Draw backdrop (full window) — the caller should clip to window bounds
        canvas.DrawRect(new SKRect(windowBounds.Left, windowBounds.Top, windowBounds.Right, windowBounds.Bottom), backdropPaint);

        // Draw content border
        using var borderRect = new SKRoundRect(
            new SKRect(Bounds.X, Bounds.Y, Bounds.X + Bounds.Width, Bounds.Y + Bounds.Height),
            8f, 8f);
        canvas.DrawRoundRect(borderRect, borderPaint);

        // Draw content — bounds already positioned, no translate needed
        content.OnDraw(canvas);
    }

    private static SKColor ToSkColor(Color color) => new(color.R, color.G, color.B, color.A);

    /// <summary>Dispatches a window-coordinate press for hosts that route the modal manually.</summary>
    public CrystalContextRequest? GetContextRequest(PointF? position) => ResolveContext(position, null).Request;

    public CrystalContextResolution ResolveContext(PointF? position, CrystalContextFallback? fallback)
    {
        if (!visible || content is not { } child ||
            (position is { } p && !ContainsLocal(p))) return default;
        PointF? point = position is { } local ? ToContainingSurface(local) : null;
        var resolution = CrystalContextRequest.From(child, point, fallback);
        if (resolution.Request is not { } request || resolution.Declined) return resolution;
        // Child bounds are expressed in the containing surface, not popup-local coordinates.
        var original = child.Bounds;
        return new(request with
        {
            IsCurrent = () => visible && ReferenceEquals(content, child) && child.Bounds == original && request.Current,
            Focus = () => { input.SetFocus(child); request.Focus?.Invoke(); }
        });
    }

    public void PointerDown(PointF position, CrystalMouseButton button) =>
        ((ICrystal)this).PointerDown(ToHostLocal(position), button);
    public void PointerDown(PointF position, CrystalMouseButton button, bool shift, bool control) =>
        ((ICrystal)this).PointerDown(ToHostLocal(position), button, shift, control);

    /// <summary>Dispatches a window-coordinate move for hosts that route the modal manually.</summary>
    public void PointerMove(PointF position) => ((ICrystal)this).PointerMove(ToHostLocal(position));

    /// <summary>Dispatches a window-coordinate release for hosts that route the modal manually.</summary>
    public void PointerUp(PointF position, CrystalMouseButton button) =>
        ((ICrystal)this).PointerUp(ToHostLocal(position), button);

    void ICrystal.PointerDown(PointF position, CrystalMouseButton button) =>
        ((ICrystal)this).PointerDown(position, button, false, false);

    void ICrystal.PointerDown(PointF position, CrystalMouseButton button, bool shift, bool control)
    {
        if (!visible) return;
        if (!ContainsLocal(position))
        {
            input.PointerLeave();
            return;
        }
        var point = ToContainingSurface(position);
        input.PointerDown(point.X, point.Y, button, shift, control);
    }

    void ICrystal.PointerMove(PointF position)
    {
        if (!visible) return;
        var point = ToContainingSurface(position);
        input.PointerMove(point.X, point.Y, ContainsLocal(position));
    }

    void ICrystal.PointerUp(PointF position, CrystalMouseButton button)
    {
        if (!visible) return;
        var point = ToContainingSurface(position);
        input.PointerUp(point.X, point.Y, button, ContainsLocal(position));
    }

    private bool ContainsLocal(PointF position) =>
        new RectangleF(0, 0, Bounds.Width, Bounds.Height).Contains(position);

    private PointF ToHostLocal(PointF position) => new(position.X - Bounds.X, position.Y - Bounds.Y);

    private PointF ToContainingSurface(PointF position) => new(position.X + Bounds.X, position.Y + Bounds.Y);

    void ICrystalInteractionTarget.CancelPointerCapture() => input.CancelCapture();

    void ICrystalInteractionTarget.SetPointerOver(bool over)
    {
        if (!over) input.PointerLeave();
    }

    void ICrystalInteractionTarget.UpdatePointerOver(PointF? position) =>
        input.Refresh(visible && position is PointF point && ContainsLocal(point) ? ToContainingSurface(point) : null);

    /// <summary>Forwards key release to focused and eligible popup content.</summary>
    public void KeyUp(KeyCode key) => input.KeyUp(key);

    public void KeyDown(KeyCode key, bool shift, bool control)
    {
        if (!visible || content == null) return;

        // Handle popup-level keys first
        if (key == KeyCode.Escape)
        {
            Cancel();
            return;
        }
        // Forward all other keys to content
        input.KeyDown(key, shift, control);
    }

    public void TextInput(string text)
    {
        if (!visible || content == null) return;
        input.TextInput(text);
    }
}
