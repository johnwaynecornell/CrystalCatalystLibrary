namespace CrystalLayout;

/// <summary>Adapts external objects through suggestion and arrangement callbacks.</summary>
public sealed class LayoutParticipant : ILayoutParticipant, ILayoutRevisionSource
{
    private readonly Func<LayoutParticipant, LayoutSize, LayoutOrientation, IEnumerable<LayoutProposition>> suggest;
    private readonly Action<LayoutProposition, LayoutPoint> arrange;

    internal long Revision { get; private set; }
    long ILayoutRevisionSource.LayoutRevision => Revision;

    public LayoutParticipant(
        Func<LayoutParticipant, LayoutSize, LayoutOrientation, IEnumerable<LayoutProposition>> suggest,
        Action<LayoutProposition, LayoutPoint> arrange)
    {
        this.suggest = suggest ?? throw new ArgumentNullException(nameof(suggest));
        this.arrange = arrange ?? throw new ArgumentNullException(nameof(arrange));
    }

    public IEnumerable<LayoutProposition> Suggest(LayoutSize available, LayoutOrientation orientation = LayoutOrientation.Either)
    {
        Geometry.ValidateSize(available, nameof(available));
        Geometry.ValidateOrientation(orientation);
        return suggest(this, available, orientation)
            .Where(candidate => LayoutProposition.IsFeasible(candidate, this, available, orientation));
    }

    public void Arrange(LayoutProposition proposition, LayoutPoint location)
    {
        LayoutPlacement.Validate(proposition, location, this);
        arrange(proposition, location);
    }

    /// <summary>Invalidate saved propositions when state captured by the delegates changes.</summary>
    public void Invalidate() => Revision = checked(Revision + 1);
}
