using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using SkiaSharp;

namespace CrystalSkia.net;

internal interface ICrystalLayoutScope
{
    CrystalLayoutHost InteractionScope { get; }
}

/// <summary>Packages a layout plan, optional drawing bindings and a local input surface.</summary>
public sealed class CrystalLayoutHost : ICrystalSkia, ICrystalInteractionTarget, IDisposable, ICrystalInvalidation, ICrystalCursor, ICrystalLayoutScope, ICrystalContextTarget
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

    private Action? cursorChanged;
    public event Action? CursorChanged
    {
        add
        {
            if (value is null || disposed) return;
            if (cursorChanged is null)
            {
                interaction.CursorChanged += NotifyChildCursorChanged;
                cursor.Changed += NotifyLocalCursorChanged;
            }
            cursorChanged += value;
        }
        remove
        {
            if (cursorChanged is null) return;
            cursorChanged -= value;
            if (cursorChanged is null) StopObservingCursor();
        }
    }

    private void StopObservingCursor()
    {
        interaction.CursorChanged -= NotifyChildCursorChanged;
        cursor.Changed -= NotifyLocalCursorChanged;
    }

    private void NotifyChildCursorChanged() => cursorChanged?.Invoke();
    private void NotifyLocalCursorChanged()
    {
        if (interaction.ResolveCursor() is null) cursorChanged?.Invoke();
    }

    public CrystalCursorKind CursorKind => ResolveCursor()?.CursorKind ?? CrystalCursorKind.None;
    public CrystalCursor GetStandardCursor() =>
        (ResolveCursor() ?? throw new NotSupportedException()).GetStandardCursor();
    public (PixData pix, int hot_x, int hot_y) GetCustomCursor() =>
        (ResolveCursor() ?? throw new NotSupportedException()).GetCustomCursor();
    public ICrystalCursor? ResolveCursor() => interaction.ResolveCursor() ?? cursor.Resolve();

    private ILayoutParticipant content;
    private readonly LayoutParticipant participant;
    private readonly CrystalInteraction interaction = new();
    private readonly Dictionary<ILayoutParticipant, Binding> bindings = new(ReferenceEqualityComparer.Instance);
    private Binding[] active = [];
    private LayoutProposition? accepted;
    private RectangleF bounds;
    private SizeF padding;
    private bool clipContent = true;
    private SKColor background = SKColors.Transparent, border = SKColors.Transparent;
    private Action<SKCanvas, CrystalLayoutHost>? drawFrame;
    private float cornerRadius, borderThickness;
    private bool visible = true, enabled = true, disposed, focused;
    private ICrystal? previousFocus;

    public CrystalLayoutHost(ILayoutParticipant content)
    {
        this.content = content ?? throw new ArgumentNullException(nameof(content));
        participant = new LayoutParticipant(Suggest, Arrange);
    }

    CrystalLayoutHost ICrystalLayoutScope.InteractionScope => this;
    public ILayoutParticipant Layout => participant;

    /// <summary>Requests negotiation and repaint when this host or a typed binding changes geometry.</summary>
    public event Action? LayoutChanged;

    /// <summary>Requests repaint while keeping the current layout.</summary>
    public event Action? RedrawRequested;

    private void NotifyLayoutChanged() => LayoutChanged?.Invoke();
    private void NotifyRedrawRequested() => RedrawRequested?.Invoke();
    public LayoutProposition? Accepted => accepted is { IsCurrent: true } ? accepted : null;
    public ICrystal? FocusedChild => AcceptsInput && focused && interaction.Focused is { } child && Eligible(child)
        ? child : null;
    public ICrystal? FocusedLeaf
    {
        get
        {
            var child = FocusedChild;
            return LeafOf(child);
        }
    }
    public bool AcceptsInput => !disposed && Visible && Enabled && Accepted is not null &&
        active.Any(binding => binding.Target is { } target && Eligible(target));

    public RectangleF Bounds
    {
        get => bounds;
        set
        {
            if (bounds == value) return;
            if (Accepted is { } plan && value.Size == bounds.Size)
                Layout.Arrange(plan, (value.X, value.Y));
            else
                Unarrange();
        }
    }

    public SizeF Padding
    {
        get => padding;
        set
        {
            Measure(value.Width, nameof(value));
            Measure(value.Height, nameof(value));
            if (padding == value) return;
            padding = value;
            InvalidateLayout();
        }
    }

    public bool Visible
    {
        get => visible;
        set { if (visible == value) return; visible = value; RefreshInteraction(); NotifyRedrawRequested(); }
    }

    public bool Enabled
    {
        get => enabled;
        set { if (enabled == value) return; enabled = value; RefreshInteraction(); NotifyRedrawRequested(); }
    }

    public bool ClipContent { get => clipContent; set => SetVisual(ref clipContent, value); }
    public SKColor Background { get => background; set => SetVisual(ref background, value); }
    public SKColor Border { get => border; set => SetVisual(ref border, value); }
    public float CornerRadius
    {
        get => cornerRadius;
        set { Measure(value, nameof(value)); SetVisual(ref cornerRadius, value); }
    }

    public float BorderThickness
    {
        get => borderThickness;
        set { Measure(value, nameof(value)); SetVisual(ref borderThickness, value); }
    }

    /// <summary>Draws in the containing surface using Bounds, before local content is drawn.</summary>
    public Action<SKCanvas, CrystalLayoutHost>? DrawFrame
    {
        get => drawFrame;
        set => SetVisual(ref drawFrame, value);
    }

    private void SetVisual<T>(ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        NotifyRedrawRequested();
    }

    internal void ReplaceContent(ILayoutParticipant replacement)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        content = replacement;
        InvalidateLayout();
    }

    /// <summary>Registers borrowed visual and input capabilities at one plan node.</summary>
    public void Bind(ILayoutParticipant item, Action<SKCanvas>? draw = null, ICrystal? target = null)
        => Bind(item, draw, target, null);

    /// <summary>Registers a binding with an explicit invalidation source, or observes the target when the source is null.</summary>
    public void Bind(ILayoutParticipant item, Action<SKCanvas>? draw, ICrystal? target,
        ICrystalInvalidation? invalidationSource)
    {
        var source = invalidationSource ?? target as ICrystalInvalidation;
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentNullException.ThrowIfNull(item);
        if (ReferenceEquals(item, Layout) || ReferenceEquals(target, this))
            throw new ArgumentException("A host cannot bind itself.", nameof(item));
        if (InputScope(source as ICrystal) is { } host && host.ContainsHost(this))
            throw new ArgumentException("Host bindings cannot form a cycle.", nameof(invalidationSource));
        if (target is not null && bindings.Values.Any(binding => ReferenceEquals(binding.Target, target)))
            throw new ArgumentException("The input target is already bound.", nameof(target));
        bindings.Add(item, new Binding(draw, target, source));
        try { Rebind(); }
        catch { bindings.Remove(item); throw; }
        Observe(source, true);
    }

    public void Bind(ILayoutParticipant item, ICrystalSkia control) => Bind(item, control.OnDraw, control);
    public void Bind(CrystalLayoutHost host) => Bind(host.Layout, host.OnDraw, host, host);
    public void Bind(CrystalList list) => Bind(list.Layout, list);
    public void Bind<T>(CrystalTree<T> tree) => Bind(tree.Layout, tree);
    public void Bind(CrystalSplitter splitter) => Bind(splitter.Layout, splitter);
    public void Bind(CrystalButton button) => Bind(button.Layout, button.OnDraw, button, button);
    public void Bind(CrystalText text) => Bind(text.Layout, text.Draw, null, text);
    public void Bind(CrystalImage image) => Bind(image.Layout, image.Draw, null, image);

    private bool ContainsHost(CrystalLayoutHost host) => ReferenceEquals(this, host) ||
        bindings.Values.Any(binding => InputScope(binding.Source as ICrystal) is { } child && child.ContainsHost(host));

    private void Observe(ICrystalInvalidation? source, bool attach)
    {
        if (source is null) return;
        if (attach)
        {
            source.LayoutChanged += NotifyLayoutChanged;
            source.RedrawRequested += NotifyRedrawRequested;
        }
        else
        {
            source.LayoutChanged -= NotifyLayoutChanged;
            source.RedrawRequested -= NotifyRedrawRequested;
        }
    }

    public bool Unbind(ILayoutParticipant item)
    {
        if (!bindings.Remove(item, out var binding)) return false;
        try { Rebind(); }
        catch { bindings.Add(item, binding); throw; }
        Observe(binding.Source, false);
        if (ReferenceEquals(previousFocus, binding.Target)) previousFocus = null;
        return true;
    }

    /// <summary>Expires this host's plans when an application-owned sizing policy changes.</summary>
    public void InvalidateLayout()
    {
        participant.Invalidate();
        Unarrange(rememberFocus: true);
        NotifyLayoutChanged();
    }

    private IEnumerable<LayoutProposition> Suggest(LayoutParticipant owner, (float Width, float Height) offer,
        LayoutOrientation orientation)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        var inner = (offer.Width - 2 * padding.Width, offer.Height - 2 * padding.Height);
        if (inner.Item1 < 0 || inner.Item2 < 0) yield break;
        foreach (var plan in content.Suggest(inner, orientation))
        {
            var size = (Width: padding.Width + plan.Size.Width + padding.Width,
                Height: padding.Height + plan.Size.Height + padding.Height);
            if (size.Width <= offer.Width && size.Height <= offer.Height)
                yield return new(owner, size, plan.Presentation, plan.Orientation,
                    [new LayoutSlot(plan, (padding.Width, padding.Height))]);
        }
    }

    private void Arrange(LayoutProposition plan, (float X, float Y) origin)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (plan.Children.Count != 1 || !ReferenceEquals(plan.Children[0].Proposition.Participant, content))
            throw new ArgumentException("Expected a host plan with its content.", nameof(plan));
        if (!plan.IsCurrent) throw new InvalidOperationException("The content plan has expired. Negotiate again.");
        var slot = plan.Children[0];
        var next = new RectangleF(origin.X, origin.Y, plan.Size.Width, plan.Size.Height);
        if (!ReferenceEquals(accepted, plan))
        {
            var nextBindings = ResolveBindings(plan);
            new LayoutPlacement(slot.Proposition, slot.Offset).Arrange();
            accepted = plan;
            SetActive(nextBindings);
        }
        if (bounds.Location != next.Location)
        {
            interaction.CancelCapture();
            interaction.PointerLeave();
        }
        bounds = next;
        RefreshInteraction();
    }

    private Binding[] ResolveBindings(LayoutProposition? plan)
    {
        if (plan is null) return [];
        var result = new List<Binding>();
        var seen = new HashSet<ILayoutParticipant>(ReferenceEqualityComparer.Instance);
        Visit(plan.Children[0].Proposition);
        return result.ToArray();

        void Visit(LayoutProposition node)
        {
            if (bindings.TryGetValue(node.Participant, out var binding))
            {
                if (!seen.Add(node.Participant))
                    throw new InvalidOperationException("A bound participant can only occur once in a host plan.");
                result.Add(binding);
                return;
            }
            foreach (var child in node.Children) Visit(child.Proposition);
        }
    }

    private void Rebind()
    {
        SetActive(ResolveBindings(Accepted));
        RefreshInteraction();
    }

    private void SetActive(Binding[] next, bool rememberFocus = false)
    {
        var oldTargets = active.Where(b => b.Target is not null).Select(b => b.Target!);
        var nextTargets = next.Where(b => b.Target is not null).Select(b => b.Target!);
        if (!oldTargets.SequenceEqual(nextTargets, ReferenceEqualityComparer.Instance))
        {
            var last = interaction.Focused;
            foreach (var target in oldTargets) interaction.Remove(target);
            foreach (var target in nextTargets) interaction.Add(target);
            if (last is not null && nextTargets.Contains(last, ReferenceEqualityComparer.Instance) && Eligible(last))
                interaction.SetFocus(last);
            if (!rememberFocus && previousFocus is not null && !nextTargets.Contains(previousFocus, ReferenceEqualityComparer.Instance))
                previousFocus = null;
        }
        active = next;
        interaction.Refresh();
    }

    private void Unarrange(bool rememberFocus = false)
    {
        accepted = null;
        bounds = RectangleF.Empty;
        ClearLocalFocus();
        SetActive([], rememberFocus);
    }

    public void RefreshInteraction()
    {
        if (accepted is not null && Accepted is null) Unarrange(rememberFocus: true);
        if (!AcceptsInput)
        {
            ClearLocalFocus();
            return;
        }
        interaction.Refresh();
        if (focused && interaction.Focused is null) RestoreFocus();
    }

    public void SetFocus(bool value)
    {
        focused = value && !disposed;
        if (!focused || !AcceptsInput) ClearLocalFocus();
        else if (interaction.Focused is null) RestoreFocus();
    }

    private void ClearLocalFocus()
    {
        previousFocus = interaction.Focused ?? previousFocus;
        interaction.CancelCapture();
        interaction.SetFocus(null);
        interaction.PointerLeave();
    }

    private void RestoreFocus()
    {
        if (previousFocus is { } saved && FocusChild(saved)) return;
        MoveFocus(backwards: false);
    }

    public bool FocusChild(ICrystal target)
    {
        if (!focused || !AcceptsInput || !Eligible(target) || !active.Any(b => ReferenceEquals(b.Target, target)))
            return false;
        interaction.SetFocus(target);
        return true;
    }

    /// <summary>Moves inside this scope. A false result lets the parent continue traversal.</summary>
    public bool MoveFocus(bool backwards, bool wrap = false)
    {
        if (!focused || !AcceptsInput) return false;
        var current = interaction.Focused;
        if (MoveWithin(current, backwards)) return true;
        int step = backwards ? -1 : 1;
        int edge = backwards ? active.Length - 1 : 0;
        int start = current is null ? edge : Array.FindIndex(active, b => ReferenceEquals(b.Target, current)) + step;
        if (TryFocusFrom(start)) return true;
        return wrap && start != edge && TryFocusFrom(edge);

        bool TryFocusFrom(int index)
        {
            for (; index >= 0 && index < active.Length; index += step)
            {
                if (active[index].Target is not { } target || !FocusChild(target)) continue;
                EnterScope(target, backwards);
                return true;
            }
            return false;
        }
    }

    private static CrystalLayoutHost? InputScope(ICrystal? target) =>
        (target as ICrystalLayoutScope)?.InteractionScope;

    internal static ICrystal? LeafOf(ICrystal? target) => target is ICrystalCollectionFocusScope list
        ? list.FocusedLeaf ?? target : InputScope(target) is { } scope ? scope.FocusedLeaf : target;

    internal static bool MoveWithin(ICrystal? target, bool backwards) => target is ICrystalCollectionFocusScope list
        ? list.MoveFocus(backwards) : InputScope(target)?.MoveFocus(backwards) == true;

    internal static void EnterScope(ICrystal target, bool backwards)
    {
        if (target is ICrystalCollectionFocusScope list) list.FocusEdge(backwards);
        else InputScope(target)?.FocusEdge(backwards);
    }

    private void FocusEdge(bool backwards)
    {
        interaction.SetFocus(null);
        MoveFocus(backwards);
    }

    public void UpdatePointerOver(PointF? position)
    {
        if (AcceptsInput) interaction.Refresh(position is PointF point && Contains(point) ? point : null);
        else RefreshInteraction();
    }

    public void SetPointerOver(bool over) { if (!over) interaction.PointerLeave(); }
    public void CancelPointerCapture() => interaction.CancelCapture();
    /// <summary>Optional object-level contextual construction, after the hit or focused child remains unfulfilled.</summary>
    public Func<PointF?, CrystalContextRequest?>? ContextMenuProvider { get; set; }

    /// <summary>Optional contextual fulfillment for eligible descendant elements.
    /// The nearest supplying host has priority; a null result delegates farther out.</summary>
    public CrystalContextFallback? ContextFallbackProvider { get; set; }

    public CrystalContextRequest? GetContextRequest(PointF? position) => ResolveContext(position, null).Request;

    public CrystalContextResolution ResolveContext(PointF? position, CrystalContextFallback? fallback)
    {
        if (!AcceptsInput || (position is { } point && !Contains(point))) return default;
        var child = position is { } p ? interaction.TargetAt(p) : FocusedChild;
        var local = ContextFallbackProvider;
        CrystalContextFallback? inherited = local is null && fallback is null ? null : (target, at) =>
        {
            var offered = local?.Invoke(target, at) ?? fallback?.Invoke(target, at);
            return offered is null ? null : offered with
            {
                IsCurrent = () => AcceptsInput && ReferenceEquals(ContextFallbackProvider, local) && offered.Current
            };
        };
        if (child is not null)
        {
            var result = CrystalContextRequest.From(child, position, inherited);
            if (result.Declined) return result;
            if (result.Request is { } request)
            {
                var original = child.Bounds;
                return new(request.Through(child,
                    () => AcceptsInput && child.Bounds == original && Eligible(child) &&
                        active.Any(b => ReferenceEquals(b.Target, child)),
                    () => FocusChild(child)));
            }
        }
        if (ContextMenuProvider is not { } provider || provider(position) is not { } own) return default;
        return new(own with { IsCurrent = () => AcceptsInput && ReferenceEquals(ContextMenuProvider, provider) && own.Current });
    }

    public void PointerDown(PointF position, CrystalMouseButton button) => PointerDown(position, button, false, false);

    public void PointerDown(PointF position, CrystalMouseButton button, bool shift, bool control)
    {
        if (AcceptsInput && Contains(position)) interaction.PointerDown(position.X, position.Y, button, shift, control);
    }
    public void PointerMove(PointF position)
    {
        if (AcceptsInput) interaction.PointerMove(position.X, position.Y, Contains(position));
        else RefreshInteraction();
    }
    public void PointerUp(PointF position, CrystalMouseButton button)
    {
        if (AcceptsInput) interaction.PointerUp(position.X, position.Y, button, Contains(position));
        else RefreshInteraction();
    }
    public bool HandleTab(bool shift) => FocusedChild is not null && interaction.HandleTab(shift);

    public void KeyDown(KeyCode key, bool shift, bool control)
    {
        if (FocusedChild is not null) interaction.KeyDown(key, shift, control);
    }
    public void KeyUp(KeyCode key) { if (FocusedChild is not null) interaction.KeyUp(key); }
    public void TextInput(string text) { if (FocusedChild is not null) interaction.TextInput(text); }
    public void OnIdle(double timeSeconds)
    {
        if (Visible && Accepted is not null) interaction.OnIdle(timeSeconds);
        if (interaction.Focused is { } child && !Eligible(child))
        {
            RefreshInteraction();
            NotifyRedrawRequested();
        }
        else interaction.ReconcilePointer();
    }

    public void OnDraw(SKCanvas canvas)
    {
        if (disposed || !Visible || Accepted is null) return;
        Isolate(canvas, () =>
        {
            if (DrawFrame is { } draw) Isolate(canvas, () => draw(canvas, this));
            else PaintFrame(canvas);
            canvas.Translate(bounds.X, bounds.Y);
            if (ClipContent) canvas.ClipRect(SKRect.Create(bounds.Width, bounds.Height));
            foreach (var binding in active)
                if (binding.Draw is { } drawContent) Isolate(canvas, () => drawContent(canvas));
        });
    }

    private void PaintFrame(SKCanvas canvas)
    {
        if (Background.Alpha == 0 && (Border.Alpha == 0 || BorderThickness <= 0)) return;
        var rect = SKRect.Create(bounds.X, bounds.Y, bounds.Width, bounds.Height);
        float radius = Math.Min(CornerRadius, Math.Min(rect.Width, rect.Height) / 2);
        using var paint = new SKPaint { Color = Background, IsAntialias = true };
        if (Background.Alpha != 0) canvas.DrawRoundRect(rect, radius, radius, paint);
        if (BorderThickness <= 0 || Border.Alpha == 0) return;
        float inset = BorderThickness / 2;
        rect.Inflate(-inset, -inset);
        if (rect.IsEmpty) return;
        paint.Style = SKPaintStyle.Stroke;
        paint.StrokeWidth = BorderThickness;
        paint.Color = Border;
        canvas.DrawRoundRect(rect, Math.Max(0, radius - inset), Math.Max(0, radius - inset), paint);
    }

    private static void Isolate(SKCanvas canvas, Action draw)
    {
        int saved = canvas.Save();
        try { draw(); }
        finally { canvas.RestoreToCount(saved); }
    }

    private bool Contains(PointF position) => new RectangleF(0, 0, bounds.Width, bounds.Height).Contains(position);

    private static bool Eligible(ICrystal target) => target.Bounds.Width > 0 && target.Bounds.Height > 0 &&
        (target is not ICrystalInteractionTarget advanced || advanced.AcceptsInput);

    private static void Measure(float value, string parameter)
    {
        if (!float.IsFinite(value) || value < 0) throw new ArgumentOutOfRangeException(parameter);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        participant.Invalidate();
        Unarrange();
        foreach (var binding in bindings.Values) Observe(binding.Source, false);
        bindings.Clear();
        StopObservingCursor();
        cursor.Dispose();
        var listeners = cursorChanged;
        cursorChanged = null;
        listeners?.Invoke();
        previousFocus = null;
        NotifyLayoutChanged();
    }

    private sealed record Binding(Action<SKCanvas>? Draw, ICrystal? Target, ICrystalInvalidation? Source);
}
