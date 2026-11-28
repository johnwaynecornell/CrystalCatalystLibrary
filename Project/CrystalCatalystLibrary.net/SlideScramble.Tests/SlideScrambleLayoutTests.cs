using System.Drawing;
using CrystalCatalystLibrary.net;
using SkiaSharp;
using Xunit;
using static SlideScramble.SlideScrambleLayout;

namespace SlideScramble.Tests;

public class SlideScrambleLayoutTests
{
    private static readonly Constraints Limits = Constraints.Session(9);

    [Theory]
    [InlineData(850, 700, 6, 3, true)]
    [InlineData(850, 700, 6, 6, false)]
    [InlineData(850, 700, 3, 6, false)]
    [InlineData(850, 700, 9, 3, true)]
    [InlineData(850, 700, 2, 9, false)]
    [InlineData(1600, 700, 9, 3, false)]
    [InlineData(350, 850, 3, 6, true)]
    public void ChoosesArrangementAndFitsBoardAndControls(int width, int height, int columns, int rows,
        bool stacked)
    {
        var request = new Request(width, height, columns, rows, true, Limits);
        Snapshot layout = Calculate(request);
        Assert.Equal(layout, Calculate(request));
        Assert.Equal(stacked ? Arrangement.Stacked : Arrangement.SideBySide, layout.Arrangement);
        CheckBoard(request, layout);
        CheckMedia(request, layout);
    }

    [Theory]
    [InlineData(6, 3)]
    [InlineData(6, 6)]
    [InlineData(3, 6)]
    [InlineData(9, 3)]
    [InlineData(2, 9)]
    public void HiddenMediaKeepsTheOriginalCenteredBoard(int columns, int rows)
    {
        var request = new Request(850, 700, columns, rows, false, Limits);
        Snapshot layout = Calculate(request);
        Assert.Equal(Arrangement.BoardOnly, layout.Arrangement);
        Assert.Null(layout.Media);
        Assert.False(layout.MediaDeferred);
        Assert.Equal(new RectangleF(20, 62, 810, 582), layout.BoardRegion);
        Assert.Equal(Math.Min(810f / columns, 582f / rows), layout.CellSize);
        CheckBoard(request, layout);
    }

    [Theory]
    [InlineData(280, 416, true)]
    [InlineData(279, 416, false)]
    [InlineData(280, 415, false)]
    [InlineData(444, 324, true)]
    [InlineData(443, 324, false)]
    [InlineData(444, 323, false)]
    [InlineData(1, 1, false)]
    public void DefersMediaWhenMinimumsCannotBeMet(int width, int height, bool fits)
    {
        var request = new Request(width, height, 6, 3, true, Limits);
        Snapshot layout = Calculate(request);
        Assert.Equal(!fits, layout.MediaDeferred);
        CheckBoard(request, layout);
        if (fits)
        {
            CheckMedia(request, layout);
            Assert.Equal(Limits.MinimumCellSize, layout.CellSize);
            Assert.Equal(3, layout.Media!.Value.Columns);
        }
        else
        {
            Assert.Equal(Calculate(request with { ShowMedia = false }), layout with { MediaDeferred = false });
        }
    }

    [Fact]
    public void ResizeUsesTheSameTieBreakInBothDirections()
    {
        var request = new Request(850, 590, 6, 3, true, Limits);
        var shorter = Calculate(request);
        var taller = Calculate(request with { Height = 593 });

        Assert.Equal(Arrangement.SideBySide, shorter.Arrangement);
        Assert.Equal(Arrangement.Stacked, taller.Arrangement);
        Assert.Equal(shorter, Calculate(request));

        Arrangement previous = shorter.Arrangement;
        int switches = 0;
        for (int height = 570; height <= 615; height++)
        {
            var resized = request with { Height = height };
            var layout = Calculate(resized);
            if (layout.Arrangement != previous) switches++;
            previous = layout.Arrangement;
            CheckBoard(resized, layout);
            CheckMedia(resized, layout);
        }

        Assert.Equal(1, switches);
    }

    [Fact]
    public void FilenameEditorReceivesPanelCoordinatesAcrossArrangementChanges()
    {
        using var font = new SKFont(SKTypeface.Default, 14);
        var editor = new CrystalTextEditor(RectangleF.Empty, font);
        var interaction = new CrystalInteraction();
        interaction.Add(editor);
        var request = new Request(850, 700, 9, 3, true, Limits);
        var stacked = Calculate(request).Media!.Value;
        var side = Calculate(request with { Width = 1600 }).Media!.Value;

        editor.Bounds = stacked.FilenameBounds;
        interaction.PointerDown(editor.Bounds.X + 4, editor.Bounds.Y + 4, CrystalMouseButton.Left);
        Assert.True(editor.IsFocused);
        interaction.TextInput("session");
        Assert.Equal("session", editor.Text);
        interaction.PointerUp(editor.Bounds.X + 4, editor.Bounds.Y + 4, CrystalMouseButton.Left);

        editor.Bounds = side.FilenameBounds;
        interaction.PointerDown(stacked.FilenameBounds.X + 4, stacked.FilenameBounds.Y + 4, CrystalMouseButton.Left);
        Assert.False(editor.IsFocused);
        interaction.PointerDown(editor.Bounds.X + 4, editor.Bounds.Y + 4, CrystalMouseButton.Left);
        Assert.True(editor.IsFocused);
        interaction.Remove(editor);
        Assert.False(editor.IsFocused);
    }

    private static void CheckBoard(Request request, Snapshot layout)
    {
        var board = layout.BoardBounds;
        var region = layout.BoardRegion;
        Assert.True(layout.CellSize > 0);
        Assert.Equal(layout.CellSize, board.Width / request.Columns, 4);
        Assert.Equal(layout.CellSize, board.Height / request.Rows, 4);
        Assert.Equal(region.Left + region.Width / 2, board.Left + board.Width / 2, 4);
        Assert.Equal(region.Top + region.Height / 2, board.Top + board.Height / 2, 4);
        AssertContained(region, board);
        AssertContained(new RectangleF(0, 0, request.Width, request.Height), region);
    }

    private static void CheckMedia(Request request, Snapshot layout)
    {
        Assert.False(layout.MediaDeferred);
        Assert.True(layout.Media.HasValue);
        var panel = layout.Media.Value;
        Assert.InRange(panel.Bounds.Width, Limits.MinimumMediaWidth, Limits.PreferredMediaWidth);
        Assert.True(layout.CellSize >= Limits.MinimumCellSize);
        AssertContained(RectangleF.FromLTRB(20, 62, request.Width - 20, request.Height - 56), panel.Bounds);
        var frame = layout.BoardBounds;
        frame.Inflate(Limits.BoardInset, Limits.BoardInset);
        Assert.False(frame.IntersectsWith(panel.Bounds));
        Assert.False(layout.BoardRegion.IntersectsWith(panel.Bounds));

        AssertContained(panel.Bounds, panel.FilenameBounds);
        Assert.Equal(24, panel.FilenameBounds.Height);
        for (int index = 0; index < Limits.ButtonCount; index++)
        {
            var button = panel.Button(index);
            AssertContained(panel.Bounds, button);
            Assert.True(button.Width >= 62);
            Assert.Equal(25, button.Height);
            Assert.False(button.IntersectsWith(panel.FilenameBounds));
            for (int earlier = 0; earlier < index; earlier++)
                Assert.False(button.IntersectsWith(panel.Button(earlier)));
        }
    }

    private static void AssertContained(RectangleF outer, RectangleF inner)
    {
        const float epsilon = 0.001f;
        outer.Inflate(epsilon, epsilon);
        Assert.True(outer.Contains(inner), $"Expected {inner} to fit inside {outer}");
    }
}
