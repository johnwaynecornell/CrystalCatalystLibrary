# Partial spatial offers and collection arrangement

The core CrystalLayout assembly can answer a partial offer without acquiring a
visual. A specified dimension is a finite, nonnegative upper bound. A null
dimension leaves the participant free to choose that extent. For example,
`new LayoutOffer(320, null)` offers a width and leaves height open.
`default(LayoutOffer)` leaves both axes open. Orientation remains a separate
preference. Every accepted proposition has concrete, finite dimensions.

## Negotiate and place

`ILayoutOfferParticipant` is an optional capability. `SuggestOffer` uses a
distinct name so existing bounded methods, including calls using tuples or
`default`, keep their overload resolution. Existing bounded-only participants
and group strategies can continue to use `ILayoutParticipant.Suggest`.
An empty candidate stream is a supported participant's answer that it has no
feasible solution for this offer.

```csharp
var row = LayoutFulfillment.AspectRatio(6);
var proposition = row.SuggestOffer(new LayoutOffer(180, null)).Single();
new LayoutPlacement(proposition, (12, 8)).Arrange(); // 180 × 30
```

`LayoutFulfillment` provides aspect ratio, fixed height, fixed width, and fixed
size. Aspect ratio uses the limiting offered extent when both bounds are
present. Zero bounds allow a zero-scale result. The ratio alone requires at
least one bound, and a derived nonzero extent outside the positive float
range yields no candidate. Calculations use double precision before
conversion to representable float dimensions. Fixed-height rows fill a
specified width and require the exact height. Fixed-width items do the same
on the other axis. A fixed size can answer even a fully unspecified offer.
An optional arrangement callback receives the exact accepted proposition.

A delegate-backed participant can calculate its own fulfillment. An omitted
arrangement callback is suitable for purely logical declarations.

```csharp
var responsive = new LayoutOfferParticipant((self, offer, _) =>
    offer.Width is float width && width >= 80
        ? [new LayoutProposition(self, (width, width >= 200 ? 32 : 64), "Row")]
        : []);
```

The normal owner, revision and orientation checks apply. A participant that
changes its declaration can call `Invalidate()`. Direct implementations can
implement `ILayoutRevisionSource` and advance its token when a previous offer
may produce a different result. Delegates should keep state stable while
negotiating. The layout assembly filters larger or wrong-orientation
candidates and reports ownership, geometry and stale-plan errors.

A bounded-only participant can be adapted explicitly. This wrapper requires
a width bound, supplies 36 as the missing height bound, and preserves the
original plan's ownership and placement. Invalidate the wrapper when the
wrapped participant changes a spatial requirement, including when an earlier
offer returned no candidate.

```csharp
var adapted = new LayoutOfferParticipant((self, offer, orientation) =>
{
    if (offer.Width is not float width) return [];
    return bounded.Suggest((width, offer.Height ?? 36), orientation)
        .Select(plan => new LayoutProposition(self, plan.Size, plan.Presentation,
            plan.Orientation, [new LayoutSlot(plan, (0, 0))]));
},
(plan, origin) => new LayoutPlacement(plan.Children[0].Proposition, origin).Arrange());
```

## Arrange a collection

```csharp
var strategy = new LinearCollectionLayout(LayoutOrientation.Vertical,
    spacing: 4, unfulfilledExtent: 18);
var arrangement = strategy.Arrange([
    new LayoutChild(LayoutFulfillment.FixedHeight(32)),
    new LayoutChild(LayoutFulfillment.AspectRatio(6)),
    new LayoutChild(LayoutFulfillment.FixedSize((240, 36)))
], crossExtent: 180);

foreach (var item in arrangement.Intersecting(new CollectionBounds(0, 0, 180, 64)))
    Console.WriteLine($"{item.Index} · {item.Bounds} · {item.Fulfillment}");
```

A vertical collection offers width and negotiates each height. A horizontal
collection offers height and negotiates each width. Each `LayoutChild` keeps
its own orientation independently of the collection. `ICollectionLayoutStrategy`
returns an `ICollectionArrangement` with immutable spatial placements in source
order. It has a logical content size that can exceed the consumer's viewport.
Ordinary group propositions still require every retained child to fit their
finite parent envelope.

A successful allocation spans the offered cross axis. The child receives the
cross bound after subtracting its cross margins. The strategy takes its first
feasible proposition and positions it according to Start, Center, or End
alignment inside the margin box. Default cross alignment is Start. The
main-axis allocation is the accepted extent plus its two main-axis margins.
It is packed in order and therefore has no distributable room for main-axis
alignment. The item's exact `LayoutPlacement` is available as `Accepted`.
An empty collection has zero main extent and retains the offered cross extent.

An unsupported partial offer, margins exceeding the cross extent, and an
offer with no feasible candidate have distinct statuses. Each receives the
configured `UnfulfilledExtent` across the full cross axis and has no accepted
proposition. That fallback includes any intended margin and defaults to
zero. Spacing applies between adjacent source entries, including zero-size
entries. A coordinate overflow raises an exception instead of collapsing the
following entries onto the same coordinate. Positive main-axis boundaries
round outward when float precision requires it.

### Queries and validity

`FindItem` returns the allocation at a finite logical point. `Intersecting`
enumerates allocations with positive-area intersection. Regions and slots
use half-open edges. Item spacing and zero-area allocations do not hit.
A positive fallback participates in both queries. Each query uses logical
coordinates independently of a viewport. A consumer can navigate sequentially
with indices and decide what to do with unfulfilled entries.

The built-in strategy arranges in linear time plus the participant suggestion
cost. Index access is constant time. A binary search over nonempty allocations
starts either query. A region enumerates only the subsequent intersections,
so its query cost is O(log n + k).

`IsCurrent` scans revision sources, including unfulfilled items, and checks
retained propositions recursively. It does not remeasure items. A consumer
requests a fresh snapshot when the source membership or order, cross extent,
or strategy configuration changes. The old snapshot retains its own order
and geometry and cannot observe those external changes. Direct custom
participants that provide no revision source need owner-managed invalidation.
A future grid, flow or gallery can supply a different collection strategy and
query implementation.

## Relationship to CrystalList

The planned list separates stable item identity, persistent item layout
capability, authoritative logical allocation, acquired graphical presentation,
independent presentation negotiation, and presentation withdrawal and release.
An acquired presentation negotiates within the allocated bounds using its own
proposition. The allocation retains the logical participant's proposition
and ownership. Presentation geometry can change independently. A change to
the logical spatial declaration can explicitly invalidate the arrangement.

A future list owns collection source and structural notifications, identity
reconciliation, optional selection and its authority, viewport scrolling,
realization, focus, capture, cursor resolution, state preservation, and
custom fallback rendering.

## Try it

From the repository root in a configured NewAge shell, run the headless mode
of CrystalLayoutDemo. Compare the wide and narrow cross offers and the
reported first-viewport intersections.

```bash
dotnet run --project Project/CrystalCatalystLibrary.net/CrystalLayoutDemo -- --collection vertical 180
dotnet run --project Project/CrystalCatalystLibrary.net/CrystalLayoutDemo -- --collection horizontal 100
```
