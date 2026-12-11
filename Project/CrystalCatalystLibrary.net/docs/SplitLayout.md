# SplitLayout

`SplitLayout` is a CrystalLayout strategy for exactly two participants.
`LayoutOrientation.Horizontal` places A on the left and B on the right.
`LayoutOrientation.Vertical` places A above B. The group uses the full offered
envelope when a split is feasible. A fixed-axis strategy honors a suggestion
request for its own axis or `Either`.

```csharp
var group = new LayoutGroup(
    new SplitLayout(LayoutOrientation.Horizontal, ratio: 0.4f, separation: 8),
    [
        new LayoutChild(imageLayout, CrossAlignment: LayoutAlignment.Center,
            MainAlignment: LayoutAlignment.Center),
        new LayoutChild(editorLayout)
    ]);

if (group.Suggest((640, 320)).FirstOrDefault() is SplitLayoutProposition plan)
{
    new LayoutPlacement(plan, (20, 12)).Arrange();
    Console.WriteLine($"Requested 40%, arranged {plan.ActualRatio:P0}");
}
```

## Allocation and accepted dimensions

The ratio, from zero through one, is A's preference over the axis extent
remaining after reserving the separation. Surrounding padding is supplied by
the enclosing composition. Each child receives its allocated region less its
own margins and is queried with its configured `LayoutChild.Orientation`.
Both main and cross alignment default to `Start`. `Center` and `End` position
the accepted child inside its available region.

`SplitLayoutProposition` records both allocated regions, the separation region,
the achieved ratio, and the exact two child propositions and relative offsets.
Regions are relative to the split origin. A child can accept less than its
allocation, such as a centered image with a fixed aspect ratio. The unused
area stays in its pane and the divider stays at the allocation boundary. At
zero distributable extent the achieved ratio is defined as the requested ratio
when both zero-axis offers are accepted.

## Reciprocal search

1. Try the requested division. For each offer, take the child's first
   compatible proposition in suggestion order.
2. If either offer fails, probe the 33 endpoints of a 32-interval uniform grid.
   Include extent hints from the first eight propositions each child suggests
   when offered the whole distributable extent. Test distinct probe positions
   in increasing distance from the request. Numeric ties use the smaller A
   allocation.
3. At the first compatible probe, refine locally toward the request using up
   to eight midpoint probes, stopping once the bracket spans 0.125 logical
   pixels or less. Keep the closest compatible point found by that refinement.

Both sides can gain space at the expense of the other. Every accepted probe
requires current child propositions from that division's actual offers.
Probes are bounded and repeatable. Narrow feasible intervals can fall between
the grid and hint positions, or outside the locally refined interval. The
strategy returns no candidate when exploration finds no compatible pair.
An unsuccessful first child also avoids querying the second for that probe.

A successful requested division takes one suggestion per child. Each failed
negotiation is bounded to at most 58 split probes and one full-extent hint
enumeration per child. Nested constrained groups may multiply exploration
cost. Child suggestions should avoid work they can defer until arrangement.
An earlier plan retains its own geometry while later offers are explored,
and child invalidation follows ordinary `LayoutProposition.IsCurrent`
semantics.
