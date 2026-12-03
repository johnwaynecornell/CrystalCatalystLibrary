using System.Drawing;

namespace CrystalCatalystLibrary.net;

/// <summary>A rectangular interaction target. Pointer coordinates passed to it are local to Bounds.</summary>
public interface ICrystal
{
    RectangleF Bounds { get; set; }
    void OnIdle(double timeSeconds);
    void SetFocus(bool focused);
    void PointerDown(PointF position, CrystalMouseButton button);
    void PointerMove(PointF position);
    void PointerUp(PointF position, CrystalMouseButton button);
    void KeyDown(KeyCode key, bool shift, bool control);
    void TextInput(string text);
}


/// <summary>Optional input state notifications for targets that need them.</summary>
public interface ICrystalInteractionTarget : ICrystal
{
    bool AcceptsInput => true;
    void SetPointerOver(bool over) { }
    void CancelPointerCapture() { }
    void KeyUp(KeyCode key) { }
}

/// <summary>Routes window coordinates to targets, with focus and primary-button capture.</summary>
public sealed class CrystalInteraction
{
    private readonly List<ICrystal> targets = new();
    private ICrystal? focused;
    private ICrystal? captured;
    private ICrystal? hovered;

    public ICrystal? Focused => focused;

    public void Add(ICrystal target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (targets.Contains(target)) throw new ArgumentException("Target is already registered.", nameof(target));
        targets.Add(target);
    }

    public bool Remove(ICrystal target)
    {
        if (!targets.Remove(target)) return false;
        if (captured == target) CancelCapture();
        if (hovered == target) SetHover(null);
        if (focused == target) SetFocus(null);
        return true;
    }

    public void SetFocus(ICrystal? target)
    {
        if (target != null && !targets.Contains(target)) throw new ArgumentException("Target is not registered.", nameof(target));
        if (target is not null && !AcceptsInput(target)) target = null;
        if (focused == target) return;
        if (captured != target) CancelCapture();
        var old = focused;
        focused = target;
        old?.SetFocus(false);
        focused?.SetFocus(true);
    }

    public void PointerDown(float x, float y, CrystalMouseButton button)
    {
        var target = HitTest(x, y);
        SetHover(target);
        if (button == CrystalMouseButton.Left)
        {
            CancelCapture();
            SetFocus(target);
            captured = target;
        }
        target?.PointerDown(Local(target, x, y), button);
    }

    public void PointerMove(float x, float y)
    {
        if (captured is { } holder && !AcceptsInput(holder)) CancelCapture();
        var hit = HitTest(x, y);
        SetHover(captured is null || captured == hit ? hit : null);
        var target = captured ?? hit;
        target?.PointerMove(Local(target, x, y));
    }

    public void PointerUp(float x, float y, CrystalMouseButton button)
    {
        var target = button == CrystalMouseButton.Left ? captured : HitTest(x, y);
        if (button == CrystalMouseButton.Left) captured = null;
        SetHover(HitTest(x, y));
        if (target is not null && AcceptsInput(target)) target.PointerUp(Local(target, x, y), button);
        else if (button == CrystalMouseButton.Left)
            (target as ICrystalInteractionTarget)?.CancelPointerCapture();
    }

    public void PointerLeave() => SetHover(null);

    public void CancelCapture()
    {
        var target = captured;
        captured = null;
        (target as ICrystalInteractionTarget)?.CancelPointerCapture();
    }

    public void KeyDown(KeyCode key, bool shift = false, bool control = false)
    {
        if (focused is { } target && AcceptsInput(target)) target.KeyDown(key, shift, control);
    }

    public void KeyUp(KeyCode key)
    {
        if (focused is ICrystalInteractionTarget target && target.AcceptsInput) target.KeyUp(key);
    }

    public void TextInput(string text)
    {
        if (focused is { } target && AcceptsInput(target)) target.TextInput(text);
    }
    public void OnIdle(double timeSeconds)
    {
        foreach (var target in targets) target.OnIdle(timeSeconds);
    }

    private ICrystal? HitTest(float x, float y)
    {
        for (int i = targets.Count - 1; i >= 0; i--)
            if (AcceptsInput(targets[i]) && targets[i].Bounds.Contains(x, y)) return targets[i];
        return null;
    }

    private static bool AcceptsInput(ICrystal target) => target is not ICrystalInteractionTarget advanced || advanced.AcceptsInput;

    private void SetHover(ICrystal? target)
    {
        if (hovered == target) return;
        var old = hovered;
        hovered = target;
        (old as ICrystalInteractionTarget)?.SetPointerOver(false);
        (hovered as ICrystalInteractionTarget)?.SetPointerOver(true);
    }

    private static PointF Local(ICrystal target, float x, float y) => new(x - target.Bounds.X, y - target.Bounds.Y);
}