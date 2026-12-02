namespace CrystalLayout;

/// <summary>A proposition and the origin at which to commit it.</summary>
public readonly record struct LayoutPlacement(LayoutProposition Proposition, LayoutPoint Location)
{
    public void Arrange()
    {
        ArgumentNullException.ThrowIfNull(Proposition);
        Validate(Proposition, Location, Proposition.Participant);
        Proposition.Participant.Arrange(Proposition, Location);
    }

    internal static void Validate(LayoutProposition proposition, LayoutPoint location, ILayoutParticipant owner)
    {
        ArgumentNullException.ThrowIfNull(proposition);
        proposition.CheckOwner(owner);
        Geometry.ValidatePoint(location, nameof(location));
        Geometry.ValidatePoint((location.X + proposition.Size.Width, location.Y + proposition.Size.Height), nameof(location));
    }

    internal LayoutPlacement At(LayoutSlot slot) =>
        new(slot.Proposition, (Location.X + slot.Offset.X, Location.Y + slot.Offset.Y));
}
