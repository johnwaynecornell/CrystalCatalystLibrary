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

    [Fact]
    public void RealizedListOwnerWithdrawalPreventsStaleAction()
    {
        using var font = new SKFont(SKTypeface.Default, 14);
        var source = new CrystalListSource();
        int released = 0, invoked = 0;
        var item = CrystalListItem.Create(LayoutFulfillment.FixedHeight(40),
            () => new CrystalTextEditor(RectangleF.Empty) { Text = "row", ContextMenuProvider = (editor, p) =>
                CrystalContextMenu.Create(p ?? PointF.Empty, "Row", [new("Run", () => invoked++)], font) },
            CrystalPresentation.ForEditor, editor => { editor.Dispose(); released++; });
        source.Add(item);
        using var list = new CrystalList(source);
        list.Bounds = new(0, 0, 350, 200);
        using var popup = new CrystalContextualPopup();
        var request = Assert.IsType<CrystalContextRequest>(list.GetContextRequest(new PointF(20, 20)));
        Assert.True(popup.Show(request, new(0, 0, 350, 200)));
        source.Remove(item);
        Assert.Equal(1, released);
        popup.KeyDown(KeyCode.Enter, false, false);
        Assert.False(popup.IsVisible);
        Assert.Equal(0, invoked);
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
