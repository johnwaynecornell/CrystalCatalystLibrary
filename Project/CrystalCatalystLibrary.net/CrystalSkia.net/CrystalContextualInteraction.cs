using System.Drawing;
using CrystalCatalystLibrary.net;
using SkiaSharp;

namespace CrystalSkia.net;

/// <summary>Optional routing capability, not an action registry. A null position requests
/// the keyboard context of the focused element; non-null positions are target-local.</summary>
public interface ICrystalContextTarget
{
    CrystalContextRequest? GetContextRequest(PointF? position);

    /// <summary>Optional propagation of a composer-supplied fallback. Existing targets
    /// retain their local behavior; delegating targets and containers opt in.</summary>
    CrystalContextResolution ResolveContext(PointF? position, CrystalContextFallback? fallback) =>
        new(GetContextRequest(position));
}

/// <summary>Composer policy applied to the actual eligible invoking element, with
/// a point in its local coordinates (null for keyboard invocation).</summary>
public delegate CrystalContextRequest? CrystalContextFallback(ICrystal target, PointF? position);

/// <summary>A route can fulfill, remain unfulfilled, or explicitly decline the
/// gesture. Declining prevents enclosing object menus from taking over.</summary>
public readonly record struct CrystalContextResolution(CrystalContextRequest? Request, bool Declined = false)
{
    public static CrystalContextResolution Decline => new(null, true);
}

/// <summary>A fresh presentation and its optional release callback. The popup borrows
/// the content until dismissal; release is called after interaction withdrawal.</summary>
public sealed record CrystalContextPresentation(ICrystalSkia Content, Action? Release = null);

/// <summary>Deferred construction in target-local coordinates. The composer supplies the
/// presentation; the routing path supplies focus and eligibility checks.</summary>
public sealed record CrystalContextRequest(PointF Anchor,
    Func<CrystalPopupHost, CrystalContextPresentation> Create)
{
    public Func<bool>? IsCurrent { get; init; }
    internal Action? Focus { get; init; }
    internal bool Current => IsCurrent?.Invoke() != false;

    internal CrystalContextRequest Through(ICrystal child, Func<bool> current, Action focus)
    {
        var request = this;
        return this with
        {
            Anchor = new(Anchor.X + child.Bounds.X, Anchor.Y + child.Bounds.Y),
            IsCurrent = () => current() && request.Current,
            Focus = () => { focus(); request.Focus?.Invoke(); }
        };
    }

    internal static CrystalContextResolution From(ICrystal? child, PointF? position, CrystalContextFallback? fallback)
    {
        if (child is null || child.Bounds.Width <= 0 || child.Bounds.Height <= 0 ||
            child is ICrystalInteractionTarget { AcceptsInput: false }) return default;
        PointF? local = position is { } point ? new(point.X - child.Bounds.X, point.Y - child.Bounds.Y) : null;
        if (child is ICrystalContextTarget target) return target.ResolveContext(local, fallback);
        return (child as ICrystalLayoutScope)?.InteractionScope.ResolveContext(local, fallback) ?? default;
    }
}

/// <summary>One surface-local contextual overlay. No global state, registration or
/// application services are required. A manual host can use the same routing contract.</summary>
public sealed class CrystalContextualPopup : IDisposable
{
    private readonly CrystalPopupHost popup = new()
    {
        BackdropColor = Color.Transparent, BorderColor = Color.Transparent
    };
    private CrystalContextRequest? request;
    private Action? release;
    private bool disposed;
    public bool IsVisible => popup.IsVisible;
    public RectangleF Bounds => popup.Bounds;

    public CrystalContextualPopup()
    {
        popup.Closed += _ =>
        {
            request = null;
            var done = release;
            release = null;
            done?.Invoke();
        };
    }

    /// <summary>Show at a containing-surface coordinate, constrained to its bounds.
    /// Invoking focus stays in the underlying surface, but the overlay owns input while open.</summary>
    public bool Show(CrystalContextRequest request, RectangleF surface)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        Close();
        if (!request.Current || surface.Width <= 0 || surface.Height <= 0) return false;
        request.Focus?.Invoke();
        if (!request.Current) return false;
        var presentation = request.Create(popup);
        release = presentation.Release;
        this.request = request;
        try
        {
            var size = presentation.Content.Bounds.Size;
            var bounds = Place(request.Anchor, size, surface);
            if (bounds.IsEmpty || !request.Current) { Close(); return false; }
            popup.Show(presentation.Content, surface);
            if (!popup.IsVisible) return false;
            popup.SetLayout(surface, bounds);
            return Refresh();
        }
        catch { Close(); throw; }
    }

    public static RectangleF Place(PointF anchor, SizeF size, RectangleF surface)
    {
        if (!float.IsFinite(anchor.X) || !float.IsFinite(anchor.Y) ||
            !float.IsFinite(size.Width) || !float.IsFinite(size.Height) ||
            !float.IsFinite(surface.Width) || !float.IsFinite(surface.Height) ||
            !float.IsFinite(surface.X) || !float.IsFinite(surface.Y) ||
            size.Width <= 0 || size.Height <= 0 || surface.Width <= 0 || surface.Height <= 0)
            return RectangleF.Empty;
        float scale = Math.Min(1, Math.Min(surface.Width / size.Width, surface.Height / size.Height));
        float w = size.Width * scale, h = size.Height * scale;
        return new(Math.Clamp(anchor.X, surface.Left, Math.Max(surface.Left, surface.Right - w)),
            Math.Clamp(anchor.Y, surface.Top, Math.Max(surface.Top, surface.Bottom - h)), w, h);
    }

    /// <summary>Recheck the entire invoking path before drawing or dispatching input.</summary>
    public bool Refresh()
    {
        if (IsVisible && request?.Current != true) Close();
        return IsVisible;
    }

    public void Close()
    {
        if (popup.IsVisible) popup.Close();
        else
        {
            request = null;
            var done = release;
            release = null;
            done?.Invoke();
        }
    }

    /// <summary>Returns true when the overlay owned the gesture, including outside dismissal.</summary>
    public bool PointerDown(PointF point, CrystalMouseButton button) => PointerDown(point, button, false, false);

    public bool PointerDown(PointF point, CrystalMouseButton button, bool shift, bool control)
    {
        if (!IsVisible) return false;
        if (!Refresh()) return true; // consume a gesture aimed at a just-withdrawn overlay
        if (!Bounds.Contains(point) || button == CrystalMouseButton.Right) Close();
        else popup.PointerDown(point, button, shift, control);
        return true;
    }
    public void PointerMove(PointF point) { if (Refresh()) popup.PointerMove(point); }
    public void PointerUp(PointF point, CrystalMouseButton button) { if (Refresh()) popup.PointerUp(point, button); }
    public void PointerLeave() { if (Refresh()) popup.PointerLeave(); }
    public void KeyDown(KeyCode key, bool shift, bool control) { if (Refresh()) popup.KeyDown(key, shift, control); }
    public void KeyUp(KeyCode key) { if (Refresh()) popup.KeyUp(key); }
    public void TextInput(string text) { if (Refresh()) popup.TextInput(text); }
    public void OnIdle(double time) { if (Refresh()) popup.OnIdle(time); }
    public void OnDraw(SKCanvas canvas) { if (Refresh()) popup.OnDraw(canvas); }
    public void Dispose() { if (disposed) return; disposed = true; Close(); }
}
