using CrystalCatalystLibrary.net;
using CrystalLayout;
using CrystalSkia.net;
using CrystalSplitterDemo;
using Xunit;

namespace CrystalCatalystLibrary.Tests;

public sealed class CrystalSplitterDemoTests
{
    [Fact]
    public void ScenarioTransitionsKeepSynchronousPaintOnLiveResources()
    {
        using var panel = new SplitterPanel(new());
        CrystalPanelSession session = null!;
        int paints = 0;
        using var host = new CrystalPanelSession(panel, false, new() { HandleCommand = panel.HandleCommand },
            () => session.Draw(), _ => paints++);
        session = host;
        host.Resize(1000, 650);
        host.FocusRoot();

        host.KeyDown(KeyCode.F2);
        Assert.NotNull(CurrentSplit());
        host.Resize(480, 610);
        Assert.Null(CurrentSplit());
        host.KeyDown(KeyCode.F3);
        host.Resize(1000, 650);
        Assert.NotNull(CurrentSplit());

        for (int pass = 0; pass < 2; pass++)
        {
            foreach (var key in new[] { KeyCode.F4, KeyCode.F5, KeyCode.F1, KeyCode.F2, KeyCode.F3 })
            {
                int before = paints;
                host.KeyDown(key);
                Assert.True(paints > before);
                Assert.NotNull(CurrentSplit());
            }
        }

        host.KeyDown(KeyCode.F1);
        var splitter = Assert.IsType<CrystalSplitter>(FocusDivider(host, CurrentSplit()!));
        Assert.True(splitter.IsDragging);
        Assert.Equal(CrystalCursor.WEResize, panel.Host.ResolveCursor()?.GetStandardCursor());
        int disposalPaints = 0;
        splitter.LayoutChanged += () =>
        {
            Assert.Null(CurrentSplit());
            host.Draw();
            disposalPaints++;
        };
        host.PointerMove(200, 210);
        host.KeyDown(KeyCode.F2);
        Assert.False(splitter.IsDragging);
        Assert.False(splitter.AcceptsInput);
        Assert.Equal(1, disposalPaints);
        Assert.NotSame(splitter, panel.Host.FocusedChild);
        Assert.NotEqual(CrystalCursor.WEResize, panel.Host.ResolveCursor()?.GetStandardCursor());

        host.KeyDown(KeyCode.F5);
        host.PointerDown(800, 150, CrystalMouseButton.Left);
        host.PointerUp(800, 150, CrystalMouseButton.Left);
        var borrowedChild = Assert.IsAssignableFrom<ICrystal>(panel.Host.FocusedLeaf);
        var previous = Assert.IsType<CrystalSplitter>(panel.Host.FocusedChild);
        host.KeyDown(KeyCode.F7);
        host.KeyDown(KeyCode.F10);
        Assert.NotNull(CurrentSplit());
        Assert.Throws<ObjectDisposedException>(() => previous.CaptureState());
        host.PointerDown(800, 150, CrystalMouseButton.Left);
        host.PointerUp(800, 150, CrystalMouseButton.Left);
        Assert.Same(borrowedChild, panel.Host.FocusedLeaf);
        Assert.Equal(CrystalCursor.Text, panel.Host.ResolveCursor()?.GetStandardCursor());

        LayoutProposition? CurrentSplit() => host.Accepted?.Children[0].Proposition.Children
            .Select(slot => slot.Proposition).FirstOrDefault(plan => plan.Presentation == "Splitter");

        object? FocusDivider(CrystalPanelSession current, LayoutProposition plan)
        {
            var slot = current.Accepted!.Children[0].Proposition.Children.Single(item => item.Proposition == plan);
            Assert.True(current.PointerDown((int)(slot.Offset.X + plan.Size.Width / 2 + 2),
                (int)slot.Offset.Y + 40, CrystalMouseButton.Left));
            return panel.Host.FocusedChild;
        }
    }
}
