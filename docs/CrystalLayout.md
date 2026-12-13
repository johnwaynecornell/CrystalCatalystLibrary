# CrystalLayout

CrystalLayout is a .NET 10 assembly for negotiating and placing spatial compositions. It has no project or package dependencies. The [architectural blueprint](CrystalLayoutBluePrint.md) describes the experiment. CrystalLayoutDemo binds the protocol to CrystalWindow and Skia, and the tests and benchmarks run headlessly.

## Contracts

| Type | Responsibility |
| --- | --- |
| `ILayoutParticipant` | Advertise candidate presentations for a size and orientation. Commit an accepted presentation at an origin. |
| `LayoutParticipant` | Bind a suggestion callback and an arrangement callback to any object, including a nonvisual object. The suggestion callback receives the originating participant. |
| `LayoutProposition` | Snapshot the owner, presentation ID, size, orientation, and selected child slots. Each slot holds a child proposition and its relative offset. |
| `LayoutChild` | Associate a participant with margins, axis alignments, and an optional internal orientation constraint for that occurrence. |
| `ILayoutStrategy` | Compose feasible local plans for the supplied group owner. |
| `LayoutGroup` | Snapshot child membership, ask a strategy for plans, and arrange the selected tree from the retained offsets. |
| `LayoutPlacement` | Pair a proposition with an absolute origin and commit it. |

Public geometry uses named value tuples with `float` coordinates and dimensions. Dimensions and margins must be finite and nonnegative. Origins may be negative. Offsets use the parent's local origin. StripLayout accumulates extents in `double`, then rounds the envelope outward and checks the resulting float size against the offer. Rendering code decides whether to snap to pixels.

`Suggest` receives size only. It may yield zero or more candidates, ordered by preference, and must leave committed placement alone. Stable state and offers should produce equivalent alternatives in the same order. Materialize the sequence if you need to inspect it more than once. A neutral leaf uses `Either`, and an unrestricted group request allows both directions. A strip passes each child's own orientation cue, which defaults to `Either` independently of the strip direction.

`Arrange` uses the chosen proposition itself. Its relative offsets, child choices, and presentation IDs survive translation. The string presentation ID distinguishes alternatives with equal sizes. Call `LayoutParticipant.Invalidate()` before reusing a participant whose captured presentation inputs have changed, and renegotiate any composition containing it. Groups have fixed membership. Built-in groups preflight descendant ownership/revisions and translated coordinates before calling leaf arrangement callbacks. Custom participants own their presentation lifetime and arrangement behavior. A callback that throws can interrupt commit after earlier callbacks have run. Participants are intended for synchronous use with stable state during negotiation and arrangement.

A delegate can carry committed geometry independently of the participant:

```csharp
(float X, float Y) location = default;
var marker = new LayoutParticipant(
    (self, _, _) => [new LayoutProposition(self, (24.5f, 12), "Marker")],
    (_, origin) => location = origin);

var group = new LayoutGroup(new StripLayout(4), [new LayoutChild(marker)]);
var plan = group.Suggest((120, 80), LayoutOrientation.Horizontal).Single();
new LayoutPlacement(plan, (-2.5f, 10)).Arrange();
new LayoutPlacement(plan, (42, 15)).Arrange();
```

## Partial offers and collections

`ILayoutOfferParticipant.SuggestOffer` can fulfill an offer that leaves one or
both dimensions unspecified. The collection strategy uses this capability
to arrange logical items independently of a viewport. See [partial spatial
offers and collection arrangement](../Project/CrystalCatalystLibrary.net/docs/CrystalCollectionLayout.md)
for contracts, policies, examples, and queries.

## Linear composition and StripLayout

Both strategies offer each child the available dimensions less that child's own margins. It reads the child's stream once per occurrence and reuses the preferred, narrowest, and shortest choices across directions. Each strategy checks the combined size, including gaps and margins. They try the first feasible choices, then a compact selection using the minimum child extent on that axis. Ties retain input order. An unrestricted request tries horizontal before vertical. StripLayout considers at most four plans. Both strategies can miss feasible mixtures of alternatives or presentations a child only reveals under a narrower offer.

Main-axis Start is left in a horizontal strip and top in a vertical strip. End is right and bottom, respectively. The cross-axis cue independently aligns each margin box within the cross extent of the run. Omitted cues use `LayoutAlignment.Default`, which resolves to Start for StripLayout and Center for FlowLayout. Explicit Start, Center, and End work in both strategies.

Strip-wide Start packs the strip. Center, End, and Spread reserve the offered main extent. Spread adds surplus to the minimum gap and centers a single item. An empty strip reports a zero-size plan.

Any explicit main-axis cue activates grouped alignment for that run. Children must appear in contiguous Start, Center, End order, with omitted cues treated as Start. Any group may be absent. Start and End attach to their respective edges. The Center group is centered in the interval left by those edge groups and the required gaps. If an edge group is absent, the interval extends to that edge. The packed minimum includes all item margins and gaps. A candidate is declined when the minimum exceeds the offer or its group order is incompatible. Children stay in input order. The compact pass can recover a fit when the preferred extents consume too much space. Grouped alignment takes precedence over strip-wide distribution.

## FlowLayout

Horizontal flow greedily fills each row left to right and places successive rows below it. Vertical flow fills each column top to bottom and places successive columns to its right. Item spacing applies within a run, and run spacing applies between adjacent runs. Each run's cross extent is its largest child margin box. Cross alignment centers a child in that extent by default and honors explicit cues.

All runs share the longest packed run's main extent. Center and End place a shorter run's contents within that extent. Spread distributes surplus between the items of that run and centers a singleton. Explicit main-axis groups apply per run and take precedence over distribution in that run. An out-of-order cue sequence declines a plan if the reversal occurs within a run. The flow envelope packs the runs from cross-axis Start with fixed run spacing. It has no separate cross-envelope distribution.

For each requested orientation and preferred or compact selection, FlowLayout tries four wrap limits at most:

1. The offered main extent.
2. The largest packed span of `ceil(child count / 2)` adjacent items.
3. The largest packed span of `ceil(child count / 3)` adjacent items.
4. The largest single item margin box.

Spans account for item spacing and are capped at the offer. Within each limit, the strategy starts a new run when the next item would exceed it. It discards duplicate plans and envelopes that exceed the offer, and can emit up to 16 plans across both orientations and both selections. Heterogeneous items can produce run counts different from the span target. The limits are a bounded sample of ordered partitions. Tight cross-axis limits and group cues can make unsampled partitions useful.

Runs describe geometry inside the strategy. The final proposition keeps its selected child slots in input order, including any real nested composites. This avoids adding synthetic row and column nodes to the tree and changing the meaning of recursive area. Moving or selecting an advertised plan uses its existing relative geometry.

## Area and selection

- **Area** is the advertised envelope's width times height.
- **RecursiveArea** sums the envelope area of every node. It can count the same physical space more than once.
- **ContentArea** sums leaf envelopes. For a triangle or ellipse it still measures the bounding rectangle.

All three use `double`. `PackingDensity` divides content area by envelope area, with zero for a zero-area envelope. It is informational for ordinary non-overlapping plans and may exceed one for a custom overlapping composition. External margins belong to the containing strategy. A composite's own envelope can include child margins and gaps. The demo maximizes the selected metric among candidates that fit both dimensions, then prefers the smaller envelope and preserves candidate order for ties. Recursive area can reward extra reserved space or nesting. Leaf content area with the smaller-envelope tie-break tends to prefer denser wraps when leaf choices are equal. Cycle through the plans to see other feasible aspect ratios under the same offer.

The blueprint's preliminary signatures evolved in three places. The strategy receives the owner directly, the delegate receives itself to construct owned propositions, and immutable `LayoutSlot` entries carry accepted offsets. Child axes and group alignment use explicit independent cues. No production controls consume the experiment yet.

## Running the demo

From `Project/CrystalCatalystLibrary.net`, with the existing [NewAge environment](NewAgeEnvironment.md) and the native CrystalCatalyst library available on the platform loader's search path:

```sh
dotnet run --project CrystalLayoutDemo
```

| Control | Action |
| --- | --- |
| Resize, click the scene, or use the arrow keys | Change the offered width and height. Click sets its lower-right corner. |
| F1 | Cycle automatic, horizontal, and vertical negotiation. |
| F2 | Cycle Start, Center, End, and Spread distribution. |
| F3 | Toggle Start, Center, and End groups. |
| F4 | Switch between leaf content and recursive area scoring. |
| F5 / F6 | Cycle item spacing or toggle guides. |
| F7 | Switch between StripLayout and FlowLayout. |
| F8 | Toggle mixed cross cues independently from main-axis groups. |
| F9 | Cycle run spacing in FlowLayout. |
| Page Up / Page Down | Cycle the sorted root propositions without negotiating again. |
| F10 | Restore automatic selection of the first ranked plan. |
| W, A, S, D | Move the origin of the accepted composition. Compare the placement and negotiation counters. |
| Home | Restore the window-sized offer and initial origin. |

The blue guide shows the offer. Gold outlines the accepted plan and violet outlines a nested plan. Guides around the shapes show their bounds and external margins. The inspector shows the selected tree, envelope sizes, area metrics, density, and negotiation and placement counts. Changing the offer or policy resets manual selection. The larger scene uses the same shapes in both strategies, including a nested strip. Tight offers can produce an empty scene with a fit status. The scene shows one active placement per visible shape; a custom consumer that repeats a participant would need occurrence-aware rendering.

## Testing and benchmarking

```sh
dotnet test CrystalLayout.Tests
dotnet run --project CrystalLayout.Benchmarks -c Release
dotnet run --project CrystalLayout.Benchmarks -c Release -- --log /tmp/crystal-layout-benchmark.txt
```

The console harness compares StripLayout and FlowLayout on equivalent offers, then tests tighter horizontal and vertical flows as the item count grows and compares nested workloads. It reports the selected plan description and envelope alongside the existing counts and timings. It reports warmed minimum, median, and maximum sample durations and median current-thread allocated bytes. The composition measurement includes enumeration and selection. Arrangement reuses a saved plan with varying origins and no rendering. The build's informational version includes the source commit when available.

Counters come from a separate diagnostic run. Child Suggest counts include nested group calls and exclude the root. Generated leaf propositions include offers the delegate adapter filters out. Plans built counts emitted compositions at all depths. Root evaluated counts alternatives seen by the selector. Internal failed packing attempts are outside those counters. Timing depends on the runtime, hardware, and load. The operation counts are deterministic for these workloads. The optional log is written only on request and belongs outside the checkout.

[CrystalList](../Project/CrystalCatalystLibrary.net/docs/CrystalList.md) consumes logical collection arrangements. Each acquired graphical presentation offers its own proposition within the accepted logical region.
