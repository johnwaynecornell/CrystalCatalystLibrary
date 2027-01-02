using System.Drawing;

namespace CrystalCatalystLibrary.net;

/// <summary>A target with bounds in its containing surface and pointer coordinates local to those bounds.</summary>
public interface ICrystal
{
    RectangleF Bounds { get; set; }
    void OnIdle(double timeSeconds);
    void SetFocus(bool focused);
    void PointerDown(PointF position, CrystalMouseButton button);
    /// <summary>Pointer press with the host's current Shift and Ctrl state.
    /// Existing targets may retain their unmodified behavior.</summary>
    void PointerDown(PointF position, CrystalMouseButton button, bool shift, bool control) =>
        PointerDown(position, button);
    void PointerMove(PointF position);
    void PointerUp(PointF position, CrystalMouseButton button);
    void KeyDown(KeyCode key, bool shift, bool control);
    void TextInput(string text);
}

/// <summary>Optional input state notifications for targets that need them.</summary>
public interface ICrystalInteractionTarget : ICrystal
{
    bool AcceptsInput => true;

    /// <summary>Allows capture to follow moving bounds when a gesture explicitly accounts for that movement.</summary>
    bool RetainCaptureWhenBoundsChange => false;
    void SetPointerOver(bool over) { }

    /// <summary>Reports hover in target-local coordinates, or null on exit.</summary>
    void UpdatePointerOver(PointF? position) => SetPointerOver(position.HasValue);
    /// <summary>Reports movement within the same hovered target in local coordinates.</summary>
    void UpdatePointerPosition(PointF position) { }
    void CancelPointerCapture() { }
    void KeyUp(KeyCode key) { }

    /// <summary>Handles an unmodified Tab or Shift+Tab before the host attempts focus traversal.</summary>
    bool HandleTab(bool shift) => false;
}

/// <summary>Optional focused-control command priority.</summary>
public interface ICrystalShortcutTarget
{
    // A focused control may claim a command before application accelerators.
    bool ClaimsShortcut(KeyCode key, bool shift, bool control);
}

/// <summary>Routes containing-surface coordinates to targets, with focus and primary-button capture.</summary>
public sealed class CrystalInteraction
{
    private readonly List<ICrystal> targets = new();
    private readonly Dictionary<ICrystal, Predicate<PointF>> hitRegions = new(ReferenceEqualityComparer.Instance);
    private ICrystal? focused;
    private ICrystal? captured;
    private RectangleF captureBounds;
    private ICrystal? hovered;
    private PointF? pointer;
    private ICrystalCursor? cursorTarget;
    public event Action? CursorChanged;

    public ICrystal? Focused => focused;

    public void Add(ICrystal target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (targets.Contains(target)) throw new ArgumentException("Target is already registered.", nameof(target));
        targets.Add(target);
    }

    /// <summary>Registers a target whose hit region is additionally clipped in containing-surface coordinates.</summary>
    public void Add(ICrystal target, Predicate<PointF> hitRegion)
    {
        ArgumentNullException.ThrowIfNull(hitRegion);
        Add(target);
        hitRegions.Add(target, hitRegion);
    }

    public ICrystal? TargetAt(PointF position) => HitTest(position.X, position.Y);

    public bool Remove(ICrystal target)
    {
        if (!targets.Remove(target)) return false;
        hitRegions.Remove(target);
        if (captured == target) EndCapture();
        if (focused == target) SetFocus(null);
        UpdateHover();
        return true;
    }

    public void SetFocus(ICrystal? target)
    {
        if (target != null && !targets.Contains(target)) throw new ArgumentException("Target is not registered.", nameof(target));
        if (target is not null && !AcceptsInput(target)) target = null;
        if (focused == target) return;
        if (captured != target) EndCapture();
        var old = focused;
        focused = target;
        old?.SetFocus(false);
        focused?.SetFocus(true);
        UpdateHover();
    }

    /// <summary>Reconciles eligibility and hover after layout or target state changes.</summary>
    public void Refresh()
    {
        ValidateCapture();
        if (focused is { } target && !IsEligible(target)) SetFocus(null);
        UpdateHover(refresh: true);
    }

    /// <summary>Reconciles hover at a supplied containing-surface position, or clears it on exit.</summary>
    public void Refresh(PointF? position)
    {
        pointer = position;
        Refresh();
    }

    public void PointerDown(float x, float y, CrystalMouseButton button) => PointerDown(x, y, button, false, false);

    public void PointerDown(float x, float y, CrystalMouseButton button, bool shift, bool control)
    {
        pointer = new PointF(x, y);
        if (button == CrystalMouseButton.Left) EndCapture();
        var target = HitTest(x, y);
        if (button == CrystalMouseButton.Left)
        {
            SetFocus(target);
            captured = focused == target ? target : null;
            captureBounds = captured?.Bounds ?? RectangleF.Empty;
        }
        UpdateHover();
        if (target is not null && targets.Contains(target) && IsEligible(target))
            target.PointerDown(Local(target, x, y), button, shift, control);
    }

    public void PointerMove(float x, float y) => PointerMove(x, y, insideSurface: true);

    /// <summary>Routes captured motion even when the position is outside the containing surface.</summary>
    public void PointerMove(float x, float y, bool insideSurface)
    {
        pointer = insideSurface ? new PointF(x, y) : null;
        ValidateCapture();
        UpdateHover(moving: true);
        var target = captured ?? hovered;
        target?.PointerMove(Local(target, x, y));
    }

    public void PointerUp(float x, float y, CrystalMouseButton button) => PointerUp(x, y, button, insideSurface: true);

    public void PointerUp(float x, float y, CrystalMouseButton button, bool insideSurface)
    {
        pointer = insideSurface ? new PointF(x, y) : null;
        ValidateCapture();
        var target = button == CrystalMouseButton.Left ? captured : insideSurface ? HitTest(x, y) : null;
        if (button == CrystalMouseButton.Left) captured = null;
        UpdateHover();
        if (target is not null && targets.Contains(target) && IsEligible(target))
            target.PointerUp(Local(target, x, y), button);
    }

    public void PointerLeave()
    {
        pointer = null;
        UpdateHover();
    }

    public void CancelCapture()
    {
        EndCapture();
        UpdateHover();
    }

    private void ValidateCapture()
    {
        if (captured is { } target && (!IsEligible(target) ||
            (target.Bounds != captureBounds && target is not ICrystalInteractionTarget { RetainCaptureWhenBoundsChange: true })))
            EndCapture();
    }

    private void EndCapture()
    {
        var target = captured;
        captured = null;
        (target as ICrystalInteractionTarget)?.CancelPointerCapture();
    }

    public bool HandleTab(bool shift) =>
        focused is ICrystalInteractionTarget target && IsEligible(target) && target.HandleTab(shift);

    public void KeyDown(KeyCode key, bool shift = false, bool control = false)
    {
        if (focused is { } target && IsEligible(target)) target.KeyDown(key, shift, control);
    }

    public void KeyUp(KeyCode key)
    {
        if (focused is ICrystalInteractionTarget target && IsEligible(target)) target.KeyUp(key);
    }

    public void TextInput(string text)
    {
        if (focused is { } target && IsEligible(target)) target.TextInput(text);
    }

    public void OnIdle(double timeSeconds)
    {
        foreach (var target in targets) target.OnIdle(timeSeconds);
    }

    private ICrystal? HitTest(float x, float y)
    {
        for (int i = targets.Count - 1; i >= 0; i--)
            if (IsEligible(targets[i]) && Contains(targets[i], new PointF(x, y))) return targets[i];
        return null;
    }

    private bool Contains(ICrystal target, PointF point) => target.Bounds.Contains(point) &&
        (!hitRegions.TryGetValue(target, out var hitRegion) || hitRegion(point));

    private static bool IsEligible(ICrystal target) =>
        target.Bounds.Width > 0 && target.Bounds.Height > 0 && AcceptsInput(target);

    private static bool AcceptsInput(ICrystal target) =>
        target is not ICrystalInteractionTarget advanced || advanced.AcceptsInput;

    /// <summary>Reconciles capture and hover eligibility without repeating stationary hover notifications.</summary>
    public void ReconcilePointer()
    {
        ValidateCapture();
        UpdateHover();
    }

    /// <summary>Resolves the effective cursor of the active capture or hover target.</summary>
    public ICrystalCursor? ResolveCursor() => CursorTarget()?.ResolveCursor();

    private ICrystalCursor? CursorTarget()
    {
        var target = captured ?? hovered;
        return target is ICrystalCursor cursor && IsEligible(target) ? cursor : null;
    }

    private void UpdateCursorTarget()
    {
        var next = CursorTarget();
        if (ReferenceEquals(cursorTarget, next)) return;
        if (cursorTarget is not null) cursorTarget.CursorChanged -= NotifyCursorChanged;
        cursorTarget = next;
        if (cursorTarget is not null) cursorTarget.CursorChanged += NotifyCursorChanged;
        NotifyCursorChanged();
    }

    private void NotifyCursorChanged() => CursorChanged?.Invoke();

    private void UpdateHover(bool refresh = false, bool moving = false)
    {
        ICrystal? target = null;
        if (pointer is PointF point)
            target = captured is { } holder ? (Contains(holder, point) ? holder : null) : HitTest(point.X, point.Y);

        var old = hovered;
        hovered = target;
        if (old != target) (old as ICrystalInteractionTarget)?.UpdatePointerOver(null);
        if (hovered is ICrystalInteractionTarget current && pointer is PointF position)
        {
            if (old != target || refresh) current.UpdatePointerOver(Local(current, position.X, position.Y));
            else if (moving) current.UpdatePointerPosition(Local(current, position.X, position.Y));
        }
        UpdateCursorTarget();
    }

    private static PointF Local(ICrystal target, float x, float y) => new(x - target.Bounds.X, y - target.Bounds.Y);
}
