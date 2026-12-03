using System.Drawing;
using SkiaSharp;

namespace CrystalSkia.net;

/// <summary>Optional overrides for a renderer-backed glyph context.</summary>
public sealed record CrystalFontAppearance
{
    private string? family;
    private float? suggestedFontSize;

    public string? Family
    {
        get => family;
        init
        {
            if (value is not null && string.IsNullOrWhiteSpace(value)) throw new ArgumentException("A font family cannot be blank.", nameof(value));
            family = value;
        }
    }

    /// <summary>Natural realization size, independent of the permitted presentation range.</summary>
    public float? SuggestedFontSize
    {
        get => suggestedFontSize;
        init
        {
            if (value is float size && (!float.IsFinite(size) || size <= 0))
                throw new ArgumentOutOfRangeException(nameof(value));
            suggestedFontSize = value;
        }
    }

    public SKColor? Foreground { get; init; }
    public bool? Bold { get; init; }
    public bool? Italic { get; init; }

    public static CrystalFontAppearance Inherit { get; } = new();
}

/// <summary>Reusable appearance and spacing for a button. Font settings are inherited by default.</summary>
public sealed record CrystalButtonStyle
{
    public SKColor Background { get; init; } = new(36, 55, 78);
    public SKColor HoverBackground { get; init; } = new(48, 75, 103);
    public SKColor PressedBackground { get; init; } = new(27, 43, 65);
    public SKColor DisabledBackground { get; init; } = new(38, 42, 49);
    public SKColor Border { get; init; } = new(118, 145, 177);
    public SKColor FocusBorder { get; init; } = new(114, 216, 231);
    public float CornerRadius { get; init; } = 6;
    public float BorderThickness { get; init; } = 1;
    public float FocusBorderThickness { get; init; } = 2;
    public SizeF Padding { get; init; } = new(10, 6);
    public float ContentSpacing { get; init; } = 6;
    public CrystalFontAppearance Font { get; init; } = CrystalFontAppearance.Inherit;

    public static CrystalButtonStyle Default { get; } = new();

    /// <summary>Validates the frame and spacing values before applying the style.</summary>
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Font);
        Dimension(CornerRadius, nameof(CornerRadius));
        Dimension(BorderThickness, nameof(BorderThickness));
        Dimension(FocusBorderThickness, nameof(FocusBorderThickness));
        Dimension(Padding.Width, nameof(Padding));
        Dimension(Padding.Height, nameof(Padding));
        Dimension(ContentSpacing, nameof(ContentSpacing));
    }

    private static void Dimension(float value, string name)
    {
        if (!float.IsFinite(value) || value < 0) throw new ArgumentOutOfRangeException(name);
    }
}
