namespace CrystalLayout;

/// <summary>Adapts application fulfillment and placement callbacks to CrystalLayout participants.</summary>
public sealed class LayoutOfferParticipant : ILayoutOfferParticipant, ILayoutRevisionSource
{
    private readonly Func<LayoutOfferParticipant, LayoutOffer, LayoutOrientation, IEnumerable<LayoutProposition>> suggest;
    private readonly Action<LayoutProposition, LayoutPoint>? arrange;

    public LayoutOfferParticipant(
        Func<LayoutOfferParticipant, LayoutOffer, LayoutOrientation, IEnumerable<LayoutProposition>> suggest,
        Action<LayoutProposition, LayoutPoint>? arrange = null)
    {
        this.suggest = suggest ?? throw new ArgumentNullException(nameof(suggest));
        this.arrange = arrange;
    }

    public long LayoutRevision { get; private set; }

    public IEnumerable<LayoutProposition> Suggest(LayoutSize available, LayoutOrientation orientation = LayoutOrientation.Either) =>
        SuggestOffer(new LayoutOffer(available.Width, available.Height), orientation);

    public IEnumerable<LayoutProposition> SuggestOffer(LayoutOffer offer, LayoutOrientation orientation = LayoutOrientation.Either)
    {
        Geometry.ValidateOrientation(orientation);
        return suggest(this, offer, orientation)
            .Where(candidate => LayoutProposition.IsOfferFeasible(candidate, this, offer, orientation));
    }

    public void Arrange(LayoutProposition proposition, LayoutPoint location)
    {
        LayoutPlacement.Validate(proposition, location, this);
        if (!proposition.IsCurrent)
            throw new InvalidOperationException("A child presentation has expired. Request a new presentation.");
        arrange?.Invoke(proposition, location);
    }

    /// <summary>Expires this participant's saved propositions and collection placements.</summary>
    public void Invalidate() => LayoutRevision = checked(LayoutRevision + 1);
}
