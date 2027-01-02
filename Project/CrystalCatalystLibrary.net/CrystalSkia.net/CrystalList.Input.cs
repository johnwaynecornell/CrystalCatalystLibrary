using System.Drawing;
using CrystalCatalystLibrary.net;

namespace CrystalSkia.net;

public sealed partial class CrystalList
{
    private ICrystalListItem? current;
    private ICrystalListSelection? selection;
    private bool currentPending;

    public ICrystalListItem? CurrentItem
    {
        get => current;
        set
        {
            ThrowIfDisposed();
            if (value is not null && !indices.ContainsKey(value))
                throw new ArgumentException("The item is outside the current source.", nameof(value));
            SetCurrent(value);
        }
    }

    public event Action? CurrentItemChanged;
    /// <summary>Optional activation of plain logical rows by Enter or a double click.</summary>
    public event Action<ICrystalListItem>? Activated;
    public bool ActivateOnDoubleClick { get; set; }
    /// <summary>Optional choice hit test in list-local coordinates. When absent, plain row clicks toggle choice.
    /// Embedded interactive targets retain their own input authority.</summary>
    public Func<ICrystalListItem, PointF, bool>? ChoiceHitTest { get; set; }
    public Func<ICrystalListItem, PointF?, CrystalContextResolution>? ContextProvider { get; set; }
    /// <summary>Opt in to Ctrl toggle, Shift range replacement and Ctrl+Shift range addition
    /// on plain rows when using a multiple CrystalListSelection. Embedded targets retain authority.</summary>
    public bool EnableModifierSelection { get; set; }
    private ICrystalListItem? rangeAnchor;
    private ICrystalListItem? lastClick;
    private long lastClickTime;
    private PointF lastClickPosition;

    private void SetCurrent(ICrystalListItem? value)
    {
        if (ReferenceEquals(current, value)) return;
        current = value;
        currentPending = true;
        RequestRedraw();
    }

    public ICrystalListSelection? Selection
    {
        get => selection;
        set
        {
            ThrowIfDisposed();
            if (ReferenceEquals(selection, value)) return;
            if (selection is not null) selection.SelectionChanged -= RequestRedraw;
            selection = value;
            rangeAnchor = null;
            lastClick = null;
            if (selection is not null) selection.SelectionChanged += RequestRedraw;
            RequestRedraw();
        }
    }

    /// <summary>Invokes the configured policy for a source member independently of presentation acquisition.</summary>
    public void ToggleChoose(ICrystalListItem item)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(item);
        if (indices.ContainsKey(item) && item is ICrystalListSelectable selectable && selection is { } policy &&
            (selectable.CanChoose || policy.IsChosen(selectable)))
            policy.ToggleChoose(selectable);
    }

    public ICrystal? FocusedChild => input.Focused is { } target && !ReferenceEquals(target, bar) && !ReferenceEquals(target, crossBar) ? target : null;
    public ICrystal? FocusedLeaf => CrystalLayoutHost.LeafOf(FocusedChild);

    public void SetFocus(bool value)
    {
        if (disposed || focused == value) return;
        Run(() =>
        {
            focused = value;
            if (!value)
            {
                lastClick = null;
                CancelLocalCapture();
                input.SetFocus(null);
            }
            RequestRedraw();
        });
    }

    internal bool MoveFocus(bool backwards)
    {
        if (!focused || !AcceptsInput) return false;
        bool moved = false;
        Run(() =>
        {
            var child = FocusedChild;
            if (CrystalLayoutHost.MoveWithin(child, backwards)) { moved = true; return; }
            int currentIndex = Array.FindIndex(visible, item => child is not null &&
                ReferenceEquals(item.Entry?.Presentation.Target, child));
            int step = backwards ? -1 : 1;
            int index = currentIndex < 0 ? (backwards ? visible.Length - 1 : 0) : currentIndex + step;
            for (; index >= 0 && index < visible.Length; index += step)
            {
                if (visible[index].Entry is not { Registered: true } entry ||
                    entry.Presentation.Target is not { } target ||
                    target is ICrystalInteractionTarget { AcceptsInput: false }) continue;
                input.SetFocus(target);
                CrystalLayoutHost.EnterScope(target, backwards);
                moved = true;
                RequestRedraw();
                return;
            }
        });
        return moved;
    }

    internal void FocusEdge(bool backwards)
    {
        Run(() =>
        {
            input.SetFocus(null);
            MoveFocus(backwards);
        });
    }

    public void UpdatePointerOver(PointF? position)
    {
        if (disposed) return;
        Run(() => { pointer = position; RefreshPointer(); RequestRedraw(); });
    }

    private void RefreshPointer() => input.Refresh(pointer);

    public CrystalContextRequest? GetContextRequest(PointF? position) => ResolveContext(position, null).Request;

    public CrystalContextResolution ResolveContext(PointF? position, CrystalContextFallback? fallback)
    {
        if (!AcceptsInput || (position is { } point && !viewport.Contains(point))) return default;
        var child = position is { } p ? input.TargetAt(p) : FocusedChild;
        if (ReferenceEquals(child, bar) || ReferenceEquals(child, crossBar)) return default;
        if (child is null)
        {
            var item = position is { } at ? ItemAt(at) : CurrentItem;
            if (item is null || ContextProvider is not { } provider) return default;
            if (position is null) Reveal(item);
            if (!realized.TryGetValue(item, out var lease)) return default;
            var original = ItemBounds(item);
            var offered = provider(item, position);
            if (!offered.Declined && offered.Request is null) offered = new(fallback?.Invoke(this, position));
            if (offered.Declined || offered.Request is not { } request) return offered;
            return new(request with { IsCurrent = () => AcceptsInput && ReferenceEquals(provider, ContextProvider)
                && realized.TryGetValue(item, out var now) && ReferenceEquals(now, lease)
                && ItemBounds(item) == original && original.IntersectsWith(viewport) && request.Current });
        }
        CrystalContextResolution result = default;
        Run(() =>
        {
            var entry = realized.Values.FirstOrDefault(e => e.Registered && ReferenceEquals(e.Presentation.Target, child));
            if (entry is null) return;
            result = CrystalContextRequest.From(child, position, fallback);
            if (result.Request is not { } request || result.Declined) return;
            var original = child.Bounds;
            result = new(request.Through(child,
                () => AcceptsInput && child.Bounds == original && entry.Registered &&
                    realized.TryGetValue(entry.Item, out var current) && ReferenceEquals(current, entry),
                () => Run(() => { if (entry.Registered) input.SetFocus(child); })));
        });
        return result;
    }

    public void PointerDown(PointF position, CrystalMouseButton button) => PointerDown(position, button, false, false);

    public void PointerDown(PointF position, CrystalMouseButton button, bool shift, bool control)
    {
        if (!AcceptsInput || !new RectangleF(PointF.Empty, bounds.Size).Contains(position)) return;
        Run(() =>
        {
            pointer = position;
            var target = input.TargetAt(position);
            var item = ItemAt(position);
            float wheel = button switch
            {
                CrystalMouseButton.WheelUp or CrystalMouseButton.WheelLeft => -48,
                CrystalMouseButton.WheelDown or CrystalMouseButton.WheelRight => 48,
                _ => 0
            };
            if (wheel != 0)
            {
                lastClick = null;
                if (target is not null && item is not null && realized.TryGetValue(item, out var entry) &&
                    ReferenceEquals(entry.Presentation.Target, target) && entry.Presentation.ScrollWheel is { } scroll &&
                    scroll(new PointF(position.X - target.Bounds.X, position.Y - target.Bounds.Y), button))
                {
                    RequestRedraw();
                    return;
                }
                bool crossWheel = Horizontal
                    ? button is CrystalMouseButton.WheelUp or CrystalMouseButton.WheelDown
                    : button is CrystalMouseButton.WheelLeft or CrystalMouseButton.WheelRight;
                if (crossWheel && minimumCrossExtent > 0)
                    CommitCrossScroll((float)Math.Clamp((double)crossOffset + wheel, 0, float.MaxValue));
                else RequestInteractiveScroll((requestedOffset ?? offset) + wheel, fromBar: bar.IsDragging);
                return;
            }

            if (button == CrystalMouseButton.Left && (item is null || target is not null)) lastClick = null;
            if (button == CrystalMouseButton.Left && (bar.IsDragging || crossBar.IsDragging)) CancelLocalCapture();
            if (button == CrystalMouseButton.Left && item is not null)
            {
                var previousCurrent = current;
                SetCurrent(item);
                if (target is null)
                {
                    bool modified = EnableModifierSelection && selection is CrystalListSelection { Multiple: true } && (shift || control);
                    if (modified)
                    {
                        ApplyModifierChoice(item, previousCurrent, shift, control);
                        lastClick = null;
                    }
                    else
                    {
                        rangeAnchor = EnableModifierSelection && item is ICrystalListSelectable { CanChoose: true } ? item : null;
                        bool choose = ChoiceHitTest?.Invoke(item, position) ?? true;
                        if (choose) ToggleChoose(item);
                        // A dedicated choice affordance is not a double-click activation.
                        if (ChoiceHitTest is not null && choose) lastClick = null;
                        else if (ActivateOnDoubleClick && Activated is not null)
                        {
                            long now = System.Diagnostics.Stopwatch.GetTimestamp();
                            bool twice = ReferenceEquals(lastClick, item) &&
                                System.Diagnostics.Stopwatch.GetElapsedTime(lastClickTime, now).TotalMilliseconds <= 500 &&
                                Math.Abs(position.X - lastClickPosition.X) <= 5 && Math.Abs(position.Y - lastClickPosition.Y) <= 5;
                            lastClick = twice ? null : item;
                            lastClickTime = now;
                            lastClickPosition = position;
                            if (twice) Activated?.Invoke(item);
                        }
                    }
                }
            }
            input.PointerDown(position.X, position.Y, button, shift, control);
            if (button == CrystalMouseButton.Left && bar.IsDragging) DiscardInteractiveScroll();
            RequestRedraw();
        });
    }

    private void ApplyModifierChoice(ICrystalListItem item, ICrystalListItem? previousCurrent, bool shift, bool control)
    {
        if (selection is not CrystalListSelection { Multiple: true } policy ||
            item is not ICrystalListSelectable { CanChoose: true } selectable) return;

        if (!shift)
        {
            rangeAnchor = item;
            policy.ToggleChoose(selectable);
            return;
        }

        if (rangeAnchor is not ICrystalListSelectable { CanChoose: true } || !indices.ContainsKey(rangeAnchor))
            rangeAnchor = previousCurrent is ICrystalListSelectable { CanChoose: true } && indices.ContainsKey(previousCurrent)
                ? previousCurrent : item;
        int a = indices[rangeAnchor], b = indices[item];
        var range = items.Skip(Math.Min(a, b)).Take(Math.Abs(a - b) + 1)
            .OfType<ICrystalListSelectable>().Where(row => row.CanChoose);
        // Replace only the choices belonging to this source. A delegated selection
        // policy may also contain logical occurrences owned by another list.
        var retained = control ? policy.Selections : policy.Selections.Where(row => !indices.ContainsKey(row));
        policy.ReplaceSelection(retained.Concat(range));
    }

    public void PointerMove(PointF position)
    {
        if (disposed) return;
        Run(() =>
        {
            bool inside = new RectangleF(PointF.Empty, bounds.Size).Contains(position);
            pointer = inside ? position : null;
            bool draggingBar = bar.IsDragging;
            input.PointerMove(position.X, position.Y, inside);
            if (draggingBar && !bar.IsDragging && requestFromBar) DiscardInteractiveScroll();
            if (!draggingBar) RequestRedraw();
        });
    }

    public void PointerUp(PointF position, CrystalMouseButton button)
    {
        if (disposed) return;
        Run(() =>
        {
            bool inside = new RectangleF(PointF.Empty, bounds.Size).Contains(position);
            pointer = inside ? position : null;
            bool releasingBar = button == CrystalMouseButton.Left && bar.IsDragging;
            if (releasingBar)
            {
                input.PointerMove(position.X, position.Y, inside);
                if (bar.IsDragging) CommitInteractiveScroll();
                else if (requestFromBar) DiscardInteractiveScroll();
            }
            if (button == CrystalMouseButton.Left && crossBar.IsDragging)
                input.PointerMove(position.X, position.Y, inside);
            input.PointerUp(position.X, position.Y, button, inside);
            if (ReferenceEquals(input.Focused, bar) || ReferenceEquals(input.Focused, crossBar)) input.SetFocus(null);
            RequestRedraw();
        });
    }

    public void CancelPointerCapture()
    {
        if (!disposed) Run(CancelLocalCapture);
    }

    private void CancelLocalCapture()
    {
        if (requestFromBar) DiscardInteractiveScroll();
        input.CancelCapture();
    }

    internal ICrystalListItem? ItemAt(PointF position)
    {
        if (arrangement is null || !viewport.Contains(position)) return null;
        var slot = arrangement.FindItem((position.X - viewport.X + (Horizontal ? offset : crossOffset),
            position.Y - viewport.Y + (Horizontal ? crossOffset : offset)));
        return slot is null ? null : items[slot.Index];
    }

    /// <summary>Arranged allocation in list-local viewport coordinates, without acquiring a
    /// presentation. May extend outside the viewport. Empty if the item has no allocation.</summary>
    public RectangleF ItemBounds(ICrystalListItem item) =>
        arrangement is not null && indices.TryGetValue(item, out int index)
            ? SlotBounds(arrangement[index].Bounds) : RectangleF.Empty;

    internal void ClearChildFocus() => Run(() => { input.CancelCapture(); input.SetFocus(null); RequestRedraw(); });

    bool ICrystalCollectionFocusScope.MoveFocus(bool backwards) => MoveFocus(backwards);
    void ICrystalCollectionFocusScope.FocusEdge(bool backwards) => FocusEdge(backwards);

    public bool HandleTab(bool shift)
    {
        if (disposed) return false;
        bool handled = false;
        Run(() => handled = input.HandleTab(shift));
        return handled;
    }

    public void KeyDown(KeyCode key, bool shift, bool control)
    {
        if (!AcceptsInput) return;
        Run(() =>
        {
            if (FocusedChild is not null) { input.KeyDown(key, shift, control); RequestRedraw(); return; }
            if (control || items.Length == 0) return;
            int step = key == (Horizontal ? KeyCode.Right : KeyCode.Down) ? 1
                : key == (Horizontal ? KeyCode.Left : KeyCode.Up) ? -1 : 0;
            int previous = current is not null && indices.TryGetValue(current, out int index) ? index : -1;
            int next = key switch
            {
                KeyCode.Home => 0,
                KeyCode.End => items.Length - 1,
                _ when step != 0 => previous < 0 ? (step < 0 ? items.Length - 1 : 0)
                    : Math.Clamp(previous + step, 0, items.Length - 1),
                _ => -1
            };
            if (next >= 0)
            {
                SetCurrent(items[next]);
                Reveal(items[next]);
            }
            else if ((key is KeyCode.Enter or KeyCode.KP_Enter) && current is not null) Activated?.Invoke(current);
            else if (key == KeyCode.Space && current is not null) ToggleChoose(current);
            else if (minimumCrossExtent > 0 && key == (Horizontal ? KeyCode.Down : KeyCode.Right)) ScrollCrossTo(crossOffset + 48);
            else if (minimumCrossExtent > 0 && key == (Horizontal ? KeyCode.Up : KeyCode.Left)) ScrollCrossTo(crossOffset - 48);
            else if (key == KeyCode.PageDown) ScrollBy(ViewportExtent);
            else if (key == KeyCode.PageUp) ScrollBy(-ViewportExtent);
        });
    }

    public void KeyUp(KeyCode key) { if (!disposed) Run(() => input.KeyUp(key)); }
    public void TextInput(string text) { if (!disposed) Run(() => input.TextInput(text)); }
    public void OnIdle(double timeSeconds)
    {
        if (disposed) return;
        Run(() =>
        {
            input.OnIdle(timeSeconds);
            if (requestedOffset is null || disposePending || arrangementDirty) return;
            if (lastInteractiveCommit is double last && timeSeconds >= last && timeSeconds - last < ScrollInterval)
                return;
            lastInteractiveCommit = timeSeconds;
            CommitInteractiveScroll();
        });
    }
}
