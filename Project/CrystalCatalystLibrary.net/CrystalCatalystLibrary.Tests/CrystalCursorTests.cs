using System.Drawing;
using System.Runtime.InteropServices;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using CrystalSkia.net;
using Xunit;

namespace CrystalCatalystLibrary.Tests;

public sealed class CrystalCursorTests
{
    [Fact]
    public void EditorRegionsResolveBorrowedCursorsAndFollowCaptureAndVisibility()
    {
        using var vertical = new CursorProbe(CrystalCursorKind.Custom);
        using var replacement = new CursorProbe(CrystalCursorKind.Custom);
        using var horizontal = new CursorProbe(CrystalCursorKind.Standard);
        var textCursor = new StandardCrystalCursor(CrystalCursor.Text);
        using var editor = new CrystalTextEditor(new RectangleF(0, 0, 200, 100))
        {
            Padding = new SizeF(5, 5),
            MultiLine = true,
            Text = string.Join('\n', Enumerable.Repeat(new string('W', 70), 20)),
            Cursor = textCursor,
            HorizontalScrollBarCursor = horizontal,
            VerticalScrollBarCursor = vertical
        };
        _ = editor.ScrollOffset;
        var router = new CrystalInteraction();
        router.Add(editor);
        ICrystalCursor? notified = null;
        editor.CursorChanged += () => notified = editor.ResolveCursor();
        router.PointerMove(10, 10);
        Assert.Same(textCursor, router.ResolveCursor());
        router.PointerMove(30, 95);
        Assert.Same(horizontal, router.ResolveCursor());
        Assert.Same(horizontal, notified);
        router.PointerMove(195, 30);
        Assert.Same(vertical, router.ResolveCursor());
        router.PointerDown(195, 30, CrystalMouseButton.Left);
        router.PointerMove(30, 95);
        Assert.Same(vertical, router.ResolveCursor());

        editor.VerticalScrollBarCursor = replacement;
        Assert.Same(replacement, notified);
        Assert.Equal(0, vertical.Subscribers);
        notified = null;
        replacement.Change();
        Assert.Same(replacement, notified);
        router.PointerUp(30, 95, CrystalMouseButton.Left);
        Assert.Same(horizontal, router.ResolveCursor());
        editor.HorizontalScrollBarCursor = InheritedCrystalCursor.Instance;
        Assert.Same(textCursor, router.ResolveCursor());
        router.PointerMove(195, 30);
        Assert.Same(replacement, router.ResolveCursor());
        editor.Text = "";
        _ = editor.ScrollOffset;
        Assert.Same(textCursor, notified);
        Assert.Same(textCursor, router.ResolveCursor());

        editor.Dispose();
        Assert.Null(notified);
        Assert.Equal(0, replacement.Subscribers);
        Assert.False(replacement.Freed);
    }

    [Fact]
    public void SplitterReleasesBorrowedAnimatedProviderOnReplacementAndRemoval()
    {
        using var first = new CursorProbe(CrystalCursorKind.Custom);
        using var second = new CursorProbe(CrystalCursorKind.Custom);
        using var splitter = new CrystalSplitter(new CrystalSplitter.Pane(new LayoutChild(Fill())),
            new CrystalSplitter.Pane(new LayoutChild(Fill()))) { HorizontalDividerCursor = first };
        using var root = new CrystalLayoutHost(splitter.Layout);
        root.Bind(splitter);
        var plan = root.Layout.Suggest((208, 100)).Single();
        root.Layout.Arrange(plan, (0, 0));
        var router = new CrystalInteraction();
        using var presentation = CreatePresentation(_ => { }, (_, _, _) => { });
        router.Add(root);
        router.CursorChanged += () => presentation.Reconcile(router.ResolveCursor);
        router.PointerMove(102, 30);
        router.PointerDown(102, 30, CrystalMouseButton.Left);
        router.PointerMove(150, 30);
        presentation.Reconcile(router.ResolveCursor, 2);
        Assert.Equal(1, first.Activations);
        Assert.True(first.Ticks > 0);
        Assert.True(splitter.IsDragging);

        splitter.HorizontalDividerCursor = second;
        Assert.Equal(1, first.Deactivations);
        Assert.Equal(0, first.Subscribers);
        Assert.Equal(1, second.Activations);
        Assert.True(plan.IsCurrent);
        router.Remove(root);
        Assert.Equal(1, second.Deactivations);
        Assert.Equal(0, second.Subscribers);
        Assert.False(splitter.IsDragging);
        Assert.False(first.Freed);
        Assert.False(second.Freed);

        static LayoutParticipant Fill() =>
            new((owner, offer, _) => [new(owner, offer, "Fill")], (_, _) => { });
    }

    [Fact]
    public void HierarchyTracksLeafIdentityAndStationaryChangesWithoutRedrawing()
    {
        using var rootCursor = new CursorProbe(CrystalCursorKind.Custom);
        using var childCursor = new CursorProbe(CrystalCursorKind.None);
        using var second = new CursorProbe(CrystalCursorKind.Custom);
        var first = new Target(childCursor);
        var arrow = new Target(new StandardCrystalCursor(CrystalCursor.Arrow));
        using var panel = new Panel(first, arrow);
        panel.Nested.Cursor = rootCursor;
        var applied = new List<(IntPtr, byte)>();
        var standard = new List<CrystalCursor>();
        int redraws = 0;
        var cursors = CreatePresentation(standard.Add,
            (pixels, _, _) => applied.Add((pixels.pix_data, Marshal.ReadByte(pixels.pix_data))));
        using var session = new CrystalPanelSession(panel, false, new(), () => redraws++, _ => { },
            cursorPresentation: cursors);
        session.Resize(110, 80);
        session.Draw();
        Assert.Empty(applied);
        Assert.Empty(standard);

        session.PointerMove(5, 5);
        Assert.Equal(1, rootCursor.Realizations);
        Assert.Equal(1, rootCursor.Activations);
        Assert.Equal(0, childCursor.Realizations);
        Assert.True(childCursor.Subscribers > 0); // None is observed too.
        childCursor.Kind = CrystalCursorKind.Custom;
        childCursor.Change();
        session.Idle(1);
        Assert.Equal(1, childCursor.Realizations);
        Assert.Equal(1, rootCursor.Deactivations);
        Assert.Equal(1, childCursor.Activations);
        session.Draw();
        int baselineRedraws = redraws;

        rootCursor.Change(); // Child overrides it.
        session.Idle(2);
        Assert.Equal(2, applied.Count);
        first.Idle = childCursor.Change;
        session.Idle(3);
        first.Idle = null;
        Assert.Equal(baselineRedraws, redraws);
        Assert.Equal(applied[1].Item1, applied[2].Item1);
        Assert.NotEqual(applied[1].Item2, applied[2].Item2);

        first.Provider = second; // Same kind, different leaf under unchanged host.
        session.Idle(4);
        Assert.Equal(1, second.Realizations);
        Assert.Equal(0, childCursor.Subscribers);

        session.PointerMove(26, 5);
        Assert.Equal(new[] { CrystalCursor.Arrow }, standard);
        session.PointerMove(27, 5);
        Assert.Single(standard);
        session.PointerMove(5, 5);
        Assert.Equal(2, second.Realizations);
        second.Kind = CrystalCursorKind.None;
        second.Change();
        session.Idle(5);
        Assert.Equal(2, rootCursor.Realizations);
        Assert.Equal(2, rootCursor.Activations);
        session.PointerLeave();
        Assert.Equal(new[] { CrystalCursor.Arrow, CrystalCursor.Default }, standard);
        Assert.Equal(0, rootCursor.Subscribers);
        Assert.Equal(0, second.Subscribers);
        Assert.False(rootCursor.Freed);
        Assert.False(second.Freed);
    }

    [Fact]
    public void CaptureRetainsTheCursorAcrossOtherControlsAndExit()
    {
        using var drag = new CursorProbe(CrystalCursorKind.Custom);
        var first = new Target(drag);
        var second = new Target(new StandardCrystalCursor(CrystalCursor.Hand));
        using var panel = new Panel(first, second);
        var standard = new List<CrystalCursor>();
        var cursor = CreatePresentation(standard.Add, (_, _, _) => { });
        using var session = new CrystalPanelSession(panel, false, new(), () => { }, _ => { },
            cursorPresentation: cursor);
        session.Resize(100, 60);
        session.PointerMove(5, 5);
        Assert.True(session.PointerDown(5, 5, CrystalMouseButton.Left));
        session.PointerMove(28, 5);
        session.PointerLeave();
        Assert.Empty(standard);
        Assert.Equal(1, drag.Realizations);
        Assert.Equal(1, drag.Activations);
        Assert.Equal(0, drag.Deactivations);
        drag.Change();
        session.Idle(1);
        Assert.Equal(2, drag.Realizations);
        session.PointerUp(28, 5, CrystalMouseButton.Left);
        Assert.Equal(CrystalCursor.Hand, Assert.Single(standard));
        Assert.Equal(1, drag.Deactivations);

        session.PointerDown(5, 5, CrystalMouseButton.Left);
        session.PointerMove(28, 5);
        session.CancelCapture();
        Assert.Equal(CrystalCursor.Hand, standard[^1]);
        session.PointerMove(5, 5);
        panel.Nested.Visible = false;
        session.Idle(2);
        Assert.Equal(CrystalCursor.Default, standard[^1]);
        Assert.Equal(0, drag.Subscribers);
    }

    [Fact]
    public void PositionUpdatesDoNotRepeatLegacyHoverAndEligibilityRefreshesInPlace()
    {
        using var custom = new CursorProbe(CrystalCursorKind.Custom);
        var under = new Target(new StandardCrystalCursor(CrystalCursor.Crosshair));
        var over = new Target(custom);
        var router = new CrystalInteraction();
        router.Add(under);
        router.Add(over);
        over.Moved = point => { if (point.X >= 8) custom.Change(); };
        var cursor = CreatePresentation(_ => { }, (_, _, _) => { });
        using var dispose = cursor;
        router.PointerMove(3, 4);
        cursor.Reconcile(router.ResolveCursor);
        router.PointerMove(6, 4);
        cursor.Reconcile(router.ResolveCursor);
        Assert.Equal(1, custom.Realizations);
        router.PointerMove(9, 4);
        cursor.Reconcile(router.ResolveCursor);
        Assert.Equal(2, custom.Realizations);
        Assert.Equal(new[] { true }, over.Hover);
        Assert.Equal(new PointF(9, 4), over.LocalPosition);

        over.Enabled = false;
        router.ReconcilePointer();
        Assert.Same(under.Provider, router.ResolveCursor());
        Assert.Equal(new[] { true, false }, over.Hover);
        over.Enabled = true;
        over.Bounds = new RectangleF(30, 0, 20, 20);
        router.Refresh();
        Assert.Same(under.Provider, router.ResolveCursor());
        router.Refresh(new PointF(35, 5));
        Assert.Same(custom, router.ResolveCursor());
        router.Remove(over);
        cursor.Reconcile(router.ResolveCursor);
        Assert.Null(router.ResolveCursor());
        Assert.Equal(0, custom.Subscribers);
    }

    [Fact]
    public void ExistingControlsBorrowProvidersAndDetachOnReplacement()
    {
        using var first = new CursorProbe(CrystalCursorKind.Custom);
        using var second = new CursorProbe(CrystalCursorKind.Standard);
        using var button = new CrystalButton();
        int notifications = 0;
        button.CursorChanged += () => notifications++;
        button.Cursor = first;
        Assert.Same(first, button.ResolveCursor());
        Assert.Equal(1, first.Subscribers);
        button.Cursor = second;
        first.Change();
        Assert.Equal(2, notifications);
        Assert.Equal(0, first.Subscribers);
        Assert.Equal(1, second.Subscribers);
        second.Kind = CrystalCursorKind.None;
        second.Change();
        Assert.Null(button.ResolveCursor());
        button.Cursor = null;
        Assert.Equal(4, notifications);
        Assert.Equal(0, second.Subscribers);
        Assert.False(first.Freed);
        Assert.False(second.Freed);
    }

    [Fact]
    public void PresenterNeverDisposesBorrowedPixelsEvenWhenApplicationThrows()
    {
        using var provider = new CursorProbe(CrystalCursorKind.Custom);
        bool fail = true;
        using var presentation = CreatePresentation(_ => { }, (pix, x, y) =>
        {
            Assert.Equal((1, 0), (x, y));
            Assert.True(pix);
            if (fail) throw new InvalidOperationException("native error");
        });
        Assert.Throws<InvalidOperationException>(() => presentation.Reconcile(() => provider));
        Assert.False(provider.Freed);
        fail = false;
        presentation.Reconcile(() => provider);
        provider.Change();
        presentation.Reconcile(() => provider);
        Assert.Equal(3, provider.Realizations);
        Assert.False(provider.Freed);
        presentation.Dispose();
        Assert.Equal(0, provider.Subscribers);
        Assert.False(provider.Freed);
    }

    [Fact]
    public void SharedProviderTicksOncePerIdleAndOnlyInvalidationAppliesANewFrame()
    {
        using var backing = new CursorProbe(CrystalCursorKind.Custom);
        var events = new List<string>();
        var ticks = new List<double>();
        var transitions = new List<double>();
        double uptime = 0.75;
        var pointers = new List<IntPtr>();
        bool animate = false;
        CrystalPanelSession? session = null;
        var cursor = new CustomCrystalCursor(() =>
        {
            events.Add("realize");
            return backing.GetCustomCursor();
        })
        {
            OnCursorActivated = (self, time) =>
            {
                events.Add("activate");
                transitions.Add(time);
                self.Invalidate();
            },
            OnCursorDeactivated = (_, time) =>
            {
                events.Add("deactivate");
                transitions.Add(time);
            },
            OnCursorTick = (self, time) =>
            {
                ticks.Add(time);
                session!.Idle(time); // An idle callback cannot reenter this cycle.
                if (animate) self.Invalidate();
            }
        };
        var first = new Target(cursor);
        var second = new Target(cursor);
        using var panel = new Panel(first, second);
        int redraws = 0;
        using var presenter = CreatePresentation(_ => { }, (pix, _, _) => pointers.Add(pix.pix_data), () => uptime);
        using (session = new CrystalPanelSession(panel, false, new(), () => redraws++, _ => { },
                   cursorPresentation: presenter))
        {
            session.Resize(100, 60);
            session.PointerMove(5, 5);
            Assert.Equal(new[] { "activate", "realize" }, events);
            session.PointerMove(26, 5);
            session.Draw();
            int baselineRedraws = redraws;

            session.Idle(1.25);
            Assert.Single(pointers);
            animate = true;
            session.Idle(2.5);
            Assert.Equal(new[] { 1.25, 2.5 }, ticks);
            Assert.Equal(baselineRedraws, redraws);
            Assert.Equal(2, pointers.Count);
            Assert.Equal(pointers[0], pointers[1]);
            Assert.Equal(new[] { "activate", "realize", "realize" }, events);

            uptime = 2.75;
            session.Dispose();
            session.Idle(3);
        }
        Assert.Equal("deactivate", events[^1]);
        Assert.Equal(new[] { 0.75, 2.75 }, transitions);
        Assert.Single(events, value => value == "deactivate");
        Assert.Equal(2, ticks.Count);
        Assert.False(backing.Freed);
    }

    [Fact]
    public void DistinctStandardProvidersHaveIndependentLifecyclesEvenWithIdenticalNativeValues()
    {
        using var first = new CursorProbe(CrystalCursorKind.Standard);
        using var second = new CursorProbe(CrystalCursorKind.Standard);
        var native = new List<CrystalCursor>();
        using var presentation = CreatePresentation(native.Add, (_, _, _) => { });

        presentation.Reconcile(() => first);
        presentation.Reconcile(() => second);
        Assert.Equal(CrystalCursor.Hand, Assert.Single(native));
        Assert.Equal(1, first.Activations);
        Assert.Equal(1, first.Deactivations);
        Assert.Equal(0, first.Subscribers);
        Assert.Equal(1, second.Activations);

        presentation.Dispose();
        presentation.Dispose();
        Assert.Equal(1, second.Deactivations);
        Assert.Equal(0, second.Subscribers);
    }

    [Fact]
    public void LifecycleAndTickCallbacksCanRedirectSelectionBeforeFrameRealization()
    {
        using var skipped = new CursorProbe(CrystalCursorKind.Custom);
        using var first = new CursorProbe(CrystalCursorKind.Custom);
        using var second = new CursorProbe(CrystalCursorKind.Custom);
        using var last = new CursorProbe(CrystalCursorKind.Custom);
        ICrystalCursor? selection = skipped;
        skipped.Activated = () => selection = first;
        first.Tick = _ => selection = second;
        first.Deactivated = () => selection = last;
        int applications = 0;
        using var presentation = CreatePresentation(_ => { }, (_, _, _) => applications++);

        presentation.Reconcile(() => selection, 2);
        Assert.Equal(1, skipped.Activations);
        Assert.Equal(1, skipped.Deactivations);
        Assert.Equal(1, first.Activations);
        Assert.Equal(1, first.Deactivations);
        Assert.Equal(1, first.Ticks);
        Assert.Equal(0, skipped.Ticks);
        Assert.Equal(0, second.Activations);
        Assert.Equal(1, last.Activations);
        Assert.Equal(2d, last.ActivationTime);
        Assert.Equal(2d, first.DeactivationTime);
        Assert.Equal(0, last.Ticks);
        Assert.Equal(0, skipped.Realizations + first.Realizations + second.Realizations);
        Assert.Equal(1, last.Realizations);
        Assert.Equal(1, applications);

        selection = null;
        presentation.Reconcile(() => selection, 3);
        Assert.Equal(1, last.Deactivations);
        Assert.Equal(0, last.Subscribers);
    }

    [Fact]
    public void TickCanDisableTheHoveredChildAndRestoreTheParentImmediately()
    {
        using var child = new CursorProbe(CrystalCursorKind.Custom);
        using var parent = new CursorProbe(CrystalCursorKind.Custom);
        var first = new Target(child);
        child.Tick = _ => first.Enabled = false;
        using var panel = new Panel(first, new Target());
        panel.Nested.Cursor = parent;
        using var presenter = CreatePresentation(_ => { }, (_, _, _) => { });
        using var session = new CrystalPanelSession(panel, false, new(), () => { }, _ => { },
            cursorPresentation: presenter);
        session.Resize(100, 60);
        session.PointerMove(5, 5);
        session.Idle(1);
        Assert.Equal(1, child.Ticks);
        Assert.Equal(1, child.Deactivations);
        Assert.Equal(1, parent.Activations);
        Assert.Equal(0, parent.Ticks);
        Assert.Equal(1, parent.Realizations);

        session.Idle(2);
        Assert.Equal(1, parent.Ticks);
        Assert.Equal(1, child.Ticks);
    }

    [Fact]
    public void LayoutRelocationAndProviderRemovalDeactivateWithoutPointerMotion()
    {
        using var first = new CursorProbe(CrystalCursorKind.Custom);
        using var second = new CursorProbe(CrystalCursorKind.Custom);
        var target = new Target(first);
        using var panel = new Panel(target, new Target());
        using var presentation = CreatePresentation(_ => { }, (_, _, _) => { });
        bool relocated = false;
        using var session = new CrystalPanelSession(panel, false,
            new() { PlaceRoot = (_, offer) => relocated ? new PointF(50, 0) : offer.Location },
            () => { }, _ => { }, cursorPresentation: presentation);
        session.Resize(100, 60);
        session.PointerMove(5, 5);

        target.Provider = second;
        session.Idle(1);
        Assert.Equal(1, first.Deactivations);
        Assert.Equal(1, second.Activations);
        Assert.Equal(1, second.Ticks);

        target.Provider = null;
        session.Idle(2);
        Assert.Equal(1, second.Deactivations);
        Assert.Equal(1, second.Ticks);

        target.Provider = first;
        session.Idle(3);
        relocated = true;
        session.Relocate();
        Assert.Equal(2, first.Activations);
        Assert.Equal(2, first.Deactivations);
        Assert.Equal(0, first.Subscribers);
    }

    [Fact]
    public void DisposalInsideActivationDoesNotTickOrRealizeTheProvider()
    {
        using var provider = new CursorProbe(CrystalCursorKind.Custom);
        using var presentation = CreatePresentation(_ => { }, (_, _, _) => { });
        provider.Activated = presentation.Dispose;

        presentation.Reconcile(() => provider, 1);

        Assert.Equal(1, provider.Activations);
        Assert.Equal(1, provider.Deactivations);
        Assert.Equal(0, provider.Ticks);
        Assert.Equal(0, provider.Realizations);
        Assert.Equal(0, provider.Subscribers);
    }

    private static CrystalCursorPresentation CreatePresentation(Action<CrystalCursor> standard,
        Action<PixData, int, int> custom, Func<double>? uptime = null) => new(standard, custom, uptime ?? (() => 0));

    private sealed class CursorProbe : ICrystalCursor, IDisposable
    {
        private PixData pixels;
        private Action? changed;

        internal CursorProbe(CrystalCursorKind kind)
        {
            Kind = kind;
            pixels = new PixData
            {
                width = 2, height = 2, pix_data = Marshal.AllocHGlobal(16), pix_data_length = (IntPtr)16,
                pix_data_free = address => { Freed = true; Marshal.FreeHGlobal(address); return true; }
            };
            Marshal.WriteByte(pixels.pix_data, 0);
        }

        internal CrystalCursorKind Kind { get; set; }
        public CrystalCursorKind CursorKind => Kind;
        public CrystalCursor GetStandardCursor() => CrystalCursor.Hand;
        internal int Subscribers => changed?.GetInvocationList().Length ?? 0;
        internal bool Freed { get; private set; }
        internal int Realizations { get; private set; }
        internal int Activations { get; private set; }
        internal int Deactivations { get; private set; }
        internal int Ticks { get; private set; }
        internal Action? Activated { get; set; }
        internal Action? Deactivated { get; set; }
        internal Action<double>? Tick { get; set; }

        internal double ActivationTime { get; private set; }
        internal double DeactivationTime { get; private set; }

        public void CursorActivated(double timeSeconds)
        {
            Activations++;
            ActivationTime = timeSeconds;
            Activated?.Invoke();
        }
        public void CursorDeactivated(double timeSeconds)
        {
            Deactivations++;
            DeactivationTime = timeSeconds;
            Deactivated?.Invoke();
        }
        public void CursorTick(double timeSeconds) { Ticks++; Tick?.Invoke(timeSeconds); }
        public event Action? CursorChanged { add => changed += value; remove => changed -= value; }

        public (PixData pix, int hot_x, int hot_y) GetCustomCursor()
        {
            Realizations++;
            return (pixels, 1, 0);
        }

        internal void Change()
        {
            Marshal.WriteByte(pixels.pix_data, (byte)(Marshal.ReadByte(pixels.pix_data) + 1));
            changed?.Invoke();
        }
        public void Dispose() => pixels.Dispose();
    }

    private sealed class Target : ICrystalInteractionTarget, ICrystalCursor
    {
        private ICrystalCursor? provider;
        internal Target(ICrystalCursor? provider = null)
        {
            Provider = provider;
            Layout = new LayoutParticipant((owner, _, _) => [new LayoutProposition(owner, (20, 20), "Target")],
                (plan, at) => Bounds = new RectangleF(at.X, at.Y, plan.Size.Width, plan.Size.Height));
        }
        internal ILayoutParticipant Layout { get; }
        internal List<bool> Hover { get; } = [];
        internal PointF LocalPosition { get; private set; }
        internal Action<PointF>? Moved { get; set; }
        internal Action? Idle { get; set; }
        internal bool Enabled { get; set; } = true;
        public RectangleF Bounds { get; set; } = new(0, 0, 20, 20);
        public bool AcceptsInput => Enabled;
        internal ICrystalCursor? Provider
        {
            get => provider;
            set
            {
                if (provider is not null) provider.CursorChanged -= Notify;
                provider = value;
                if (provider is not null && listeners is not null) provider.CursorChanged += Notify;
                Notify();
            }
        }

        private Action? listeners;
        public event Action? CursorChanged
        {
            add
            {
                if (listeners is null && provider is not null) provider.CursorChanged += Notify;
                listeners += value;
            }
            remove
            {
                listeners -= value;
                if (listeners is null && provider is not null) provider.CursorChanged -= Notify;
            }
        }
        public CrystalCursorKind CursorKind => provider?.CursorKind ?? CrystalCursorKind.None;
        public ICrystalCursor? ResolveCursor() => provider?.ResolveCursor();
        private void Notify() => listeners?.Invoke();

        public void UpdatePointerPosition(PointF position) { LocalPosition = position; Moved?.Invoke(position); }
        public void SetPointerOver(bool over) => Hover.Add(over);
        public void SetFocus(bool focused) { }
        public void PointerDown(PointF position, CrystalMouseButton button) { }
        public void PointerMove(PointF position) { }
        public void PointerUp(PointF position, CrystalMouseButton button) { }
        public void KeyDown(KeyCode key, bool shift, bool control) { }
        public void TextInput(string text) { }
        public void OnIdle(double timeSeconds) => Idle?.Invoke();
    }

    private sealed class Panel : ICrystalPanel
    {
        internal Panel(Target first, Target second)
        {
            Nested = new CrystalLayoutHost(new LayoutGroup(new StripLayout(3),
                [new(first.Layout), new(second.Layout)]));
            Nested.Bind(first.Layout, target: first);
            Nested.Bind(second.Layout, target: second);
            Host = new CrystalLayoutHost(Nested.Layout);
            Host.Bind(Nested);
        }

        internal CrystalLayoutHost Nested { get; }
        public CrystalLayoutHost Host { get; }
        public event Action? LayoutChanged { add { } remove { } }
        public event Action? RedrawRequested { add { } remove { } }
        public void Dispose()
        {
            Host.Dispose();
            Nested.Dispose();
        }
    }
}
