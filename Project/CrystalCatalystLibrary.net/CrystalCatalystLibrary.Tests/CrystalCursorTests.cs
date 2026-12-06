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
        var cursors = new CrystalCursorPresentation(standard.Add,
            (pixels, _, _) => applied.Add((pixels.pix_data, Marshal.ReadByte(pixels.pix_data))));
        using var session = new CrystalPanelSession(panel, false, new(), () => redraws++, _ => { },
            cursorPresentation: cursors);
        session.Resize(110, 80);
        session.Draw();
        Assert.Empty(applied);
        Assert.Empty(standard);

        session.PointerMove(5, 5);
        Assert.Equal(1, rootCursor.Realizations);
        Assert.Equal(0, childCursor.Realizations);
        Assert.True(childCursor.Subscribers > 0); // None is observed too.
        childCursor.Kind = CrystalCursorKind.Custom;
        childCursor.Change();
        session.Idle(1);
        Assert.Equal(1, childCursor.Realizations);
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
        var cursor = new CrystalCursorPresentation(standard.Add, (_, _, _) => { });
        using var session = new CrystalPanelSession(panel, false, new(), () => { }, _ => { },
            cursorPresentation: cursor);
        session.Resize(100, 60);
        session.PointerMove(5, 5);
        Assert.True(session.PointerDown(5, 5, CrystalMouseButton.Left));
        session.PointerMove(28, 5);
        session.PointerLeave();
        Assert.Empty(standard);
        Assert.Equal(1, drag.Realizations);
        drag.Change();
        session.Idle(1);
        Assert.Equal(2, drag.Realizations);
        session.PointerUp(28, 5, CrystalMouseButton.Left);
        Assert.Equal(CrystalCursor.Hand, Assert.Single(standard));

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
        var cursor = new CrystalCursorPresentation(_ => { }, (_, _, _) => { });
        using var dispose = cursor;
        router.PointerMove(3, 4);
        cursor.Reconcile(router.ResolveCursor());
        router.PointerMove(6, 4);
        cursor.Reconcile(router.ResolveCursor());
        Assert.Equal(1, custom.Realizations);
        router.PointerMove(9, 4);
        cursor.Reconcile(router.ResolveCursor());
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
        cursor.Reconcile(router.ResolveCursor());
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
        using var presentation = new CrystalCursorPresentation(_ => { }, (pix, x, y) =>
        {
            Assert.Equal((1, 0), (x, y));
            Assert.True(pix);
            if (fail) throw new InvalidOperationException("native error");
        });
        Assert.Throws<InvalidOperationException>(() => presentation.Reconcile(provider));
        Assert.False(provider.Freed);
        fail = false;
        presentation.Reconcile(provider);
        provider.Change();
        presentation.Reconcile(provider);
        Assert.Equal(3, provider.Realizations);
        Assert.False(provider.Freed);
        presentation.Dispose();
        Assert.Equal(0, provider.Subscribers);
        Assert.False(provider.Freed);
    }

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
