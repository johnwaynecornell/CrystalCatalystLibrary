namespace CrystalLayout;

public enum LayoutAlignment { Start, Center, End, Default }
public enum StripDistribution { Start, Center, End, Spread }

public readonly record struct LayoutMargins(float Left, float Top, float Right, float Bottom)
{
    internal bool IsValid => Geometry.Dimension(Left) && Geometry.Dimension(Top)
        && Geometry.Dimension(Right) && Geometry.Dimension(Bottom);
}

public sealed record LayoutChild(ILayoutParticipant Participant, LayoutMargins Margins = default,
    LayoutAlignment CrossAlignment = LayoutAlignment.Default, LayoutAlignment? MainAlignment = null,
    LayoutOrientation Orientation = LayoutOrientation.Either)
{
    internal void Validate()
    {
        ArgumentNullException.ThrowIfNull(Participant);
        if (!Margins.IsValid) throw new ArgumentOutOfRangeException(nameof(Margins));
        if (!Enum.IsDefined(CrossAlignment)) throw new ArgumentOutOfRangeException(nameof(CrossAlignment));
        if (MainAlignment is { } alignment && (!Enum.IsDefined(alignment) || alignment == LayoutAlignment.Default))
            throw new ArgumentOutOfRangeException(nameof(MainAlignment));
        Geometry.ValidateOrientation(Orientation);
    }
}

public interface ILayoutStrategy
{
    /// <summary>Composes local plans associated with the supplied owner.</summary>
    IEnumerable<LayoutProposition> Compose(ILayoutParticipant owner, IReadOnlyList<LayoutChild> children,
        LayoutSize available, LayoutOrientation orientation);
}
