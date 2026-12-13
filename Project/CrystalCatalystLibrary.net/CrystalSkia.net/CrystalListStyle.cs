using System.Drawing;
using CrystalLayout;
using SkiaSharp;

namespace CrystalSkia.net;

public sealed record CrystalListStyle
{
    public static CrystalListStyle Default { get; } = new();
    public SizeF Padding { get; init; } = new(4, 4);
    public SKColor Background { get; init; } = SKColors.Transparent;
    public SKColor Border { get; init; } = new(81, 110, 138);
    public SKColor Hover { get; init; } = new(58, 100, 136, 95);
    public SKColor Current { get; init; } = new(112, 195, 226);
    public SKColor Chosen { get; init; } = new(90, 192, 153);
    public SKColor Unfulfilled { get; init; } = new(193, 129, 87);
}

public readonly record struct CrystalListItemVisual(ICrystalListItem Item, int Index, SKRect Allocation,
    SKRect? Presentation, CollectionFulfillment LogicalFulfillment, bool PresentationUnfulfilled,
    bool IsHovered, bool IsCurrent, bool CanChoose, bool IsChosen, bool IsFocused);
