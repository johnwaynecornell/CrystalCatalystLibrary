namespace CrystalLayout;

/// <summary>A participant with immutable child membership and a strategy for building local plans.</summary>
public sealed class LayoutGroup : ILayoutParticipant
{
    private readonly ILayoutStrategy strategy;
    private readonly IReadOnlyList<LayoutChild> children;

    public LayoutGroup(ILayoutStrategy strategy, IEnumerable<LayoutChild> children)
    {
        this.strategy = strategy ?? throw new ArgumentNullException(nameof(strategy));
        ArgumentNullException.ThrowIfNull(children);
        var snapshot = children.ToArray();
        foreach (var child in snapshot)
        {
            ArgumentNullException.ThrowIfNull(child);
            child.Validate();
        }

        this.children = Array.AsReadOnly(snapshot);
    }

    public IEnumerable<LayoutProposition> Suggest(LayoutSize available, LayoutOrientation orientation = LayoutOrientation.Either)
    {
        Geometry.ValidateSize(available, nameof(available));
        Geometry.ValidateOrientation(orientation);
        return strategy.Compose(this, children, available, orientation)
            .Where(candidate => LayoutProposition.IsFeasible(candidate, this, available, orientation));
    }

    public void Arrange(LayoutProposition proposition, LayoutPoint location)
    {
        LayoutPlacement.Validate(proposition, location, this);
        if (!proposition.IsCurrent)
            throw new InvalidOperationException("A child presentation has expired. Request a new presentation.");
        var placement = new LayoutPlacement(proposition, location);
        VisitLeaves(placement, commit: false);
        VisitLeaves(placement, commit: true);
    }

    private static void VisitLeaves(LayoutPlacement placement, bool commit)
    {
        var slots = placement.Proposition.Children;
        for (int i = 0; i < slots.Count; i++)
        {
            var child = placement.At(slots[i]);
            var owner = child.Proposition.Participant;
            if (!commit) LayoutPlacement.Validate(child.Proposition, child.Location, owner);

            if (owner is LayoutGroup)
                VisitLeaves(child, commit);
            else if (commit)
                owner.Arrange(child.Proposition, child.Location);
        }
    }
}
