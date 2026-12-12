using System.Drawing;
using SkiaSharp;

namespace CrystalSkia.net;

/// <summary>Visual settings for a scrollbar. Assign a new record to repaint.</summary>
public sealed record CrystalScrollBarStyle
{
    public static CrystalScrollBarStyle Default { get; } = new();
    public Color BackgroundColor { get; init; } = Color.FromArgb(30, 41, 59);
    public Color ThumbColor { get; init; } = Color.FromArgb(71, 85, 105);
    public Color ThumbHoverColor { get; init; } = Color.FromArgb(100, 116, 139);
    public Color? ThumbDragColor { get; init; }
    public float ThumbCornerRadius { get; init; } = 4;
    /// <summary>Replaces default painting. Coordinates are track-local and clipped to the track.</summary>
    public Action<SKCanvas, CrystalScrollBarVisual>? Draw { get; init; }

    internal void Validate()
    {
        if (!float.IsFinite(ThumbCornerRadius) || ThumbCornerRadius < 0)
            throw new ArgumentOutOfRangeException(nameof(ThumbCornerRadius));
    }
}

/// <summary>Read-only drawing information for standalone and editor-owned scrollbars.</summary>
public readonly record struct CrystalScrollBarVisual(SKRect Track, SKRect Thumb,
    ScrollBarOrientation Orientation, bool IsHovered, bool IsDragging);
