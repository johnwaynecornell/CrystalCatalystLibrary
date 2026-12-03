using System.Drawing;

namespace CrystalSkia.net;

/// <summary>Inclusive logical size limits for a proportionally sized visual.</summary>
public readonly record struct CrystalSizeRange
{
    public SizeF Minimum { get; }
    public SizeF Maximum { get; }

    public CrystalSizeRange(SizeF minimum, SizeF maximum)
    {
        if (!Valid(minimum) || !Valid(maximum) || minimum.Width > maximum.Width || minimum.Height > maximum.Height)
            throw new ArgumentOutOfRangeException(nameof(maximum), "Size limits must be finite, nonnegative and ordered.");
        Minimum = minimum;
        Maximum = maximum;
    }

    public static CrystalSizeRange Adaptive { get; } = new(new SizeF(1, 1), new SizeF(float.MaxValue, float.MaxValue));

    internal (float Min, float Max) ScaleLimits(SizeF natural, (float Width, float Height) offer) =>
        (Math.Max(Minimum.Width / natural.Width, Minimum.Height / natural.Height),
         Math.Min(Math.Min(offer.Width, Maximum.Width) / natural.Width,
                  Math.Min(offer.Height, Maximum.Height) / natural.Height));

    internal bool Fits(SizeF size, (float Width, float Height) offer) =>
        size.Width >= Minimum.Width && size.Height >= Minimum.Height &&
        size.Width <= Math.Min(offer.Width, Maximum.Width) && size.Height <= Math.Min(offer.Height, Maximum.Height);

    private static bool Valid(SizeF size) =>
        float.IsFinite(size.Width) && float.IsFinite(size.Height) && size.Width >= 0 && size.Height >= 0;
}
