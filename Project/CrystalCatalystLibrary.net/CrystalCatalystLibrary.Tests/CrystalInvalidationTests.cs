using CrystalCatalystLibrary.net;
using CrystalLayout;
using CrystalSkia.net;
using SkiaSharp;
using Xunit;

namespace CrystalCatalystLibrary.Tests;

public class CrystalInvalidationTests
{
    [Fact]
    public void PassiveSourceFlowsThroughToolbarAndNestedHostUntilDetached()
    {
        using var badge = new Badge();
        using var toolbar = new CrystalToolBar();
        using var root = new CrystalLayoutHost(toolbar.Layout);
        toolbar.Add(badge.Layout, badge.Draw, target: null, invalidationSource: badge);
        root.Bind(toolbar.Host);
        int layouts = 0, redraws = 0;
        ICrystalInvalidation notifications = root;
        notifications.LayoutChanged += () => layouts++;
        notifications.RedrawRequested += () => redraws++;
        var accepted = root.Layout.Suggest((100, 100)).First();
        root.Layout.Arrange(accepted, (9, 14));

        badge.ChangeColor();
        Assert.Same(accepted, root.Accepted);
        Assert.Equal(1, redraws);
        Assert.Equal(0, layouts);
        badge.ChangeSize();
        Assert.False(accepted.IsCurrent);
        Assert.Equal(1, layouts);
        Assert.Equal(1, redraws);

        Assert.True(toolbar.Remove(badge.Layout));
        badge.ChangeColor();
        Assert.Equal(1, redraws);
        toolbar.Insert(0, badge.Layout, badge.Draw, target: null, invalidationSource: badge);
        badge.ChangeColor();
        Assert.Equal(2, redraws);
        root.Dispose();
        toolbar.Dispose();
        badge.ChangeColor();
        badge.ChangeSize();
        Assert.Equal(2, redraws);
        Assert.Equal(0, badge.Disposals);
        Assert.Equal(0, badge.Subscriptions);
    }

    [Fact]
    public void GenericTargetNotifiesAndIdleReconcilesEligibilityWithoutRelayout()
    {
        using var firstText = new CrystalText("First", new AnsiSkiaRenderer());
        using var secondText = new CrystalText("Second", new AnsiSkiaRenderer());
        using var first = new CrystalButton(firstText) { Cursor = new StandardCrystalCursor(CrystalCursor.Hand) };
        using var second = new CrystalButton(secondText);
        using var host = new CrystalLayoutHost(new LayoutGroup(new StripLayout(4),
            [new(first.Layout), new(second.Layout)]));
        host.Bind(first.Layout, first.OnDraw, first);
        host.Bind(second.Layout, second);
        int redraws = 0;
        host.RedrawRequested += () => redraws++;
        var plan = host.Layout.Suggest((200, 70), LayoutOrientation.Horizontal).First();
        host.Layout.Arrange(plan, (0, 0));
        host.SetFocus(true);
        host.PointerDown(new(1, 1), CrystalMouseButton.Left);
        Assert.True(first.IsPressed);
        Assert.Equal(CrystalCursor.Hand, host.ResolveCursor()?.GetStandardCursor());
        Assert.Same(first, host.FocusedLeaf);

        first.Enabled = false;
        Assert.Equal(1, redraws);
        host.OnIdle(1);
        Assert.Same(plan, host.Accepted);
        Assert.Same(second, host.FocusedLeaf);
        Assert.False(first.IsFocused);
        Assert.False(first.IsHovered);
        Assert.False(first.IsPressed);
        Assert.Null(host.ResolveCursor());
    }

    [Fact]
    public void ExplicitHostSourceCannotIntroduceNotificationCycle()
    {
        using var badge = new Badge();
        using var first = new CrystalLayoutHost(badge.Layout);
        using var second = new CrystalLayoutHost(first.Layout);
        second.Bind(first.Layout, null, null, first);
        Assert.Throws<ArgumentException>(() => first.Bind(second.Layout, null, null, second));
    }

    private sealed class Badge : ICrystalInvalidation, IDisposable
    {
        private readonly LayoutParticipant layout;
        private int width = 10;
        private Action? layoutChanged, redrawRequested;
        public Badge() => layout = new((owner, _, _) => [new(owner, (width, 10), "Badge")], (_, _) => { });
        public ILayoutParticipant Layout => layout;
        public int Disposals { get; private set; }
        public int Subscriptions => (layoutChanged?.GetInvocationList().Length ?? 0) +
            (redrawRequested?.GetInvocationList().Length ?? 0);
        public event Action? LayoutChanged { add => layoutChanged += value; remove => layoutChanged -= value; }
        public event Action? RedrawRequested { add => redrawRequested += value; remove => redrawRequested -= value; }
        public void Draw(SKCanvas canvas) { }
        public void ChangeColor() => redrawRequested?.Invoke();
        public void ChangeSize() { width++; layout.Invalidate(); layoutChanged?.Invoke(); }
        public void Dispose() => Disposals++;
    }
}
