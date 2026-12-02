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

## Strip policy

The strip offers each child the available dimensions less that child's own margins. It reads the child's stream once per occurrence and reuses the preferred, narrowest, and shortest choices across directions. The strip checks the combined size, including gaps and margins. It tries the first feasible child choices, then one compact plan per direction using the minimum extent on that axis. Ties retain input order. An unrestricted request tries horizontal before vertical. Negotiation considers at most four strip plans and can miss feasible mixtures of alternatives or presentations a child only reveals under a narrower offer.

Cross-axis Start, Center, and End align the child's margin box within the maximum cross extent. Main-axis Start packs the strip. Center, End, and Spread reserve the offered main extent. Spread adds surplus to the minimum gap and centers a single item. An empty strip reports a zero-size plan.

When any child has an explicit main-axis cue, group alignment takes precedence over strip distribution. Consecutive items with the same cue form a group, with omitted cues treated as Start. Groups anchor to the offered main extent in input order and keep at least the configured separation. A colliding candidate is rejected. The compact pass gets the same opportunity to fit. Stretch and group reordering are deferred.

## Area and selection

- **Area** is the advertised envelope's width times height.
- **RecursiveArea** sums the envelope area of every node. It can count the same physical space more than once.
- **ContentArea** sums leaf envelopes. For a triangle or ellipse it still measures the bounding rectangle.

All three use `double`. External margins belong to the containing strategy. A composite's own envelope can include child margins and gaps. The demo maximizes the selected metric among candidates that fit both dimensions, then prefers the smaller envelope and preserves candidate order for ties. Recursive area can reward extra reserved space or nesting; compare its result with leaf content area on the same offer.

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
| F2 | Cycle Start, Center, End, and Spread. |
| F3 | Toggle independently anchored groups. |
| F4 | Switch between leaf content and recursive area scoring. |
| F5 / F6 | Cycle spacing or toggle guides. |
| W, A, S, D | Move the origin of the accepted composition. Compare the placement and negotiation counters. |
| Home | Restore the window-sized offer and initial origin. |

The blue guide shows the offer. Gold outlines the accepted plan and violet outlines a nested plan. Guides around the shapes show their bounds and external margins. The inspector shows the selected tree, envelope sizes, area metrics, and negotiation counts. Tight offers can produce an empty scene with a fit status. The scene shows one active placement per visible shape; a custom consumer that repeats a participant would need occurrence-aware rendering.

## Testing and benchmarking

```sh
dotnet test CrystalLayout.Tests
dotnet run --project CrystalLayout.Benchmarks -c Release
dotnet run --project CrystalLayout.Benchmarks -c Release -- --log /tmp/crystal-layout-benchmark.txt
```

The console harness accepts an `ILayoutStrategy` in its workload runner. It reports warmed minimum, median, and maximum sample durations and median current-thread allocated bytes. The composition measurement includes enumeration and selection. Arrangement reuses a saved plan with varying origins and no rendering. The build's informational version includes the source commit when available.

Counters come from a separate diagnostic run. Child Suggest counts include nested group calls and exclude the root. Generated leaf propositions include offers the delegate adapter filters out. Plans built counts emitted compositions at all depths. Root evaluated counts alternatives seen by the selector. Internal failed packing attempts are outside those counters. Timing depends on the runtime, hardware, and load. The operation counts are deterministic for these workloads. The optional log is written only on request and belongs outside the checkout.
