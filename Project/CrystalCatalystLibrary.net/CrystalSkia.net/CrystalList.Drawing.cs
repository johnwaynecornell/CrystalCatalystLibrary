using CrystalCatalystLibrary.net;
using SkiaSharp;

namespace CrystalSkia.net;

public sealed partial class CrystalList
{
    private CrystalListStyle style = CrystalListStyle.Default;
    private Action<SKCanvas, SKRect>? drawFrame;
    private Action<SKCanvas, CrystalListItemVisual>? drawItemBackground, drawItemOverlay, drawUnfulfilled, drawItemDecoration;

    public CrystalListStyle Style
    {
        get => style;
        set
        {
            ThrowIfDisposed();
            ArgumentNullException.ThrowIfNull(value);
            Measure(value.Padding.Width, nameof(value));
            Measure(value.Padding.Height, nameof(value));
            if (value == style) return;
            bool geometryChanged = style.Padding != value.Padding;
            style = value;
            if (geometryChanged) InvalidateArrangement(); else RequestRedraw();
        }
    }

    public Action<SKCanvas, SKRect>? DrawFrame { get => drawFrame; set => SetPaint(ref drawFrame, value); }
    public Action<SKCanvas, CrystalListItemVisual>? DrawItemBackground { get => drawItemBackground; set => SetPaint(ref drawItemBackground, value); }
    /// <summary>Supplemental row drawing, clipped to the logical allocation and viewport, before content.</summary>
    public Action<SKCanvas, CrystalListItemVisual>? DrawItemDecoration { get => drawItemDecoration; set => SetPaint(ref drawItemDecoration, value); }
    public Action<SKCanvas, CrystalListItemVisual>? DrawItemOverlay { get => drawItemOverlay; set => SetPaint(ref drawItemOverlay, value); }
    public Action<SKCanvas, CrystalListItemVisual>? DrawUnfulfilled { get => drawUnfulfilled; set => SetPaint(ref drawUnfulfilled, value); }

    private void SetPaint<T>(ref T? field, T? value) where T : Delegate
    {
        ThrowIfDisposed();
        if (Equals(field, value)) return;
        field = value;
        RequestRedraw();
    }

    public void OnDraw(SKCanvas canvas)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        if (disposed || busy || !arranged) return;
        Flush();
        if (!disposed) Run(() => PaintList(canvas));
    }

    private void PaintList(SKCanvas canvas)
    {
        int frame = canvas.Save();
        try
        {
            canvas.Translate(bounds.X, bounds.Y);
            var full = SKRect.Create(bounds.Width, bounds.Height);
            canvas.ClipRect(full);
            using var paint = new SKPaint();
            if (drawFrame is { } customFrame) PaintIsolated(canvas, () => customFrame(canvas, full));
            else
            {
                Fill(full, style.Background);
                Outline(full, style.Border);
            }

            int content = canvas.Save();
            try
            {
                canvas.ClipRect(SKRect.Create(viewport.X, viewport.Y, viewport.Width, viewport.Height));
                var hovered = pointer is { } position ? ItemAt(position) : null;
                foreach (var item in visible)
                {
                    var slot = SlotBounds(item.Slot.Bounds);
                    var allocation = SKRect.Create(slot.X, slot.Y, slot.Width, slot.Height);
                    var entry = item.Entry;
                    var accepted = entry is { Plan: not null } ? entry.Bounds : (System.Drawing.RectangleF?)null;
                    var selectable = item.Item as ICrystalListSelectable;
                    var visual = new CrystalListItemVisual(item.Item, item.Slot.Index, allocation,
                        accepted is { } rect ? SKRect.Create(rect.X, rect.Y, rect.Width, rect.Height) : null,
                        item.Slot.Fulfillment, entry is { Plan: null }, ReferenceEquals(item.Item, hovered),
                        ReferenceEquals(item.Item, current), selectable?.CanChoose == true,
                        selectable is not null && selection?.IsChosen(selectable) == true,
                        entry?.Presentation.Target is { } target && ReferenceEquals(input.Focused, target));
                    int region = canvas.Save();
                    try
                    {
                        canvas.ClipRect(allocation);
                        if (drawItemBackground is { } background) PaintIsolated(canvas, () => background(canvas, visual));
                        else if (visual.IsHovered) Fill(allocation, style.Hover);
                        if (drawItemDecoration is { } decoration) PaintIsolated(canvas, () => decoration(canvas, visual));
                        if (visual.LogicalFulfillment != CrystalLayout.CollectionFulfillment.Fulfilled ||
                            visual.PresentationUnfulfilled)
                        {
                            if (drawUnfulfilled is { } failure) PaintIsolated(canvas, () => failure(canvas, visual));
                            else Outline(allocation, style.Unfulfilled);
                        }
                        else if (entry?.Presentation.Draw is { } draw && visual.Presentation is { } presentation)
                            PaintIsolated(canvas, () => { canvas.ClipRect(presentation); draw(canvas); });

                        if (drawItemOverlay is { } overlay) PaintIsolated(canvas, () => overlay(canvas, visual));
                        else
                        {
                            if (visual.IsChosen)
                                Fill(SKRect.Create(allocation.Left, allocation.Top, Math.Min(3, allocation.Width), allocation.Height), style.Chosen);
                            if (visual.IsCurrent) Outline(allocation, style.Current);
                        }
                    }
                    finally { canvas.RestoreToCount(region); }
                }
            }
            finally { canvas.RestoreToCount(content); }

            bar.OnDraw(canvas);
            crossBar.OnDraw(canvas);

            void Fill(SKRect rect, SKColor color)
            {
                if (color.Alpha == 0) return;
                paint.Style = SKPaintStyle.Fill;
                paint.Color = color;
                canvas.DrawRect(rect, paint);
            }

            void Outline(SKRect rect, SKColor color)
            {
                if (color.Alpha == 0 || rect.Width < 1 || rect.Height < 1) return;
                paint.Style = SKPaintStyle.Stroke;
                paint.Color = color;
                paint.StrokeWidth = 1;
                rect.Inflate(-.5f, -.5f);
                canvas.DrawRect(rect, paint);
            }
        }
        finally { canvas.RestoreToCount(frame); }
    }

    private static void PaintIsolated(SKCanvas canvas, Action draw)
    {
        int save = canvas.Save();
        try { draw(); }
        finally { canvas.RestoreToCount(save); }
    }
}
