using CrystalCatalystLibrary.net;
using CrystalSkia.net;
using CrystalTextEditorDemo;
using Xunit;

namespace CrystalCatalystLibrary.Tests;

public sealed class TextEditorDemoTests
{
    [Fact]
    public void ReplacementWithdrawsContextAndPreservesDirectEditorAndSelection()
    {
        string? clipboard = null;
        using var panel = new EditorPanel(new() {
            WriteClipboard = value => clipboard = value,
            ReadClipboard = () => clipboard,
            ClipboardFormats = () => ["text/plain"]
        });
        using var session = new CrystalPanelSession(panel, false, new()
        {
            HandleCommand = panel.HandleCommand
        }, () => {}, _ => {});
        session.Resize(900, 550);
        session.Draw();
        session.PointerDown(150, 240, CrystalMouseButton.Left);
        session.PointerUp(150, 240, CrystalMouseButton.Left);
        var original = Assert.IsType<CrystalTextEditor>(panel.Host.FocusedLeaf);
        original.SelectAll();
        string selection = original.SelectedText;
        Assert.NotEmpty(selection);
        session.KeyDown(KeyCode.Menu);
        Assert.True(session.ContextualPopup.IsVisible);
        session.KeyDown(KeyCode.Escape);
        Assert.True(original.IsFocused);
        session.KeyDown(KeyCode.F5);
        session.KeyDown(KeyCode.Menu);
        Assert.True(session.ContextualPopup.IsVisible);

        // Replacement may also be initiated by the owner while a popup is open.
        Assert.True(panel.HandleCommand(new(KeyCode.F7, false, false, false)));
        var replacement = Assert.IsType<CrystalTextEditor>(panel.Host.FocusedLeaf);
        Assert.NotSame(original, replacement);
        Assert.False(original.IsFocused);
        Assert.Equal(selection, replacement.SelectedText);
        session.KeyDown(KeyCode.Enter);
        Assert.False(session.ContextualPopup.IsVisible);
        Assert.Equal(selection, replacement.SelectedText);

        session.KeyDown(KeyCode.Menu);
        Assert.True(session.ContextualPopup.IsVisible);
        session.KeyDown(KeyCode.Escape);
        replacement.KeyDown(KeyCode.C, false, true);
        Assert.Equal(selection, clipboard);
        replacement.IsReadOnly = true;
        Assert.False(CrystalContextMenu.TextActions(replacement)[0].Enabled);
        Assert.True(CrystalContextMenu.TextActions(replacement)[1].Enabled);
    }
}
