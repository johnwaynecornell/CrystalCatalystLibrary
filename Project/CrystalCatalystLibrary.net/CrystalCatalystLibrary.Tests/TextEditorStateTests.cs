using System.Drawing;
using System.Text.Json.Nodes;
using CrystalCatalystLibrary.net;
using Xunit;

namespace CrystalCatalystLibrary.Tests;

public class TextEditorStateTests
{
    private static readonly RectangleF Viewport = new(0, 0, 120, 68);
    private static readonly string LongLine = new('W', 100);

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void RoundTripRestoresReversedSelectionAndViewportIntoReplacement(bool multiline, bool wrap)
    {
        string text = multiline ? string.Join('\n', Enumerable.Repeat(LongLine, 20)) : LongLine;
        JsonObject state;
        PointF expected;
        using (var original = Create(Viewport, text, multiline, wrap))
        {
            original.SetFocus(true);
            original.KeyDown(KeyCode.Home, false, true);
            original.KeyDown(KeyCode.Right, false, false);
            original.KeyDown(KeyCode.Left, true, false);
            original.ScrollBy(34, 180);
            expected = original.ScrollOffset;
            Assert.Equal(wrap ? 0f : 34f, expected.X);
            if (multiline) Assert.True(expected.Y > 0);
            else Assert.Equal(0f, expected.Y);

            var persist = Assert.IsAssignableFrom<ICrystalStatePersist>(original);
            state = persist.CaptureState();
            var other = persist.CaptureState();
            other["caret"] = 8;
            Assert.Equal(0, state["caret"]!.GetValue<int>());
            Assert.Equal(expected, original.ScrollOffset);
            Assert.Equal(0, original.Caret);
            Assert.Equal("W", original.SelectedText);
        }

        using var replacement = Create(RectangleF.Empty, text, multiline, wrap);
        var parsed = JsonNode.Parse(state.ToJsonString())!.AsObject();
        string before = parsed.ToJsonString();
        replacement.RestoreState(parsed);
        Assert.Equal(before, parsed.ToJsonString());
        Assert.Equal(before, replacement.CaptureState().ToJsonString());
        Assert.Equal(0, replacement.Caret);
        Assert.Equal("W", replacement.SelectedText);
        parsed["horizontalOffset"] = 0;
        parsed["verticalOffset"] = 0;
        replacement.SetFocus(true);
        _ = replacement.ScrollOffset;
        replacement.Bounds = Viewport;
        Assert.Equal(expected, replacement.ScrollOffset);
        Assert.Equal(text, replacement.Text);

        replacement.KeyDown(KeyCode.Right, true, false);
        Assert.Equal(1, replacement.Caret);
        Assert.Equal(0, replacement.SelectionLength);
    }

    [Fact]
    public void RestoreReconcilesTextBoundariesAndExtentAndOnlyRequestsRedraw()
    {
        using var editor = Create(new RectangleF(0, 0, 300, 200), "a\u0301😃\tZ");
        editor.IsReadOnly = true;
        int layout = 0, redraw = 0, changed = 0;
        ((ICrystalInvalidation)editor).LayoutChanged += () => layout++;
        editor.RedrawRequested += () => redraw++;
        editor.Changed += () => changed++;
        editor.RestoreState(State(3, 1, 900, 900));
        Assert.Equal(4, editor.Caret);
        Assert.Equal("😃", editor.SelectedText);
        Assert.Equal(PointF.Empty, editor.ScrollOffset);
        Assert.Equal("a\u0301😃\tZ", editor.Text);
        Assert.True(editor.IsReadOnly);
        Assert.False(editor.IsFocused);
        Assert.Equal((0, 1, 0), (layout, redraw, changed));

        editor.RestoreState(State(5, 4));
        Assert.Equal("\t", editor.SelectedText);
        editor.Text = "";
        editor.RestoreState(State(200, -10, 900, 900));
        Assert.Equal(0, editor.Caret);
        Assert.Equal(0, editor.SelectionLength);
        Assert.Equal(PointF.Empty, editor.ScrollOffset);
    }

    [Fact]
    public void RestoreClampsSavedOffsetAgainstReplacementViewport()
    {
        using var source = Create(Viewport, LongLine);
        source.ScrollBy(10000, 0);
        var state = source.CaptureState();
        using var replacement = Create(new RectangleF(0, 0, 260, 68), LongLine);
        replacement.RestoreState(state);
        Assert.InRange(replacement.ScrollOffset.X, 1, source.ScrollOffset.X - 1);
    }

    [Theory]
    [InlineData("version", "2")]
    [InlineData("selectionAnchor", "null")]
    [InlineData("caret", "1.5")]
    [InlineData("horizontalOffset", "\"33\"")]
    [InlineData("verticalOffset", "1e100")]
    public void InvalidRestoreDoesNotChangePendingState(string field, string value)
    {
        using var editor = Create(RectangleF.Empty, LongLine);
        editor.RestoreState(State(6, 2, 30, 0));
        string before = editor.CaptureState().ToJsonString();
        var invalid = State(7, 3);
        invalid[field] = JsonNode.Parse(value);
        int redraw = 0;
        editor.RedrawRequested += () => redraw++;
        Assert.Throws<ArgumentException>(() => editor.RestoreState(invalid));
        Assert.Equal(before, editor.CaptureState().ToJsonString());
        Assert.Equal(0, redraw);
        editor.Bounds = Viewport;
        Assert.Equal(30f, editor.ScrollOffset.X);
    }

    [Theory]
    [InlineData("navigation")]
    [InlineData("scroll")]
    [InlineData("text")]
    public void ExplicitChangesSupersedePendingScroll(string action)
    {
        using var editor = Create(RectangleF.Empty, LongLine);
        editor.RestoreState(State(6, 2, 30, 0));
        switch (action)
        {
            case "navigation": editor.KeyDown(KeyCode.Home, false, true); break;
            case "scroll": editor.ScrollBy(0, 0); break;
            case "text": editor.Text += "different"; break;
        }
        editor.Bounds = Viewport;
        Assert.Equal(PointF.Empty, editor.ScrollOffset);
    }

    [Fact]
    public void ReadOnlyGuardsMutationAndClipboardRequestsWhilePreservingInteraction()
    {
        using var editor = Create(Viewport, LongLine + "\nsecond", multiline: true);
        editor.SetFocus(true);
        editor.IsReadOnly = true;
        string? clipboard = null;
        int requests = 0, changed = 0;
        editor.WriteClipboardText = value => clipboard = value;
        editor.RequestClipboardText = () => requests++;
        editor.Changed += () => changed++;
        editor.KeyDown(KeyCode.A, false, true);
        string selected = editor.SelectedText;
        Assert.Equal(editor.Text, selected);

        editor.TextInput("a");
        editor.Paste("b");
        Assert.False(editor.HandleTab(false));
        foreach (var key in new[] { KeyCode.BackSpace, KeyCode.Delete, KeyCode.Tab, KeyCode.Enter, KeyCode.KP_Enter })
            editor.KeyDown(key, false, false);
        editor.KeyDown(KeyCode.X, false, true);
        editor.KeyDown(KeyCode.V, false, true);
        editor.KeyDown(KeyCode.Insert, true, false);
        editor.KeyDown(KeyCode.KP_Insert, true, false);
        Assert.Null(clipboard);
        Assert.Equal(0, requests);
        Assert.Equal(0, changed);
        Assert.Equal(selected, editor.Text);
        Assert.Equal(selected, editor.SelectedText);
        foreach (var key in new[] { KeyCode.C, KeyCode.Insert, KeyCode.KP_Insert })
        {
            clipboard = null;
            editor.KeyDown(key, false, true);
            Assert.Equal(selected, clipboard);
        }

        editor.KeyDown(KeyCode.Home, false, true);
        editor.KeyDown(KeyCode.Delete, false, false);
        Assert.Equal(0, editor.SelectionLength);
        editor.KeyDown(KeyCode.Right, false, false);
        editor.KeyDown(KeyCode.BackSpace, false, false);
        Assert.Equal(1, editor.Caret);
        Assert.Equal(0, editor.SelectionLength);
        editor.ScrollBy(35, 0);
        Assert.Equal(35f, editor.ScrollOffset.X);
        editor.ScrollBy(-35, 0);
        editor.PointerDown(new PointF(0, 4), CrystalMouseButton.Left);
        editor.PointerMove(new PointF(60, 4));
        editor.PointerUp(new PointF(60, 4), CrystalMouseButton.Left);
        Assert.NotEmpty(editor.SelectedText);
        Assert.True(editor.IsFocused);

        editor.Text = "new";
        editor.RestoreState(State(0, 1));
        Assert.Equal("n", editor.SelectedText);
        editor.IsReadOnly = false;
        editor.TextInput("y");
        Assert.Equal("yew", editor.Text);
        Assert.True(editor.HandleTab(false));
        Assert.Equal("y\tew", editor.Text);
    }

    private static JsonObject State(int caret, int anchor, float x = 0, float y = 0) => new()
    {
        ["version"] = 1,
        ["caret"] = caret,
        ["selectionAnchor"] = anchor,
        ["horizontalOffset"] = x,
        ["verticalOffset"] = y
    };

    private static CrystalTextEditor Create(RectangleF bounds, string text, bool multiline = false, bool wrap = false) =>
        new(bounds) { Options = new() { MultiLine = multiline, WordWrap = wrap, AcceptsTab = true }, Text = text };
}
