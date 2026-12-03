namespace CrystalLayout;

public enum LayoutOrientation { Horizontal, Vertical, Either }

public interface ILayoutParticipant
{
    /// <summary>Advertises feasible presentations without changing committed placement.</summary>
    IEnumerable<LayoutProposition> Suggest(LayoutSize available, LayoutOrientation orientation = LayoutOrientation.Either);

    /// <summary>Commits a presentation at an external origin without negotiating again.</summary>
    void Arrange(LayoutProposition proposition, LayoutPoint location);
}
