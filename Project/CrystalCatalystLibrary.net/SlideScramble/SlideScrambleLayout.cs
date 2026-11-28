using System.Drawing;

namespace SlideScramble;

internal static class SlideScrambleLayout
{
    private const float PanelPadding = 12;
    private const float ButtonsTop = 68;
    private const float ButtonRowHeight = 30;
    private const float ButtonHeight = 25;
    private const float ButtonGap = 3;
    private const float MinimumButtonColumnWidth = 65;
    private const float StatusHeight = 48;
    private const float StackImprovement = 4;

    internal enum Arrangement { BoardOnly, SideBySide, Stacked }

    internal readonly record struct Constraints(
        float Header, float Footer, float HorizontalMargin, float BottomMargin,
        float BoardInset, float Gap, float MinimumCellSize,
        float MinimumMediaWidth, float PreferredMediaWidth, int ButtonCount)
    {
        public static Constraints Session(int buttonCount) => new(
            Header: 62, Footer: 36, HorizontalMargin: 20, BottomMargin: 20,
            BoardInset: 8, Gap: 12, MinimumCellSize: 24,
            MinimumMediaWidth: 240, PreferredMediaWidth: 320, ButtonCount: buttonCount);
    }

    internal readonly record struct Request(
        int Width, int Height, int Columns, int Rows, bool ShowMedia, Constraints Limits);

    internal readonly record struct Snapshot(
        Arrangement Arrangement, RectangleF BoardRegion, RectangleF BoardBounds,
        float CellSize, MediaPanel? Media, bool MediaDeferred);

    internal readonly record struct MediaPanel(RectangleF Bounds, int Columns)
    {
        public RectangleF FilenameBounds => new(Bounds.X + PanelPadding, Bounds.Y + 34, Bounds.Width - 2 * PanelPadding, 24);

        public RectangleF Button(int index)
        {
            float width = (Bounds.Width - 2 * PanelPadding) / Columns;
            return new RectangleF(Bounds.X + PanelPadding + index % Columns * width,
                Bounds.Y + ButtonsTop + index / Columns * ButtonRowHeight, width - ButtonGap, ButtonHeight);
        }
    }

    // CrystalLayout opportunity: splitting a content rectangle, fitting constrained children,
    // and returning window-relative bounds could be shared once another view needs them.
    // SlideScramble supplies the HUD reservations, board aspect ratio and Session control sizes.
    // The calculator receives only dimensions and presentation constraints. Drawing, input
    // focus, and puzzle or recording state belong to the callers of this snapshot.
    internal static Snapshot Calculate(Request request)
    {
        var limits = request.Limits;
        float width = Math.Max(1, request.Width);
        float height = Math.Max(1, request.Height);
        float margin = Math.Min(limits.HorizontalMargin, (width - 1) / 2);
        float top = Math.Min(limits.Header, height - 1);
        float bottom = Math.Clamp(height - limits.Footer - limits.BottomMargin, top + 1, height);
        var content = RectangleF.FromLTRB(margin, top, width - margin, bottom);

        if (!request.ShowMedia) return FitBoard(request, Arrangement.BoardOnly, content);

        var side = TryArrange(request, content, Arrangement.SideBySide);
        var stack = TryArrange(request, content, Arrangement.Stacked);

        // Prefer the stacked candidate only when it buys a visible improvement in tile size.
        // This deterministic tie-break avoids layout history and gives near-ties to the side panel.
        if (stack is { } stacked && (side is null || stacked.CellSize > side.Value.CellSize + StackImprovement))
            return stacked;
        return side ?? FitBoard(request, Arrangement.BoardOnly, content) with { MediaDeferred = true };
    }

    private static Snapshot? TryArrange(Request request, RectangleF content, Arrangement arrangement)
    {
        var limits = request.Limits;
        bool side = arrangement == Arrangement.SideBySide;
        float separation = limits.Gap + limits.BoardInset;
        float maxPanelWidth = side
            ? content.Width - request.Columns * limits.MinimumCellSize - separation
            : content.Width;
        if (maxPanelWidth < limits.MinimumMediaWidth) return null;

        float panelWidth = Math.Min(limits.PreferredMediaWidth, maxPanelWidth);
        int columns = Math.Clamp((int)((panelWidth - 2 * PanelPadding) / MinimumButtonColumnWidth),
            1, limits.ButtonCount);
        int buttonRows = (limits.ButtonCount + columns - 1) / columns;
        float panelHeight = ButtonsTop + buttonRows * ButtonRowHeight + StatusHeight;
        if (panelHeight > content.Height) return null;

        var panel = side
            ? new RectangleF(content.Right - panelWidth, content.Top + (content.Height - panelHeight) / 2,
                panelWidth, panelHeight)
            : new RectangleF(content.Left + (content.Width - panelWidth) / 2, content.Bottom - panelHeight,
                panelWidth, panelHeight);
        var boardRegion = side
            ? RectangleF.FromLTRB(content.Left, content.Top, panel.Left - separation, content.Bottom)
            : RectangleF.FromLTRB(content.Left, content.Top, content.Right, panel.Top - separation);
        var board = FitBoard(request, arrangement, boardRegion);
        return board.CellSize >= limits.MinimumCellSize
            ? board with { Media = new MediaPanel(panel, columns) }
            : null;
    }

    private static Snapshot FitBoard(Request request, Arrangement arrangement, RectangleF region)
    {
        float cell = Math.Max(0, Math.Min(region.Width / request.Columns, region.Height / request.Rows));
        float width = cell * request.Columns;
        float height = cell * request.Rows;
        var board = new RectangleF(region.X + (region.Width - width) / 2,
            region.Y + (region.Height - height) / 2, width, height);
        return new Snapshot(arrangement, region, board, cell, null, false);
    }
}
