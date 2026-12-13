namespace CrystalLayout;

/// <summary>A rectangle in logical collection coordinates with half-open edges.</summary>
public readonly record struct CollectionBounds
{
    public CollectionBounds(float left, float top, float right, float bottom)
    {
        Geometry.ValidatePoint((left, top), nameof(left));
        Geometry.ValidatePoint((right, bottom), nameof(right));
        Geometry.ValidateSize((right - left, bottom - top), nameof(right));
        Left = left;
        Top = top;
        Right = right;
        Bottom = bottom;
    }

    public float Left { get; }
    public float Top { get; }
    public float Right { get; }
    public float Bottom { get; }
    public float Width => Right - Left;
    public float Height => Bottom - Top;
    public bool IsEmpty => Left == Right || Top == Bottom;
}

public enum CollectionFulfillment
{
    Fulfilled,
    UnsupportedOffer,
    InsufficientCrossExtent,
    NoFeasibleProposition
}

/// <summary>One source item, its logical allocation, and its exact proposed placement when fulfilled.</summary>
public sealed record CollectionPlacement(int Index, LayoutChild Child, CollectionBounds Bounds,
    CollectionFulfillment Fulfillment, LayoutPlacement? Accepted)
{
    public LayoutProposition? Proposition => Accepted?.Proposition;
}

/// <summary>A spatial snapshot whose indices correspond to the input order.</summary>
public interface ICollectionArrangement : IReadOnlyList<CollectionPlacement>
{
    LayoutOrientation Orientation { get; }
    LayoutSize ContentSize { get; }

    /// <summary>Whether tracked participant revisions and retained propositions remain current.</summary>
    bool IsCurrent { get; }

    CollectionPlacement? FindItem(LayoutPoint point);
    IEnumerable<CollectionPlacement> Intersecting(CollectionBounds region);
}

/// <summary>Organizes an ordered sequence of spatial declarations within a cross-axis extent.</summary>
public interface ICollectionLayoutStrategy
{
    /// <summary>The axis along which content grows. Custom horizontal strategies override this value.</summary>
    LayoutOrientation Orientation => LayoutOrientation.Vertical;
    ICollectionArrangement Arrange(IReadOnlyList<LayoutChild> children, float crossExtent);
}
