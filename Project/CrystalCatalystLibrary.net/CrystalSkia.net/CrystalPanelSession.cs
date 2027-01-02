using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using SkiaSharp;

namespace CrystalSkia.net;

/// <summary>Managed hosting state. Native callbacks supply client geometry, input, redraw scheduling and presentation.</summary>
internal sealed class CrystalPanelSession : IDisposable
{
    private readonly ICrystalPanel panel;
    private readonly CrystalLayoutHost root;
    private readonly CrystalPanelWindowOptions options;
    private readonly bool ownsPanel;
    private readonly Action queueFrame;
    private readonly Action<SKBitmap> present;
    private readonly Action? releaseNativeCapture;
    private readonly CrystalCursorPresentation? cursorPresentation;
    private readonly CrystalInteraction input = new();
    private readonly CrystalContextualPopup context = new();
    private readonly HashSet<CrystalMouseButton> contextualPresses = [];
    internal CrystalContextualPopup ContextualPopup => context;
    private readonly Func<ICrystalCursor?> resolveCursor;
    private readonly HashSet<KeyCode> modifiers = [];
    private SKBitmap? frame;
    private SKCanvas? canvas;
    private bool layoutPending = true;
    private bool frameQueued;
    private bool disposed;
    private bool idling, negotiatingClose;
    internal bool IsNegotiatingClose => negotiatingClose;
    private bool sizeInitialized;
    private (int Width, int Height, double Deadline, double TimeoutAt)? pendingResize;
    internal LayoutProposition? Accepted { get; private set; }

    internal CrystalPanelSession(ICrystalPanel panel, bool ownsPanel, CrystalPanelWindowOptions options,
        Action queueFrame, Action<SKBitmap> present, Action? releaseNativeCapture = null,
        CrystalCursorPresentation? cursorPresentation = null)
    {
        this.panel = panel;
        this.options = options;
        this.ownsPanel = ownsPanel;
        this.queueFrame = queueFrame;
        this.present = present;
        this.releaseNativeCapture = releaseNativeCapture;
        this.cursorPresentation = cursorPresentation;
        resolveCursor = ResolveCursor;
        root = panel.Host;
        input.Add(root);
        root.LayoutChanged += RequestLayout;
        root.RedrawRequested += RequestRedraw;
        panel.LayoutChanged += RequestLayout;
        panel.RedrawRequested += RequestRedraw;
    }

    internal void Resize(int width, int height, double time = 0)
    {
        if (disposed) return;
        if (frame is { } old && old.Width == width && old.Height == height)
        {
            if (pendingResize is null) return;
            pendingResize = null;
            RequestRedraw();
            return;
        }

        bool defer = sizeInitialized && width > 0 && height > 0 && options.ResizeDebounce > TimeSpan.Zero;
        if (defer)
        {
            var previous = pendingResize;
            double timeoutAt = previous?.TimeoutAt ?? (options.ResizeDebounceTimeout == TimeSpan.Zero
                ? double.PositiveInfinity
                : time + options.ResizeDebounceTimeout.TotalSeconds);
            double deadline = Math.Min(time + options.ResizeDebounce.TotalSeconds, timeoutAt);
            pendingResize = (width, height, deadline, timeoutAt);
            if (previous is null) SuspendPointerRouting();
            // A stream of native events may keep the window loop from reaching idle.
            if (previous is { } resize && time >= resize.Deadline)
                CommitPendingResize();
            return;
        }

        pendingResize = null;
        if (sizeInitialized) SuspendPointerRouting();
        if (!disposed) ApplySize(width, height);
    }

    private void SuspendPointerRouting()
    {
        context.Close();
        contextualPresses.Clear();
        input.CancelCapture();
        releaseNativeCapture?.Invoke();
        input.PointerLeave();
        ReconcileCursor();
    }

    private void ApplySize(int width, int height)
    {
        sizeInitialized = true;
        ReleaseFrame();
        frameQueued = false;
        if (width > 0 && height > 0)
        {
            frame = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
            canvas = new SKCanvas(frame);
        }
        Negotiate();
        RequestRedraw();
    }

    internal void RequestLayout()
    {
        context.Close();
        layoutPending = true;
        RequestRedraw();
    }

    internal void RequestRedraw()
    {
        if (disposed || pendingResize is not null || frame is null || frameQueued) return;
        frameQueued = true;
        queueFrame();
    }

    internal void Relocate()
    {
        if (disposed || pendingResize is not null) return;
        if (layoutPending || Accepted is { IsCurrent: false }) Negotiate();
        else Place();
        RequestRedraw();
    }

    internal void FocusRoot()
    {
        if (!disposed) input.SetFocus(root);
    }

    private RectangleF Offer()
    {
        var margins = options.Margins;
        return new RectangleF(margins.Left, margins.Top,
            Math.Max(0, (frame?.Width ?? 0) - margins.Left - margins.Right),
            Math.Max(0, (frame?.Height ?? 0) - margins.Top - margins.Bottom));
    }

    private void Negotiate()
    {
        layoutPending = false;
        Accepted = null;
        var offer = Offer();
        if (frame is not null && offer.Width > 0 && offer.Height > 0)
        {
            var candidates = root.Layout.Suggest((offer.Width, offer.Height)).Where(plan => plan.IsCurrent);
            if (options.SelectProposition is { } select)
            {
                var offered = candidates.ToArray();
                var selected = select(Array.AsReadOnly(offered));
                if (selected is not null && (!offered.Contains(selected) || !selected.IsCurrent))
                    throw new InvalidOperationException("SelectProposition must return a current proposition from the offer.");
                Accepted = selected;
            }
            else Accepted = candidates.FirstOrDefault();
        }
        Place();
    }

    private void Place()
    {
        if (Accepted is not { } plan) root.Bounds = RectangleF.Empty;
        else
        {
            var offer = Offer();
            var origin = options.PlaceRoot?.Invoke(plan, offer) ?? offer.Location;
            new LayoutPlacement(plan, (origin.X, origin.Y)).Arrange();
        }
        input.Refresh();
        ReconcileCursor();
    }

    internal void Draw()
    {
        frameQueued = false;
        if (disposed || pendingResize is not null || canvas is null) return;
        if (layoutPending || Accepted is { IsCurrent: false }) Negotiate();
        if (disposed || pendingResize is not null || canvas is not { } drawing || frame is not { } bitmap) return;
        drawing.Clear(options.Background);
        var size = new Size(bitmap.Width, bitmap.Height);
        InvokeDraw(options.BeforeDraw);
        root.OnDraw(drawing);
        InvokeDraw(options.AfterDraw);
        context.OnDraw(drawing);
        drawing.Flush();
        present(bitmap);

        void InvokeDraw(Action<SKCanvas, Size>? callback)
        {
            if (callback is null) return;
            int saved = drawing.Save();
            try { callback(drawing, size); }
            finally { drawing.RestoreToCount(saved); }
        }
    }

    internal bool PointerDown(int x, int y, CrystalMouseButton button)
    {
        if (disposed || !Inside(x, y)) return false;
        contextualPresses.Remove(button);
        var point = new PointF(x, y);
        // Use the session's modifier state, not the previous focused target's.
        // Alt/AltGr and other modifier combinations are not list choice gestures.
        bool shift = !OtherModifier && Shift;
        bool control = !OtherModifier && Control;
        if (context.PointerDown(point, button, shift, control) ||
            (button == CrystalMouseButton.Right && TryContext(point)))
        {
            contextualPresses.Add(button);
            RequestRedraw();
            return context.IsVisible && button == CrystalMouseButton.Left;
        }
        input.PointerDown(x, y, button, shift, control);
        ReconcileCursor();
        RequestRedraw();
        return button == CrystalMouseButton.Left && input.Focused == root && root.Bounds.Contains(x, y);
    }

    internal void PointerMove(int x, int y)
    {
        if (disposed || pendingResize is not null) return;
        if (context.Refresh()) context.PointerMove(new(x, y));
        else if (!contextualPresses.Contains(CrystalMouseButton.Left)) input.PointerMove(x, y, Inside(x, y));
        ReconcileCursor();
        RequestRedraw();
    }

    internal void PointerUp(int x, int y, CrystalMouseButton button)
    {
        if (disposed || pendingResize is not null) return;
        if (contextualPresses.Remove(button) || context.Refresh())
            context.PointerUp(new(x, y), button);
        else input.PointerUp(x, y, button, Inside(x, y));
        ReconcileCursor();
        RequestRedraw();
    }

    internal void PointerLeave()
    {
        if (disposed) return;
        context.PointerLeave();
        input.PointerLeave();
        ReconcileCursor();
        RequestRedraw();
    }

    internal void FocusLost()
    {
        if (disposed) return;
        modifiers.Clear();
        context.Close();
        contextualPresses.Clear();
        input.SetFocus(null);
        PointerLeave();
    }

    internal void CancelCapture()
    {
        if (disposed) return;
        context.Close();
        contextualPresses.Clear();
        input.CancelCapture();
        ReconcileCursor();
        RequestRedraw();
    }

    internal void KeyDown(KeyCode key)
    {
        if (disposed) return;
        // Windows AltGr printable input is explicitly tagged by the native
        // translator. It is text, not an application accelerator.
        if (((int)key & unchecked((int)0xff000000)) == 0x02000000)
        {
            if (System.Text.Rune.TryCreate((int)key & 0x00ffffff, out var rune) &&
                !System.Text.Rune.IsControl(rune)) TextInput(rune.ToString());
            return;
        }
        if (IsModifier(key))
        {
            modifiers.Add(key);
            return;
        }

        bool shift = Shift;
        bool control = Control;
        bool other = OtherModifier;
        if (control && (int)key is >= 'A' and <= 'Z') key = (KeyCode)((int)key + 'a' - 'A');
        if (context.IsVisible)
        {
            // Consume a key aimed at an overlay even if its owner is withdrawn
            // during revalidation; do not redirect it to an unrelated command.
            if (!other) context.KeyDown(key, shift, control);
            else context.Refresh();
        }
        else if (!other && !control && (key == KeyCode.Menu || (shift && key == KeyCode.F10)) &&
            TryContext(null)) { }
        else if (!other && root.FocusedLeaf is ICrystalShortcutTarget target && target.ClaimsShortcut(key, shift, control))
        {
            input.KeyDown(key, shift, control);
        }
        else if (options.HandleCommand?.Invoke(new(key, shift, control, other)) != true && !other && !disposed)
        {
            if (key == KeyCode.Tab && !control)
            {
                if (!input.HandleTab(shift) && !disposed)
                {
                    if (input.Focused is null)
                    {
                        input.SetFocus(root);
                        if (shift) root.MoveFocus(backwards: true, wrap: true);
                    }
                    else root.MoveFocus(shift, wrap: true);
                }
            }
            else
            {
                input.KeyDown(key, shift, control);
            }
        }
        ReconcileCursor();
        RequestRedraw();
    }

    internal void KeyUp(KeyCode key)
    {
        if (disposed) return;
        if (((int)key & unchecked((int)0xff000000)) == 0x02000000) return;
        modifiers.Remove(key);
        if (context.IsVisible) context.KeyUp(key);
        else input.KeyUp(key);
        ReconcileCursor();
        RequestRedraw();
    }

    internal void TextInput(string value)
    {
        if (disposed) return;
        if (context.IsVisible) context.TextInput(value);
        else input.TextInput(value);
        ReconcileCursor();
        RequestRedraw();
    }

    internal void Idle(double time)
    {
        if (disposed || idling) return;
        idling = true;
        try
        {
            if (pendingResize is { } resize && time >= resize.Deadline) CommitPendingResize();
            if (disposed) return;
            input.OnIdle(time);
            if (disposed) return;
            panel.AfterIdle();
            bool wasVisible = context.IsVisible;
            context.OnIdle(time);
            if (wasVisible) RequestRedraw();
            if (disposed) return;
            if (cursorPresentation is null) input.ReconcilePointer();
            else cursorPresentation.Reconcile(resolveCursor, time);
        }
        finally { idling = false; }
    }

    internal void ReconcileCursor()
    {
        if (!disposed) cursorPresentation?.Reconcile(resolveCursor);
    }

    private ICrystalCursor? ResolveCursor()
    {
        if (disposed) return null;
        input.ReconcilePointer();
        return disposed || context.Refresh() ? null : input.ResolveCursor();
    }

    private void CommitPendingResize()
    {
        if (disposed || pendingResize is not { } resize) return;
        pendingResize = null;
        ApplySize(resize.Width, resize.Height);
    }

    internal bool CanClose()
    {
        if (disposed || negotiatingClose) return false;
        negotiatingClose = true;
        try { return panel.OnCloseRequested() && !disposed; }
        finally { negotiatingClose = false; }
    }

    internal void Status(string message)
    {
        if (disposed) return;
        panel.ShowStatus(message);
        RequestRedraw();
    }

    private bool TryContext(PointF? point)
    {
        if (frame is not { } bitmap || layoutPending || root.Accepted is null ||
            (point is { } p && !root.Bounds.Contains(p))) return false;
        var resolution = CrystalContextRequest.From(root, point, null);
        if (resolution.Declined) return true;
        if (resolution.Request is not { } request) return false;
        var original = root.Bounds;
        var routed = request.Through(root, () => root.AcceptsInput && root.Bounds == original && !disposed,
            () => input.SetFocus(root));
        input.CancelCapture();
        releaseNativeCapture?.Invoke();
        input.PointerLeave();
        return context.Show(routed, new(0, 0, bitmap.Width, bitmap.Height));
    }

    private bool Inside(int x, int y) => pendingResize is null && frame is { } bitmap &&
        x >= 0 && y >= 0 && x < bitmap.Width && y < bitmap.Height;

    private bool Shift => modifiers.Contains(KeyCode.Shift_Left) || modifiers.Contains(KeyCode.Shift_Right);
    private bool Control => modifiers.Contains(KeyCode.Control_Left) || modifiers.Contains(KeyCode.Control_Right);
    private bool OtherModifier => modifiers.Any(k => k is not (KeyCode.Shift_Left or KeyCode.Shift_Right or KeyCode.Control_Left or KeyCode.Control_Right));

    private static bool IsModifier(KeyCode key) => key is KeyCode.Shift_Left or KeyCode.Shift_Right
        or KeyCode.Control_Left or KeyCode.Control_Right or KeyCode.Alt_Left or KeyCode.Alt_Right
        or KeyCode.Super_Left or KeyCode.Super_Right or KeyCode.Meta_Left or KeyCode.Meta_Right;

    private void ReleaseFrame()
    {
        canvas?.Dispose();
        frame?.Dispose();
        canvas = null;
        frame = null;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        pendingResize = null;
        root.LayoutChanged -= RequestLayout;
        root.RedrawRequested -= RequestRedraw;
        panel.LayoutChanged -= RequestLayout;
        panel.RedrawRequested -= RequestRedraw;
        try { context.Dispose(); }
        finally
        {
            try { cursorPresentation?.Dispose(); }
            finally { ReleaseContent(); }
        }
    }

    private void ReleaseContent()
    {
        try { input.Remove(root); }
        finally
        {
            Accepted = null;
            ReleaseFrame();
            if (ownsPanel) panel.Dispose();
        }
    }
}
