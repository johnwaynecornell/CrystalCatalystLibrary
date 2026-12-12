namespace CrystalLayout;

/// <summary>A selected child candidate and its offset inside the parent envelope.</summary>
public sealed record LayoutSlot(LayoutProposition Proposition, LayoutPoint Offset);

/// <summary>A snapshot of a possible presentation, independent of its eventual origin.</summary>
public class LayoutProposition
{
    internal long Revision { get; }
    public ILayoutParticipant Participant { get; }
    public LayoutSize Size { get; }
    public string Presentation { get; }
    public LayoutOrientation Orientation { get; }
    public IReadOnlyList<LayoutSlot> Children { get; }
    public double Area { get; }
    public double RecursiveArea { get; }
    public double ContentArea { get; }
    public double PackingDensity => Area > 0 ? ContentArea / Area : 0;

    /// <summary>Whether this plan and its retained descendants still match their participant revisions.</summary>
    public bool IsCurrent
    {
        get
        {
            if (Participant is ILayoutRevisionSource source && Revision != source.LayoutRevision) return false;
            foreach (var slot in Children)
                if (!slot.Proposition.IsCurrent) return false;
            return true;
        }
    }

    public LayoutProposition(ILayoutParticipant participant, LayoutSize size, string presentation,
        LayoutOrientation orientation = LayoutOrientation.Either, IEnumerable<LayoutSlot>? children = null)
    {
        ArgumentNullException.ThrowIfNull(participant);
        ArgumentNullException.ThrowIfNull(presentation);
        Geometry.ValidateSize(size, nameof(size));
        Geometry.ValidateOrientation(orientation);

        var slots = children?.ToArray() ?? [];
        Area = (double)size.Width * size.Height;
        double descendantArea = 0;
        double leafArea = 0;
        foreach (var slot in slots)
        {
            ArgumentNullException.ThrowIfNull(slot);
            ArgumentNullException.ThrowIfNull(slot.Proposition);
            var (x, y) = slot.Offset;
            var child = slot.Proposition;
            if (!Geometry.Dimension(x) || !Geometry.Dimension(y) ||
                !Geometry.Fits((x + child.Size.Width, y + child.Size.Height), size))
                throw new ArgumentException("Child lies outside the proposition envelope.", nameof(children));
            descendantArea += child.RecursiveArea;
            leafArea += child.ContentArea;
        }

        Participant = participant;
        Revision = (participant as ILayoutRevisionSource)?.LayoutRevision ?? 0;
        Size = size;
        Presentation = presentation;
        Orientation = orientation;
        Children = Array.AsReadOnly(slots);
        RecursiveArea = Area + descendantArea;
        ContentArea = slots.Length == 0 ? Area : leafArea;
    }

    internal static bool IsFeasible(LayoutProposition candidate, ILayoutParticipant owner,
        LayoutSize available, LayoutOrientation orientation)
    {
        candidate.CheckOwner(owner);
        return Geometry.Fits(candidate.Size, available) &&
            (orientation == LayoutOrientation.Either || candidate.Orientation == LayoutOrientation.Either ||
             candidate.Orientation == orientation);
    }

    internal static bool IsOfferFeasible(LayoutProposition candidate, ILayoutParticipant owner,
        LayoutOffer offer, LayoutOrientation orientation)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        candidate.CheckOwner(owner);
        if (!candidate.IsCurrent)
            throw new InvalidOperationException("A child presentation has expired. Request a new presentation.");
        return offer.Fits(candidate.Size) &&
            (orientation == LayoutOrientation.Either || candidate.Orientation == LayoutOrientation.Either ||
             candidate.Orientation == orientation);
    }

    internal void CheckOwner(ILayoutParticipant owner)
    {
        if (!ReferenceEquals(owner, Participant))
            throw new ArgumentException("The proposition belongs to a different participant.");
        if (owner is ILayoutRevisionSource source && Revision != source.LayoutRevision)
            throw new InvalidOperationException("The proposition was invalidated. Request a new presentation.");
    }
}
