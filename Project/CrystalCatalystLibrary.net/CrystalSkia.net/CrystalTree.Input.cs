using System.Drawing;
using CrystalCatalystLibrary.net;
using SkiaSharp;

namespace CrystalSkia.net;

public sealed partial class CrystalTree<T>
{
    public ICrystal? FocusedLeaf => list.FocusedLeaf;
    public bool HasNavigationFocus => focused && AcceptsInput && list.FocusedChild is null;
    bool ICrystalCollectionFocusScope.MoveFocus(bool backwards) => list.MoveFocus(backwards);
    void ICrystalCollectionFocusScope.FocusEdge(bool backwards) => list.FocusEdge(backwards);
    public ICrystalCursor? Cursor { get => list.Cursor; set => list.Cursor = value; }
    public CrystalCursorKind CursorKind => list.CursorKind;
    public ICrystalCursor? ResolveCursor() => list.ResolveCursor();
    public CrystalCursor GetStandardCursor() => list.GetStandardCursor();
    public (PixData pix, int hot_x, int hot_y) GetCustomCursor() => list.GetCustomCursor();

    public void SetFocus(bool focused)
    {
        this.focused = focused;
        if (!focused) disclosureGesture = false;
        list.SetFocus(focused);
    }
    public void UpdatePointerOver(PointF? position) => list.UpdatePointerOver(position);
    public void UpdatePointerPosition(PointF position) => list.UpdatePointerOver(position);
    public void PointerDown(PointF position, CrystalMouseButton button) => PointerDown(position, button, false, false);

    public void PointerDown(PointF position, CrystalMouseButton button, bool shift, bool control)
    {
        if (button == CrystalMouseButton.Left && list.ItemAt(position) is Row { Branch: true } row &&
            DisclosureBounds(row, Rect(list.ItemBounds(row))).Contains(position.X, position.Y))
        {
            list.ClearChildFocus();
            disclosureGesture = true;
            ToggleExpanded(row.Node);
            return;
        }
        list.PointerDown(position, button, shift, control);
    }
    public void PointerMove(PointF position)
    {
        if (disclosureGesture) list.UpdatePointerOver(position);
        else list.PointerMove(position);
    }
    public void PointerUp(PointF position, CrystalMouseButton button)
    {
        if (button == CrystalMouseButton.Left && disclosureGesture)
        {
            disclosureGesture = false;
            list.UpdatePointerOver(position);
        }
        else list.PointerUp(position, button);
    }
    public void CancelPointerCapture() { disclosureGesture = false; list.CancelPointerCapture(); }
    public bool HandleTab(bool shift) => list.HandleTab(shift);
    public void KeyDown(KeyCode key, bool shift, bool control)
    {
        if (!AcceptsInput) return;
        if (list.FocusedChild is null && shift && !control && MinimumCrossExtent > 0 &&
            key is KeyCode.Left or KeyCode.Right)
        {
            list.ScrollCrossTo(CrossScrollOffset + (key == KeyCode.Right ? 48 : -48));
            return;
        }
        if (list.FocusedChild is null && !shift && !control && CurrentItem is { } node)
        {
            switch (key)
            {
                case KeyCode.Right:
                    if (!IsExpanded(node)) SetExpanded(node, true);
                    else NavigateChild();
                    return;
                case KeyCode.Left:
                    if (!SetExpanded(node, false)) NavigateParent();
                    return;
                case KeyCode.Enter or KeyCode.KP_Enter:
                    Activated?.Invoke(node);
                    return;
            }
        }
        list.KeyDown(key, shift, control);
    }
    public void KeyUp(KeyCode key) => list.KeyUp(key);
    public void TextInput(string text) => list.TextInput(text);
    public void OnIdle(double timeSeconds) => list.OnIdle(timeSeconds);
    public void OnDraw(SKCanvas canvas) => list.OnDraw(canvas);

    /// <summary>On-demand logical context, after any embedded content's context route.
    /// Positions are tree-local; null identifies keyboard invocation. Decline stops
    /// inherited policy; an unfulfilled result delegates to the containing host.</summary>
    public Func<CrystalTreeNode<T>, PointF?, CrystalContextResolution>? ContextProvider { get; set; }
    public CrystalContextRequest? GetContextRequest(PointF? position) => ResolveContext(position, null).Request;
    public CrystalContextResolution ResolveContext(PointF? position, CrystalContextFallback? fallback)
    {
        if (!AcceptsInput || (position is { } p && !Viewport.Contains(p))) return default;
        var embedded = list.ResolveContext(position, fallback);
        if (embedded.Declined || embedded.Request is not null) return embedded;
        var row = (position is { } point ? list.ItemAt(point) : list.CurrentItem) as Row;
        if (row is null || !row.Projected) return default;
        if (position is null && !list.ItemBounds(row).IntersectsWith(Viewport)) list.Reveal(row);
        if (row.Lease is not { } lease) return default;
        var bounds = list.ItemBounds(row);
        if (!bounds.IntersectsWith(Viewport)) return default;
        var provider = ContextProvider;
        var resolved = provider?.Invoke(row.Node, position) ?? default;
        if (resolved.Declined) return resolved;
        var request = resolved.Request ?? fallback?.Invoke(this, position);
        if (request is null) return default;
        return new(request with
        {
            IsCurrent = () => !disposed && AcceptsInput && row.Projected && source.Contains(row.Node) &&
                ReferenceEquals(row.Lease, lease) && list.ItemBounds(row) == bounds && bounds.IntersectsWith(Viewport) &&
                ReferenceEquals(provider, ContextProvider) && request.Current,
            Focus = () => { list.ClearChildFocus(); request.Focus?.Invoke(); }
        });
    }
}
