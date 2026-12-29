using System.Drawing;
using ConstructorTransformDemo;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using CrystalSkia.net;
using SkiaSharp;
using Xunit;

namespace CrystalCatalystLibrary.Tests;

public sealed class CrystalPanelSessionTests
{
    [Fact]
    public void RedrawAndRelocateReuseThePlanAndResizeReplacesTheSurface()
    {
        using var panel = new ProbePanel();
        int requests = 0;
        int paints = 0;
        SKBitmap? lastFrame = null;
        float shift = 0;
        using var session = new CrystalPanelSession(panel, false, new CrystalPanelWindowOptions
        {
            Margins = new LayoutMargins(4, 6, 4, 6),
            PlaceRoot = (_, area) => new PointF(area.X + shift, area.Y),
            BeforeDraw = (canvas, _) => canvas.Translate(500, 500),
            AfterDraw = (canvas, size) => Assert.Equal(SKMatrix.Identity, canvas.TotalMatrix)
        }, () => requests++, frame => { lastFrame = frame; paints++; });

        session.Resize(60, 50);
        var initial = session.Accepted;
        Assert.NotNull(initial);
        Assert.Equal((52f, 38f), panel.LastOffer);
        Assert.Equal(new PointF(4, 6), panel.Host.Bounds.Location);
        panel.Redraw();
        panel.Redraw();
        Assert.Equal(1, requests);
        session.Draw();
        var surface = lastFrame!;
        Assert.Equal(SKColors.Red, surface.GetPixel(4, 6));
        shift = 9;
        session.Relocate();
        session.Draw();
        Assert.Equal(SKColors.Red, surface.GetPixel(13, 6));
        Assert.Same(initial, session.Accepted);
        Assert.Same(surface, lastFrame);
        Assert.Equal(1, panel.Suggestions);

        panel.ChangeLayout();
        Assert.Same(initial, session.Accepted);
        session.Draw();
        Assert.NotSame(initial, session.Accepted);
        Assert.False(initial.IsCurrent);
        Assert.Same(surface, lastFrame);
        Assert.Equal(2, panel.Suggestions);

        session.Resize(60, 50);
        Assert.Equal(2, panel.Suggestions);
        session.Resize(64, 54);
        session.Draw();
        Assert.Equal(3, panel.Suggestions);
        Assert.NotSame(surface, lastFrame);
        Assert.Equal(IntPtr.Zero, surface.Handle);

        session.Resize(10, 10);
        Assert.Null(session.Accepted);
        Assert.True(panel.Host.Bounds.IsEmpty);
        session.Draw();
        Assert.Equal(5, paints); // A positive surface still presents its background.
        session.Resize(0, 0);
        session.Draw();
        Assert.Equal(5, paints);
        Assert.Null(session.Accepted);
    }

    [Fact]
    public void ResizeBurstAppliesOnlyTheLatestDimensionsAfterTheQuietPeriod()
    {
        using var panel = new ProbePanel();
        var frames = new List<Size>();
        int captureReleases = 0;
        using var session = new CrystalPanelSession(panel, false, new() { ResizeDebounce = TimeSpan.FromMilliseconds(100) }, () => { },
            frame => frames.Add(new Size(frame.Width, frame.Height)), () => captureReleases++);

        session.Resize(80, 60, 0);
        session.Draw();
        session.PointerMove(5, 5);
        Assert.True(session.PointerDown(5, 5, CrystalMouseButton.Left));
        Assert.True(panel.First.Hovered);

        session.Resize(90, 70, 0);
        session.Idle(0.05);
        session.Resize(120, 90, 0.05);
        session.Idle(0.125);
        session.Draw();
        session.PointerUp(5, 5, CrystalMouseButton.Left);
        Assert.Single(frames);
        Assert.Equal(1, panel.Suggestions);
        Assert.Equal(1, captureReleases);
        Assert.Equal(1, panel.First.Cancellations);
        Assert.False(panel.First.Hovered);
        Assert.True(panel.First.Focused);
        Assert.Equal(PointF.Empty, panel.First.Up);
        Assert.False(session.PointerDown(5, 5, CrystalMouseButton.Left));

        session.Idle(0.151);
        session.Draw();
        Assert.Equal(new[] { new Size(80, 60), new Size(120, 90) }, frames);
        Assert.Equal((120f, 90f), panel.LastOffer);
        Assert.Equal(2, panel.Suggestions);
        session.Idle(1);
        Assert.Equal(2, panel.Suggestions);
        session.PointerMove(5, 5);
        Assert.True(panel.First.Hovered);
    }

    [Fact]
    public void ReturningToTheCurrentSizeAndMinimizingDiscardPendingResizes()
    {
        using var panel = new ProbePanel();
        int presents = 0;
        using var session = new CrystalPanelSession(panel, false, new() { ResizeDebounce = TimeSpan.FromMilliseconds(100) }, () => { }, _ => presents++);
        session.Resize(80, 60);
        var initial = session.Accepted;
        session.Resize(120, 90, 1);
        session.Resize(80, 60, 1.02);
        session.Idle(2);
        session.Draw();
        Assert.Equal(1, panel.Suggestions);
        Assert.Same(initial, session.Accepted);
        Assert.Equal(1, presents);

        session.Resize(120, 90, 3);
        session.Resize(0, 60, 3.02);
        session.Idle(4);
        session.Draw();
        Assert.Equal(1, presents);
        Assert.Null(session.Accepted);
        Assert.True(panel.Host.Bounds.IsEmpty);

        session.Resize(120, 90, 5);
        Assert.Null(session.Accepted);
        session.Idle(5.11);
        Assert.NotNull(session.Accepted);
        Assert.Equal((120f, 90f), panel.LastOffer);
    }

    [Fact]
    public void DisposingTheSessionDiscardsThePendingResize()
    {
        using var panel = new ProbePanel();
        int redraws = 0;
        int presents = 0;
        using var session = new CrystalPanelSession(panel, false, new() { ResizeDebounce = TimeSpan.FromMilliseconds(100) }, () => redraws++, _ => presents++);
        session.Resize(80, 60);
        session.Resize(120, 90, 1);
        session.Dispose();
        session.Idle(2);
        session.Resize(140, 100, 3);
        session.Draw();

        Assert.Null(session.Accepted);
        Assert.Equal(1, panel.Suggestions);
        Assert.Equal(1, redraws);
        Assert.Equal(0, presents);
    }

    [Theory]
    [InlineData(250, 3)]
    [InlineData(0, 1)]
    public void ContinuousResizeHonorsTheOptionalTimeoutWithoutIdle(int timeoutMs, int offersDuringBurst)
    {
        using var panel = new ProbePanel();
        var frames = new List<Size>();
        using var session = new CrystalPanelSession(panel, false, new()
        {
            ResizeDebounce = TimeSpan.FromMilliseconds(100),
            ResizeDebounceTimeout = TimeSpan.FromMilliseconds(timeoutMs)
        }, () => { }, frame => frames.Add(new Size(frame.Width, frame.Height)));

        session.Resize(80, 60);
        session.Draw();
        for (int i = 0; i <= 9; i++)
        {
            session.Resize(100 + i, 90, i * 0.07);
            session.Draw();
        }

        Assert.Equal(offersDuringBurst, panel.Suggestions);
        if (timeoutMs > 0)
            Assert.Equal(new[] { new Size(80, 60), new Size(104, 90), new Size(109, 90) }, frames);
        else
            Assert.Single(frames);

        session.Idle(1);
        session.Draw();
        Assert.Equal(new Size(109, 90), frames[^1]);
        Assert.Equal((109f, 90f), panel.LastOffer);
        Assert.Equal(timeoutMs > 0 ? 3 : 2, panel.Suggestions);
    }

    [Theory]
    [InlineData(true, "ResizeDebounce")]
    [InlineData(false, "ResizeDebounceTimeout")]
    public void NegativeResizeDurationsAreRejected(bool negativeDebounce, string property)
    {
        var options = new CrystalPanelWindowOptions
        {
            ResizeDebounce = TimeSpan.FromMilliseconds(negativeDebounce ? -1 : 0),
            ResizeDebounceTimeout = TimeSpan.FromMilliseconds(negativeDebounce ? 0 : -1)
        };
        Assert.Equal(property, Assert.Throws<ArgumentOutOfRangeException>(options.Validate).ParamName);
    }

    [Fact]
    public void IdleCommitsAtTimeoutWhenItPrecedesTheQuietPeriod()
    {
        using var panel = new ProbePanel();
        using var session = new CrystalPanelSession(panel, false, new()
        {
            ResizeDebounce = TimeSpan.FromMilliseconds(500),
            ResizeDebounceTimeout = TimeSpan.FromMilliseconds(250)
        }, () => { }, _ => { });
        session.Resize(80, 60);
        session.Resize(120, 90, 1);
        session.Resize(140, 100, 1.2);

        session.Idle(1.249);
        Assert.Equal(1, panel.Suggestions);
        session.Idle(1.25);
        Assert.Equal(2, panel.Suggestions);
        Assert.Equal((140f, 100f), panel.LastOffer);
    }

    [Fact]
    public void CommandsModifiersTraversalAndOutsideCaptureUseThePanelHost()
    {
        using var panel = new ProbePanel();
        var commands = new List<CrystalPanelKey>();
        using var session = new CrystalPanelSession(panel, false, new CrystalPanelWindowOptions
        {
            Margins = new LayoutMargins(11, 13, 0, 0),
            HandleCommand = key =>
            {
                commands.Add(key);
                return key.Key == KeyCode.F2;
            }
        }, () => { }, _ => { });

        session.Resize(100, 80);
        session.FocusRoot();
        Assert.Same(panel.First, panel.Host.FocusedLeaf);
        session.KeyDown(KeyCode.Tab);
        Assert.Same(panel.Second, panel.Host.FocusedLeaf);
        session.KeyDown(KeyCode.Shift_Left);
        session.KeyDown(KeyCode.Tab);
        session.KeyUp(KeyCode.Shift_Left);
        Assert.Same(panel.First, panel.Host.FocusedLeaf);
        session.KeyDown(KeyCode.F2);
        Assert.Empty(panel.First.Keys);
        session.KeyDown(KeyCode.Control_Left);
        session.KeyDown((KeyCode)'C');
        session.KeyUp(KeyCode.Control_Left);
        Assert.Equal(((KeyCode)'c', false, true), Assert.Single(panel.First.Keys));
        Assert.True(commands[^1].Control);
        session.TextInput("λ😀");
        Assert.Equal("λ😀", panel.First.Text);

        session.PointerMove(14, 17);
        Assert.Equal(new PointF(3, 4), panel.First.Move);
        Assert.True(panel.First.Hovered);
        Assert.True(session.PointerDown(14, 17, CrystalMouseButton.Left));
        session.PointerMove(140, 170);
        Assert.Equal(new PointF(129, 157), panel.First.Move);
        Assert.False(panel.First.Hovered);
        session.PointerUp(150, 180, CrystalMouseButton.Left);
        Assert.Equal(new PointF(139, 167), panel.First.Up);
        session.PointerDown(14, 17, CrystalMouseButton.Left);
        session.KeyDown(KeyCode.Control_Left);
        session.FocusLost();
        Assert.Equal(1, panel.First.Cancellations);
        Assert.Null(panel.Host.FocusedLeaf);
        Assert.False(panel.First.Hovered);
        session.KeyDown(KeyCode.Tab);
        Assert.Same(panel.First, panel.Host.FocusedLeaf);
        Assert.False(commands[^1].Control);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FocusedEditorClaimsCtrlAAndAltGrTextIsNotACommand(bool multiline)
    {
        using var panel = new EditorProbePanel(multiline);
        int commands = 0;
        using var session = new CrystalPanelSession(panel, false, new()
        {
            HandleCommand = _ => { commands++; return true; }
        }, () => { }, _ => { });
        session.Resize(300, 100);
        session.FocusRoot();
        Assert.Same(panel.Editor, panel.Host.FocusedLeaf);
        panel.Editor.KeyDown(KeyCode.Home, false, true);
        panel.Editor.KeyDown(KeyCode.Right, true, false);
        Assert.Equal("o", panel.Editor.SelectedText);
        session.KeyDown(KeyCode.Control_Right);
        session.KeyDown(KeyCode.Shift_Left);
        session.KeyDown(KeyCode.A);
        Assert.Equal(panel.Editor.Text, panel.Editor.SelectedText);
        Assert.Equal(0, commands);
        session.KeyUp(KeyCode.Shift_Left);
        session.KeyDown(KeyCode.Alt_Right);
        session.KeyDown((KeyCode)0x020020ac); // Windows translated AltGr text
        Assert.Equal("€", panel.Editor.Text);
        Assert.Equal(0, commands);
        session.KeyUp(KeyCode.Alt_Right);
        session.KeyUp(KeyCode.Control_Right);
        panel.Editor.IsReadOnly = true;
        session.KeyDown(KeyCode.Control_Left);
        session.KeyDown(KeyCode.A);
        session.KeyDown(KeyCode.X);
        Assert.Equal("€", panel.Editor.Text);
        Assert.Equal("€", panel.Editor.SelectedText);
        session.FocusLost();
        session.FocusRoot();
        session.KeyDown(KeyCode.F2);
        Assert.Equal(1, commands);
    }

    private sealed class EditorProbePanel : ICrystalPanel
    {
        internal CrystalTextEditor Editor { get; }
        public CrystalLayoutHost Host { get; }
        public event Action? LayoutChanged { add { } remove { } }
        public event Action? RedrawRequested { add { } remove { } }
        public EditorProbePanel(bool multiline)
        {
            Editor = new CrystalTextEditor(RectangleF.Empty) { MultiLine = multiline, Text = multiline ? "one\ntwo" : "one two" };
            var editorLayout = new LayoutParticipant((owner, offer, _) =>
                [new LayoutProposition(owner, offer, "Editor")],
                (plan, at) => Editor.Bounds = new RectangleF(at.X, at.Y, plan.Size.Width, plan.Size.Height));
            var layout = new LayoutParticipant((owner, offer, _) =>
                [new LayoutProposition(owner, offer, "Editor host",
                    children: [new(editorLayout.Suggest(offer).Single(), (0, 0))])],
                (plan, _) => new LayoutPlacement(plan.Children[0].Proposition, (0, 0)).Arrange());
            Host = new CrystalLayoutHost(layout);
            Host.Bind(editorLayout, Editor);
        }
        public void Dispose() { Host.Dispose(); Editor.Dispose(); }
    }

    [Fact]
    public void IdleDispatchesOnceThenLetsThePanelRequestOnlyNecessaryFrames()
    {
        using var nested = new ProbePanel();
        using var owner = new EmbeddedPanel(nested);
        int requests = 0;
        using var session = new CrystalPanelSession(owner, false, new(), () => requests++, _ => { });
        session.Resize(100, 80);
        session.Draw();
        Assert.Equal(1, requests);
        session.Idle(1);
        Assert.Equal(1, nested.First.Idles);
        Assert.Equal(1, nested.Second.Idles);
        Assert.Equal(1, nested.AfterIdleCalls);
        Assert.Equal(2, requests);
        session.Draw();
        session.Idle(2);
        Assert.Equal(2, nested.First.Idles);
        Assert.Equal(2, nested.AfterIdleCalls);
        Assert.Equal(2, requests);
        var plan = session.Accepted;
        nested.ChangeLayout();
        session.Draw();
        Assert.NotSame(plan, session.Accepted);
        session.Status("Clipboard unavailable");
        Assert.Equal("Clipboard unavailable", nested.Status);

        session.Dispose();
        int before = requests;
        nested.ChangeLayout();
        nested.Redraw();
        Assert.Equal(before, requests);
        Assert.Equal(0, nested.Disposals);
    }

    [Fact]
    public void OwnedPanelIsDisposedOnceAfterCaptureAndFocusAreRemoved()
    {
        var panel = new ProbePanel();
        var session = new CrystalPanelSession(panel, true, new(), () => { }, _ => { });
        session.Resize(80, 60);
        session.PointerDown(3, 4, CrystalMouseButton.Left);
        Assert.True(panel.First.Focused);
        session.Dispose();
        session.Dispose();
        Assert.Equal(1, panel.Disposals);
        Assert.False(panel.First.Focused);
        Assert.Equal(1, panel.First.Cancellations);
        Assert.Null(panel.Host.FocusedLeaf);
    }

    [Fact]
    public void TransformCaretBlinkRequestsRedrawWithoutNegotiating()
    {
        using var panel = new ConstructorTransformPanel();
        int requests = 0;
        using var session = new CrystalPanelSession(panel, false, new(), () => requests++, _ => { });
        session.Resize(1000, 550);
        var source = panel.Source.Bounds;
        session.PointerDown((int)source.Left + 5, (int)source.Top + 5, CrystalMouseButton.Left);
        session.PointerUp((int)source.Left + 5, (int)source.Top + 5, CrystalMouseButton.Left);
        session.Draw();
        var plan = session.Accepted;
        Assert.True(panel.Source.IsFocused);
        session.Idle(0);
        session.Draw();
        int before = requests;
        session.Idle(0.1);
        Assert.Equal(before, requests);
        session.Idle(0.6);
        Assert.Equal(before + 1, requests);
        Assert.False(panel.Source.CaretVisible);
        Assert.Same(plan, session.Accepted);
    }

    [Fact]
    public void NestedEditorHandlesPlainTabAfterCommandsAndBeforeTraversal()
    {
        using var panel = new ConstructorTransformPanel();
        using var nested = new EmbeddedPanel(panel);
        bool intercept = true;
        using var session = new CrystalPanelSession(nested, false, new()
        {
            HandleCommand = key => intercept && key.Key == KeyCode.Tab
        }, () => { }, _ => { });
        session.Resize(1000, 550);
        var source = panel.Source.Bounds;
        int x = (int)source.Left + 5, y = (int)source.Top + 5;
        FocusSource();
        Assert.Same(panel.Source.Options, panel.Constructor.Options);
        var original = panel.Source.Text;
        session.KeyDown(KeyCode.Tab);
        Assert.Equal(original, panel.Source.Text);

        intercept = false;
        session.KeyDown(KeyCode.Tab);
        session.KeyUp(KeyCode.Tab);
        Assert.Equal(original.Length + 1, panel.Source.Text.Length);
        Assert.True(panel.Source.IsFocused);
        session.TextInput("é");
        Assert.Equal(original.Length + 2, panel.Source.Text.Length);

        session.KeyDown(KeyCode.Shift_Left);
        session.KeyDown(KeyCode.Tab);
        session.KeyUp(KeyCode.Tab);
        session.KeyUp(KeyCode.Shift_Left);
        Assert.False(panel.Source.IsFocused);
        Assert.Equal(original.Length + 2, panel.Source.Text.Length);

        FocusSource();
        panel.Source.AcceptsTab = false;
        Assert.True(panel.Constructor.AcceptsTab);
        session.KeyDown(KeyCode.Tab);
        Assert.True(panel.Constructor.IsFocused);
        Assert.Equal(original.Length + 2, panel.Source.Text.Length);

        void FocusSource()
        {
            session.PointerDown(x, y, CrystalMouseButton.Left);
            session.PointerUp(x, y, CrystalMouseButton.Left);
            Assert.True(panel.Source.IsFocused);
        }
    }

    [Fact]
    public void CloseNegotiationDefaultsToAllowAndDeclinedSessionRemainsAlive()
    {
        using var defaultPanel = new ProbePanel();
        using var normal = new CrystalPanelSession(defaultPanel, false, new(), () => { }, _ => { });
        Assert.True(normal.CanClose()); // existing panel uses default member
        using var panel = new NegotiatingPanel();
        int frames = 0;
        using var session = new CrystalPanelSession(panel, false, new(), () => { }, _ => frames++);
        session.Resize(100, 100);
        panel.Policy = () => { Assert.False(session.CanClose()); return false; };
        Assert.False(session.CanClose());
        session.Draw();
        Assert.Equal(1, frames);
        Assert.False(session.CanClose());
        panel.Policy = () => true;
        Assert.True(session.CanClose());
        Assert.Equal(3, panel.Calls);
        session.Dispose();
        Assert.False(session.CanClose());
        Assert.Equal(3, panel.Calls);
    }

    private sealed class NegotiatingPanel : ICrystalPanel
    {
        public CrystalLayoutHost Host { get; } = new(new LayoutParticipant((o, size, _) => [new(o, size, "Close probe")], (_, _) => { }));
        public event Action? LayoutChanged { add { } remove { } }
        public event Action? RedrawRequested { add { } remove { } }
        internal Func<bool> Policy { get; set; } = () => false;
        internal int Calls { get; private set; }
        public bool OnCloseRequested() { Calls++; return Policy(); }
        public void Dispose() => Host.Dispose();
    }

    private sealed class EmbeddedPanel : ICrystalPanel
    {
        private readonly ICrystalPanel child;

        internal EmbeddedPanel(ICrystalPanel child)
        {
            this.child = child;
            Host = new CrystalLayoutHost(child.Host.Layout);
            Host.Bind(child.Host);
        }

        public CrystalLayoutHost Host { get; }
        public event Action? LayoutChanged { add => child.LayoutChanged += value; remove => child.LayoutChanged -= value; }
        public event Action? RedrawRequested { add => child.RedrawRequested += value; remove => child.RedrawRequested -= value; }
        public void ShowStatus(string message) => child.ShowStatus(message);
        public void AfterIdle() => child.AfterIdle();
        public void Dispose() => Host.Dispose();
    }

    private sealed class ProbePanel : ICrystalPanel
    {
        private readonly LayoutParticipant participant;
        public ProbePanel()
        {
            var group = new LayoutGroup(new StripLayout(2), [new(First.Layout), new(Second.Layout)]);
            participant = new LayoutParticipant((owner, offer, _) =>
            {
                Suggestions++;
                LastOffer = offer;
                return group.Suggest(offer, LayoutOrientation.Horizontal).Select(plan =>
                    new LayoutProposition(owner, plan.Size, "Probe", children: [new(plan, (0, 0))]));
            }, (plan, _) => new LayoutPlacement(plan.Children[0].Proposition, (0, 0)).Arrange());
            Host = new CrystalLayoutHost(participant);
            Host.Bind(First.Layout, First);
            Host.Bind(Second.Layout, Second);
        }

        public CrystalLayoutHost Host { get; }
        internal Target First { get; } = new();
        internal Target Second { get; } = new();
        internal int Suggestions { get; private set; }
        internal (float Width, float Height) LastOffer { get; private set; }
        internal int AfterIdleCalls { get; private set; }
        internal int Disposals { get; private set; }
        internal string? Status { get; private set; }
        public event Action? LayoutChanged;
        public event Action? RedrawRequested;
        internal void ChangeLayout() { participant.Invalidate(); LayoutChanged?.Invoke(); }
        internal void Redraw() => RedrawRequested?.Invoke();
        public void ShowStatus(string message) => Status = message;
        public void AfterIdle() { if (++AfterIdleCalls == 1) Redraw(); }
        public void Dispose() { Disposals++; Host.Dispose(); }
    }

    private sealed class Target : ICrystalSkia, ICrystalInteractionTarget
    {
        public Target() => Layout = new LayoutParticipant(
            (owner, _, _) => [new LayoutProposition(owner, (20, 20), "Target")],
            (plan, at) => Bounds = new RectangleF(at.X, at.Y, plan.Size.Width, plan.Size.Height));

        internal LayoutParticipant Layout { get; }
        public RectangleF Bounds { get; set; }
        internal bool Focused { get; private set; }
        internal bool Hovered { get; private set; }
        internal int Cancellations { get; private set; }
        internal int Idles { get; private set; }
        internal PointF Move { get; private set; }
        internal PointF Up { get; private set; }
        internal List<(KeyCode, bool, bool)> Keys { get; } = [];
        internal string? Text { get; private set; }

        public void OnDraw(SKCanvas canvas)
        {
            using var paint = new SKPaint { Color = SKColors.Red };
            canvas.DrawRect(Bounds.X, Bounds.Y, Bounds.Width, Bounds.Height, paint);
        }

        public void SetFocus(bool focused) => Focused = focused;
        public void SetPointerOver(bool over) => Hovered = over;
        public void CancelPointerCapture() => Cancellations++;
        public void PointerDown(PointF p, CrystalMouseButton button) { }
        public void PointerMove(PointF p) => Move = p;
        public void PointerUp(PointF p, CrystalMouseButton button) => Up = p;
        public void KeyDown(KeyCode key, bool shift, bool control) => Keys.Add((key, shift, control));
        public void TextInput(string value) => Text = value;
        public void OnIdle(double time) => Idles++;
    }
}
