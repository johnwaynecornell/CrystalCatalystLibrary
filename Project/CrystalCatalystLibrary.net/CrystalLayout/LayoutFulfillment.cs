namespace CrystalLayout;

/// <summary>Constructs logical layout participants without acquiring graphical resources.</summary>
public static class LayoutFulfillment
{
    /// <summary>Fits the limiting offered extent and derives the proportional dimension.</summary>
    public static LayoutOfferParticipant AspectRatio(double widthToHeight,
        Action<LayoutProposition, LayoutPoint>? arrange = null)
    {
        if (!double.IsFinite(widthToHeight) || widthToHeight <= 0)
            throw new ArgumentOutOfRangeException(nameof(widthToHeight));
        return new((owner, offer, _) =>
        {
            if (offer.Width is null && offer.Height is null) return [];
            if (offer.Width == 0 || offer.Height == 0) return [new(owner, (0, 0), "Aspect ratio")];

            double width, height;
            if (offer.Width is float w && (offer.Height is null || w / widthToHeight <= offer.Height.Value))
            {
                width = w;
                height = w / widthToHeight;
            }
            else
            {
                height = offer.Height!.Value;
                width = height * widthToHeight;
            }

            if (width < float.Epsilon || width > float.MaxValue || height < float.Epsilon || height > float.MaxValue)
                return [];
            return [new(owner, ((float)width, (float)height), "Aspect ratio")];
        }, arrange);
    }

    /// <summary>Fills the offered width and requires the exact declared height.</summary>
    public static LayoutOfferParticipant FixedHeight(float height, Action<LayoutProposition, LayoutPoint>? arrange = null)
    {
        ValidateExtent(height, nameof(height));
        return new((owner, offer, _) => offer.Width is float width &&
            (offer.Height is null || height <= offer.Height.Value)
                ? [new(owner, (width, height), "Fixed height")] : [], arrange);
    }

    /// <summary>Fills the offered height and requires the exact declared width.</summary>
    public static LayoutOfferParticipant FixedWidth(float width, Action<LayoutProposition, LayoutPoint>? arrange = null)
    {
        ValidateExtent(width, nameof(width));
        return new((owner, offer, _) => offer.Height is float height &&
            (offer.Width is null || width <= offer.Width.Value)
                ? [new(owner, (width, height), "Fixed width")] : [], arrange);
    }

    /// <summary>Requires both declared dimensions, including when neither is bounded.</summary>
    public static LayoutOfferParticipant FixedSize(LayoutSize size, Action<LayoutProposition, LayoutPoint>? arrange = null)
    {
        Geometry.ValidateSize(size, nameof(size));
        return new((owner, offer, _) => offer.Fits(size) ? [new(owner, size, "Fixed size")] : [], arrange);
    }

    private static void ValidateExtent(float extent, string parameter)
    {
        if (!Geometry.Dimension(extent)) throw new ArgumentOutOfRangeException(parameter);
    }
}
