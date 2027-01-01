using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using CrystalSkia.net;
using CrystalUIShowcase;
using SkiaSharp;
using Xunit;

namespace CrystalCatalystLibrary.Tests;

public sealed class CrystalContextualTests
{
    [Fact]
    public void TextCapabilitiesShareEditingCommandsAndRespectReadOnlyAndClipboard()
    {
        using var editor = new CrystalTextEditor(new(0, 0, 240, 34)) { Text = "alpha beta" };
        string? clipboard = null;
        editor.WriteClipboardText = s => clipboard = s;
        editor.RequestClipboardText = () => editor.Paste(clipboard!);
        editor.ClipboardTextAvailable = () => clipboard is not null;
        var actions = CrystalContextMenu.TextActions(editor);
        Assert.False(actions[0].Enabled);
        Assert.False(actions[2].Enabled);
        editor.KeyDown(KeyCode.A, false, true);
        Assert.True(actions[0].Enabled);
        actions[1].Execute();
        Assert.Equal("alpha beta", clipboard);
        editor.IsReadOnly = true;
        Assert.True(actions[1].Enabled);
        Assert.False(actions[0].Enabled);
        Assert.False(actions[2].Enabled);
        actions[0].Execute();
        actions[3].Execute();
        Assert.Equal("alpha beta", editor.Text);
        editor.IsReadOnly = false;
        actions[0].Execute();
        Assert.Empty(editor.Text);
        editor.KeyDown(KeyCode.V, false, true);
        Assert.Equal("alpha beta", editor.Text);
        actions[4].Execute();
        actions[3].Execute();
        Assert.Empty(editor.Text);
        Assert.False(CrystalContextMenu.HasPlainText(["image/png"]));
        Assert.True(CrystalContextMenu.HasPlainText(["UTF8_STRING"]));
        Assert.True(CrystalContextMenu.HasPlainText(null));
    }

    [Fact]
    public void NestedRoutingFocusAndDeferredConstructionCloseWithoutClickThrough()
    {
        using var panel = new ContextPanel();
        using var font = new SKFont(SKTypeface.Default, 14);
        int constructed = 0, released = 0, outer = 0, accelerator = 0;
        panel.Host.ContextMenuProvider = _ => { outer++; return null; };
        panel.Editor.ContextMenuProvider = (editor, position) =>
        {
            var request = CrystalContextMenu.Text(editor, position, font);
            return request with { Create = popup =>
            {
                constructed++;
                var presentation = request.Create(popup);
                return presentation with { Release = () => released++ };
            }};
        };
        using var session = new CrystalPanelSession(panel, false, new()
        {
            HandleCommand = _ => { accelerator++; return true; }
        }, () => {}, _ => {});
        session.Resize(400, 280);
        session.Draw();
        Assert.Equal(0, constructed);

        panel.Editor.SelectAll();
        session.PointerDown(35, 25, CrystalMouseButton.Right);
        session.PointerUp(35, 25, CrystalMouseButton.Right);
        Assert.True(session.ContextualPopup.IsVisible);
        Assert.Equal(new PointF(35, 25), session.ContextualPopup.Bounds.Location);
        Assert.Equal("draft", panel.Editor.SelectedText);
        Assert.True(panel.Editor.IsFocused);
        Assert.Equal(0, outer);
        Assert.Equal(1, constructed);

        session.KeyDown(KeyCode.Escape);
        Assert.False(session.ContextualPopup.IsVisible);
        Assert.True(panel.Editor.IsFocused);
        Assert.Equal(1, released);
        Assert.Equal(0, accelerator);

        session.KeyDown(KeyCode.Shift_Left);
        session.KeyDown(KeyCode.F10);
        session.KeyUp(KeyCode.Shift_Left);
        Assert.True(session.ContextualPopup.IsVisible);
        session.PointerDown(399, 279, CrystalMouseButton.Left);
        session.PointerUp(399, 279, CrystalMouseButton.Left);
        Assert.False(session.ContextualPopup.IsVisible);
        Assert.Equal("draft", panel.Editor.SelectedText);
        Assert.Equal(2, released);

        session.KeyDown(KeyCode.Menu);
        Assert.True(session.ContextualPopup.IsVisible);
        panel.RemoveEditor();
        session.KeyDown(KeyCode.Enter);
        Assert.False(session.ContextualPopup.IsVisible);
        Assert.Equal(3, released);
        Assert.Equal(0, accelerator); // stale menu Enter was not redirected
        Assert.Equal("draft", panel.Editor.Text);
    }

    [Fact]
    public void InheritedFallbackHonorsActualEditorNearestScopeLocalOverrideAndExplicitDecline()
    {
        using var panel = new ContextPanel();
        using var font = new SKFont(SKTypeface.Default, 14);
        int outer = 0, inner = 0, local = 0, objectMenu = 0, accelerator = 0;
        PointF? invokedAt = null;
        panel.Host.ContextFallbackProvider = (target, position) =>
        {
            Assert.Same(panel.Editor, target);
            invokedAt = position;
            outer++;
            return CrystalContextMenu.Text(panel.Editor, position, font);
        };
        panel.Host.ContextMenuProvider = _ => { objectMenu++; return null; };
        panel.Inner.ContextFallbackProvider = (target, position) =>
        {
            Assert.Same(panel.Editor, target);
            invokedAt = position;
            inner++;
            return CrystalContextMenu.Text(panel.Editor, position, font);
        };
        using var session = new CrystalPanelSession(panel, false, new()
        {
            HandleCommand = _ => { accelerator++; return true; }
        }, () => {}, _ => {});
        session.Resize(400, 280);
        session.Draw();
        Assert.Equal(0, inner);
        panel.Editor.SelectAll();
        RightClick();
        Assert.Equal(1, inner);
        Assert.Equal(0, outer);
        Assert.Equal(new PointF(17, 11), invokedAt);
        Assert.Equal(new PointF(35, 25), session.ContextualPopup.Bounds.Location);
        Assert.True(panel.Editor.IsFocused);
        Assert.Equal("draft", panel.Editor.SelectedText);
        session.KeyDown(KeyCode.Escape);

        // A nullable local policy can defer to the enclosing policy.
        panel.Inner.ContextFallbackProvider = (_, _) => null;
        session.KeyDown(KeyCode.Menu);
        Assert.True(session.ContextualPopup.IsVisible);
        Assert.Null(invokedAt);
        Assert.Equal(1, outer);
        panel.Host.ContextFallbackProvider = null;
        session.KeyDown(KeyCode.Enter);
        Assert.False(session.ContextualPopup.IsVisible);
        Assert.Equal(0, accelerator);

        panel.Host.ContextFallbackProvider = (_, position) =>
        {
            outer++;
            return CrystalContextMenu.Text(panel.Editor, position, font);
        };
        panel.Editor.ContextMenuProvider = (field, position) =>
        {
            local++;
            return CrystalContextMenu.Text(field, position, font);
        };
        RightClick();
        Assert.Equal(1, local);
        Assert.Equal(1, outer);
        session.KeyDown(KeyCode.Escape);
        panel.Editor.ContextMenuProvider = (_, _) => null;
        RightClick();
        Assert.Equal(2, outer);
        panel.Editor.AllowContextFallback = false;
        session.KeyDown(KeyCode.Enter);
        Assert.False(session.ContextualPopup.IsVisible);
        RightClick();
        Assert.False(session.ContextualPopup.IsVisible);
        session.KeyDown(KeyCode.Menu);
        Assert.False(session.ContextualPopup.IsVisible);
        Assert.Equal(2, outer);
        Assert.Equal(0, objectMenu);
        Assert.Equal(0, accelerator);

        // Explicitly disabling fallback does not disable a deliberate local offering.
        panel.Editor.ContextMenuProvider = (field, position) => CrystalContextMenu.Text(field, position, font);
        RightClick();
        Assert.True(session.ContextualPopup.IsVisible);
        session.KeyDown(KeyCode.Escape);
        Assert.Equal("draft", panel.Editor.Text);

        void RightClick()
        {
            session.PointerDown(35, 25, CrystalMouseButton.Right);
            session.PointerUp(35, 25, CrystalMouseButton.Right);
        }
    }

    [Fact]
    public void PopupForwardsFallbackAndWithdrawsItWhenContentCloses()
    {
        using var editor = new CrystalTextEditor(new(0, 0, 180, 30));
        using var font = new SKFont(SKTypeface.Default, 14);
        using var overlay = new CrystalContextualPopup();
        var popup = new CrystalPopupHost();
        var surface = new RectangleF(0, 0, 400, 300);
        popup.Show(editor, surface);
        var request = popup.ResolveContext(new PointF(10, 5), (target, at) =>
        {
            Assert.Same(editor, target);
            Assert.Equal(new PointF(10, 5), at);
            return CrystalContextMenu.Text(editor, at, font);
        }).Request;
        Assert.NotNull(request);
        Assert.True(overlay.Show(request!, surface));
        popup.Close();
        Assert.False(overlay.Refresh());
    }

    [Fact]
    public void ActionRevalidationAndPlacementRemainIndependentOfStyle()
    {
        using var font = new SKFont(SKTypeface.Default, 14);
        using var overlay = new CrystalContextualPopup();
        bool enabled = true;
        int invoked = 0;
        var request = CrystalContextMenu.Create(new(99, 99), "Commands",
            [new("Disabled", () => invoked++, () => false),
             new("Conditional", () => invoked++, () => enabled)],
            font, new() { Width = 240, Foreground = SKColors.Magenta });
        var area = new RectangleF(0, 0, 100, 100);
        Assert.True(overlay.Show(request, area));
        Assert.True(area.Contains(overlay.Bounds));
        enabled = false;
        overlay.KeyDown(KeyCode.Enter, false, false);
        Assert.Equal(0, invoked);
        enabled = true;
        overlay.KeyDown(KeyCode.Enter, false, false);
        Assert.Equal(1, invoked);
        Assert.False(overlay.IsVisible);
    }

    [Fact]
    public void NoProviderLeavesEditorIndependentAndResizeWithdrawsOverlay()
    {
        using var panel = new ContextPanel();
        using var font = new SKFont(SKTypeface.Default, 14);
        using var session = new CrystalPanelSession(panel, false, new(), () => {}, _ => {});
        session.Resize(400, 280);
        session.PointerDown(35, 25, CrystalMouseButton.Right);
        Assert.False(session.ContextualPopup.IsVisible);
        panel.Editor.ContextMenuProvider = (editor, position) => CrystalContextMenu.Text(editor, position, font);
        session.PointerDown(35, 25, CrystalMouseButton.Right);
        Assert.True(session.ContextualPopup.IsVisible);
        session.Resize(200, 150);
        Assert.False(session.ContextualPopup.IsVisible);
        session.PointerDown(35, 25, CrystalMouseButton.Right);
        Assert.True(session.ContextualPopup.IsVisible);
        session.FocusLost();
        Assert.False(session.ContextualPopup.IsVisible);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RealizedListOwnerWithdrawalPreventsStaleAction(bool inherited)
    {
        using var font = new SKFont(SKTypeface.Default, 14);
        var source = new CrystalListSource();
        int released = 0, invoked = 0;
        var item = CrystalListItem.Create(LayoutFulfillment.FixedHeight(40),
            () => new CrystalTextEditor(RectangleF.Empty) { Text = "row", ContextMenuProvider = inherited ? null : (editor, p) =>
                CrystalContextMenu.Create(p ?? PointF.Empty, "Row", [new("Run", () => invoked++)], font) },
            CrystalPresentation.ForEditor, editor => { editor.Dispose(); released++; });
        source.Add(item);
        using var list = new CrystalList(source);
        list.Bounds = new(0, 0, 350, 200);
        using var popup = new CrystalContextualPopup();
        var request = Assert.IsType<CrystalContextRequest>(list.ResolveContext(new PointF(20, 20), (target, p) =>
        {
            Assert.True(inherited);
            Assert.IsType<CrystalTextEditor>(target);
            return CrystalContextMenu.Create(p ?? PointF.Empty, "Row", [new("Run", () => invoked++)], font);
        }).Request);
        Assert.True(popup.Show(request, new(0, 0, 350, 200)));
        source.Remove(item);
        Assert.Equal(1, released);
        popup.KeyDown(KeyCode.Enter, false, false);
        Assert.False(popup.IsVisible);
        Assert.Equal(0, invoked);
    }

    [Fact]
    public void ScrollingWithdrawsInheritedEditorContextAndBoundsDoNotAcquireRows()
    {
        using var font = new SKFont(SKTypeface.Default, 14);
        int acquired = 0, released = 0, invoked = 0;
        var items = Enumerable.Range(0, 32).Select(index =>
            CrystalListItem.Create(LayoutFulfillment.FixedHeight(40),
                () => { acquired++; return new CrystalTextEditor(RectangleF.Empty) { Text = $"Row {index}" }; },
                CrystalPresentation.ForEditor, editor => { released++; editor.Dispose(); })).ToArray();
        var source = new CrystalListSource();
        source.ReplaceAll(items);
        using var list = new CrystalList(source);
        list.Bounds = new(0, 0, 350, 200);
        int before = acquired;
        Assert.True(list.ItemBounds(items[^1]).Top > 200);
        Assert.Equal(before, acquired);
        using var popup = new CrystalContextualPopup();
        var request = Request();
        Assert.True(popup.Show(request, new(0, 0, 350, 200)));
        list.ScrollTo(float.MaxValue);
        Assert.True(released > 0);
        popup.KeyDown(KeyCode.Enter, false, false);
        Assert.False(popup.IsVisible);
        Assert.Equal(0, invoked);

        list.ScrollTo(0);
        Assert.True(popup.Show(Request(), new(0, 0, 350, 200)));
        popup.KeyDown(KeyCode.Down, false, false);
        popup.KeyDown(KeyCode.Enter, false, false);
        Assert.Equal(1, invoked);
        list.Dispose();
        Assert.Equal(acquired, released);

        CrystalContextRequest Request() => Assert.IsType<CrystalContextRequest>(
            list.ResolveContext(new PointF(20, 20), (target, position) =>
            {
                Assert.Equal("Row 0", Assert.IsType<CrystalTextEditor>(target).Text);
                return CrystalContextMenu.Create(position ?? PointF.Empty, "Row", [new("Inspect", () => invoked++)], font);
            }).Request);
    }

    [Fact]
    public void ShowcaseContextPageDrawsAtWideAndConstrainedSizes()
    {
        using var panel = new ShowcasePanel(new CrystalPanelServices
        {
            ReadClipboard = () => "specimen", WriteClipboard = _ => {}, ClipboardFormats = () => ["text/plain"]
        });
        string? screenshot = Environment.GetEnvironmentVariable("CRYSTAL_CONTEXT_SCREENSHOT");
        using var session = new CrystalPanelSession(panel, false, new() { HandleCommand = panel.Handle }, () => {}, frame =>
        {
            if (screenshot is not null && frame.Width == 1120)
            {
                using var png = frame.Encode(SKEncodedImageFormat.Png, 100);
                using var file = File.Create(screenshot);
                png.SaveTo(file);
            }
        });
        session.Resize(1120, 760);
        for (int i = 0; i < 2; i++)
        {
            session.PointerDown(1000, 20, CrystalMouseButton.Left);
            session.PointerUp(1000, 20, CrystalMouseButton.Left);
            session.Draw();
        }
        session.PointerDown(40, 87, CrystalMouseButton.Left);
        session.PointerUp(40, 87, CrystalMouseButton.Left);
        session.KeyDown(KeyCode.Control_Left);
        session.KeyDown(KeyCode.A);
        session.KeyUp(KeyCode.Control_Left);
        session.PointerDown(40, 87, CrystalMouseButton.Right);
        session.PointerUp(40, 87, CrystalMouseButton.Right);
        Assert.True(session.ContextualPopup.IsVisible);
        session.Draw();
        session.Resize(360, 300);
        Assert.False(session.ContextualPopup.IsVisible);
        session.PointerDown(40, 85, CrystalMouseButton.Right);
        Assert.True(session.ContextualPopup.IsVisible);
        session.Draw();
    }

    private sealed class ContextPanel : ICrystalPanel
    {
        internal CrystalTextEditor Editor { get; } = new(RectangleF.Empty) { Text = "draft" };
        private readonly CrystalLayoutHost inner;
        internal CrystalLayoutHost Inner => inner;
        private readonly LayoutParticipant field;
        public CrystalLayoutHost Host { get; }
        public ContextPanel()
        {
            field = new((o, s, _) => [new(o, s, "Text")],
                (p, at) => Editor.Bounds = new(at.X, at.Y, p.Size.Width, p.Size.Height));
            inner = new(field) { Padding = new(7, 5) };
            inner.Bind(field, Editor);
            Host = new(inner.Layout) { Padding = new(11, 9) };
            Host.Bind(inner);
        }
        internal void RemoveEditor() => inner.Unbind(field);
        public event Action? LayoutChanged { add {} remove {} }
        public event Action? RedrawRequested { add {} remove {} }
        public void Dispose() { Host.Dispose(); inner.Dispose(); Editor.Dispose(); }
    }
}
