namespace CrystalLayout;

/// <summary>Finite upper bounds on either axis. Null leaves an axis to the participant.</summary>
public readonly record struct LayoutOffer
{
    public LayoutOffer(float? width, float? height)
    {
        if (width is float w && !Geometry.Dimension(w)) throw new ArgumentOutOfRangeException(nameof(width));
        if (height is float h && !Geometry.Dimension(h)) throw new ArgumentOutOfRangeException(nameof(height));
        Width = width;
        Height = height;
    }

    public float? Width { get; }
    public float? Height { get; }

    internal bool Fits(LayoutSize size) =>
        (Width is not float width || size.Width <= width) &&
        (Height is not float height || size.Height <= height);
}

/// <summary>Optional capability for offers whose upper bounds may be absent.</summary>
public interface ILayoutOfferParticipant : ILayoutParticipant
{
    /// <summary>Advertises concrete geometry for the supplied offer without committing placement.</summary>
    IEnumerable<LayoutProposition> SuggestOffer(LayoutOffer offer, LayoutOrientation orientation = LayoutOrientation.Either);
}

/// <summary>Optional invalidation token. Advance it when previously negotiated geometry may have changed.</summary>
public interface ILayoutRevisionSource
{
    long LayoutRevision { get; }
}
