# CrystalLayout — Architectural Blueprint

**Status:** Proposed design for experimental implementation  
**Date:** December 2, 2026  
**Repository:** `johnwaynecornell/CrystalCatalystLibrary`  
**Development branch:** `experimental/crystal-layout`

## 1. Purpose and philosophy

CrystalLayout is a portable infrastructure for spatial negotiation, composition, and placement. It is not a widget toolkit, rendering engine, or general-purpose constraint solver.

A participant advertises possibilities. A strategy composes possibilities. A parent selects a composition. Arrangement gives that composition a location.

The central abstraction is an immutable layout proposition: a record of a feasible presentation, including the selected propositions of its children. An accepted proposition should retain the decisions that made it feasible, rather than require those decisions to be rediscovered during placement.

**Possibility is internal. Location is external. Composition is governed by strategy.**

The design follows the philosophy established by Crystal's glyph realization infrastructure: small cohesive abstractions, composition over inheritance, explicit ownership, portable geometry, and separation of decisions from their realization. The analogy is useful, but CrystalLayout need not depend on glyph infrastructure.

## 2. Assembly boundaries

Introduce a dedicated `CrystalLayout` assembly, a `CrystalLayout.Tests` project, and a `CrystalLayoutDemo` application within the existing repository and solution, following repository conventions.

- CrystalLayout must not depend on ICrystal, CrystalSkia, Skia, NewAge, native windowing, or rendering resources.
- The core and its mathematical tests should run without a graphical environment.
- Crystal or CrystalSkia may provide connectors where actual consumers need them. Delegate participants may already suffice; do not introduce connectors speculatively.
- The demo may use existing Crystal, Skia, and NewAge facilities as appropriate. Convert geometry at the boundary.
- Do not migrate existing production controls during the experiment. CrystalToolBar is a prospective later consumer.

Inspect the existing project graph before choosing exact paths and target frameworks. Avoid unnecessary new packages, circular references, independent package publication, or independent versioning.

## 3. Portable geometry

Use named C# value tuples with `float` coordinates. Prefer readable aliases within the assembly if supported by the existing language version:

```csharp
global using LayoutPoint = (float X, float Y);
global using LayoutSize = (float Width, float Height);
global using LayoutRect = (float X, float Y, float Width, float Height);
```

These aliases are source-level conveniences, not distinct CLR types. Public consumers receive named tuples and need not import the aliases. Point and size therefore have identical underlying types; take care at API boundaries.

Dimensions are finite and nonnegative; coordinates are finite and may be negative. Preserve fractional geometry through composition and placement. Validate derived geometry and handle zero-size participants deliberately. Pixel rounding belongs at the destination boundary. Use `double` for area products and accumulated area; wider intermediate arithmetic may also be useful for numerical stability.

Do not recreate NewAge's geometry library. Introduce small geometry helpers only when actual duplication warrants them.

## 4. Architectural vocabulary

| Abstraction | Responsibility |
|---|---|
| `ILayoutParticipant` | Advertises feasible presentations and arranges an accepted one |
| `LayoutParticipant` | Delegate-backed implementation of the participant contract |
| `LayoutProposition` | Immutable record of size, presentation identity, and selected child composition |
| `LayoutChild` | Participant plus externally supplied composition cues |
| `ILayoutStrategy` | Determines feasible compositions and their relative organization |
| `StripLayout` | Initial horizontal/vertical linear composition strategy |
| `LayoutGroup` | Composite participant delegating composition to a strategy (candidate name) |
| `LayoutPlacement` | Accepted proposition associated with an external location, if a separate record is useful |

Names and signatures in this blueprint express architectural intent, not a mandatory class count. Prefer the smallest implementation that preserves these responsibilities.

## 5. Participant protocol and orientation

Conceptual contract:

```csharp
public interface ILayoutParticipant
{
    IEnumerable<LayoutProposition> Suggest(
        LayoutSize available,
        LayoutOrientation orientation = LayoutOrientation.Either);

    void Arrange(LayoutProposition proposition, LayoutPoint location);
}

public enum LayoutOrientation
{
    Horizontal,
    Vertical,
    Either
}
```

`Either` is the explicit symbolic equivalent of nullable `bool horizontal` with null meaning both orientations. Prefer the enum for readable call sites. An orientation-neutral leaf need not advertise duplicate propositions; a composite can consider both directions and reuse intermediate work. The actual chosen orientation of a directional composite is concrete, not Either.

A parent's composition direction need not dictate a child's internal presentation direction. Define how the strategy passes orientation constraints to children; do not accidentally prohibit a horizontal control within a vertical strip.

`Suggest` receives available size, not location. It may return zero, one, or several alternatives. No alternatives means no feasible presentation under the offer. A zero-size proposition is not the same as rejection.

Suggestions must not mutate committed geometry or presentation. Equivalent inputs under stable participant state should produce equivalent alternatives in deterministic order. Internal memoization is permissible. Materialize results when needed to prevent repeated enumeration from repeating negotiation.

`Arrange` accepts an actual proposition from the participant and a location, not merely an arbitrary rectangle. It commits the selected presentation without asking the participant to renegotiate it. Repeated placement at different origins should preserve the accepted composition.

## 6. Proposition structure and lifetime

A proposition contains:

- Association with its originating participant (or an equivalent unambiguous identity).
- Its advertised size, excluding its external margins.
- Presentation identity sufficient to distinguish alternatives even when sizes coincide.
- Chosen orientation where applicable.
- An immutable snapshot of selected child propositions and the composition decisions necessary to reproduce their arrangement.

Illustrative core shape:

```csharp
public sealed record LayoutProposition(
    ILayoutParticipant Participant,
    LayoutSize Size,
    LayoutOrientation Orientation,
    IReadOnlyList<LayoutProposition> Children);
```

This sketch omits the presentation identity and accepted composition plan, which are required where applicable. A read-only list interface alone does not establish immutability: snapshot its contents or use a genuinely immutable collection. Relative offsets, alignment, resolved spacing, or equivalent local arrangement data may be retained by the composition plan. No absolute location belongs in the proposition.

A proposition remains valid under the participant content and configuration from which it was generated. Document how changes invalidate prior propositions; keep the first lifecycle contract simple. Do not silently arrange stale or foreign propositions. Avoid recursive cycles; a composition is a finite tree of occurrences, even if reusable data is shared internally.

An accepted proposition is not a rendering resource and should not own native images or controls. Placement may assign bounds to an external object through the participant's arrangement behavior.

## 7. Composition strategy

`ILayoutStrategy` is the policy that determines feasible compositions. A composite participant delegates its layout work to a strategy, advertises the resulting compositions as its own propositions, and uses the accepted composition plan to arrange children.

Conceptual contract:

```csharp
public interface ILayoutStrategy
{
    IEnumerable<LayoutProposition> Compose(
        IReadOnlyList<LayoutChild> children,
        LayoutSize available,
        LayoutOrientation orientation);
}
```

This signature is intentionally preliminary: resolve how the composite owner is associated with the returned proposition, either by passing it to the strategy or by returning a composition plan that the owner wraps. The strategy must not need to invent an owning participant. Keep arrangement policy with the strategy or its accepted plan, not duplicated in every consumer.

Strategies may advertise a small useful subset of feasible compositions. They are not required to enumerate every Cartesian product of child alternatives. For example, three alternatives across twelve children already permit 531,441 combinations. Start with deterministic bounded exploration, such as preferred and compact compositions, and document any search limitations. A failure to discover a fit under a bounded strategy is not proof no mathematical fit exists.

Do not introduce a universal solver, optimizer, elaborate scoring interface, or a collection of speculative strategies.

## 8. StripLayout and composition cues

StripLayout is the initial concrete strategy. It composes heterogeneous, non-square participants along either axis. Horizontal and vertical implementations should share their underlying logic.

For tightly packed items, the main-axis extent is the sum of child extents, margins, and configured gaps; the cross-axis extent is the maximum required cross-axis size, including relevant margins. A strip may advertise a larger size when its distribution policy deliberately uses extra space. Any reserved space must be represented by its accepted plan.

Keep cues external to the participant. A `LayoutChild` associates a participant with the cues relevant to its parent. The same participant may be placed differently in different contexts.

Distinguish:

- **Cross-axis alignment:** Start, Center, End. Stretch is a possible extension; if implemented, it must use an accepted size the child can actually realize, never silently resize a fixed proposition.
- **Main-axis alignment:** Start, Center, End. Consecutive children with the same alignment may form an aligned group. A start-anchored item followed by three centered items should be a natural expression of the policy.
- **Strip distribution:** Start, Center, End, Spread. Spread distributes surplus main-axis space between items while preserving their accepted sizes and minimum gaps. Define zero- and one-item behavior explicitly.
- **Margins and spacing:** Composition-owned geometry, separate from the child's advertised size. Margins, if supported initially, must contribute to fit calculations but not to that child's intrinsic area.

Choose simple deterministic rules for group collisions: prefer alternative feasible propositions or decline the composition rather than overlap items unexpectedly. Document precedence if group alignment and whole-strip distribution coexist; initially they may be distinct modes rather than interacting policies.

Resolve and snapshot the accepted relative arrangement during composition, or retain enough immutable data to reproduce it exactly. For example, a 90-unit item, an 80-unit item, and a 44-unit item with two 6-unit gaps produce a 226-unit strip. Translating its origin should not change its child selections or relative geometry.

## 9. Area as an evaluation mechanism

The proposition tree naturally provides useful evaluation measures. Use each proposition's Size, not its external margins, for intrinsic area calculations.

```csharp
public double Area => (double)Size.Width * Size.Height;

public double RecursiveArea =>
    Area + Children.Sum(c => c.RecursiveArea);

public double ContentArea =>
    Children.Count == 0
        ? Area
        : Children.Sum(c => c.ContentArea);
```

`Area` describes a proposition's advertised envelope. `RecursiveArea` accumulates every node's area. `ContentArea` accumulates leaf areas. These are evaluation metrics, not necessarily physical union areas.

A composite envelope can include interior gaps or child margins even when its own external margins are excluded. Consequently recursive area includes that envelope and counts nested space more than once. If strictly margin-free participant content is desired, ContentArea is a useful complementary measure; a future explicit intrinsic-content metric may be appropriate for composites with their own visible content.

The original design intent is to compare horizontal and vertical compositions by the space afforded to their participants. First reject alternatives that do not fit both dimensions. Experiment with maximizing RecursiveArea as a selection policy and compare it with maximizing ContentArea. Use a deterministic tie-breaker, such as smaller envelope area followed by stable candidate order. Avoid treating any one metric as universally optimal: a larger envelope or extra nesting can increase RecursiveArea without increasing meaningful content.

Do not introduce a generic scoring framework. Let the demo show how these simple measures behave with real alternatives, differing orientations, nesting, spacing, and margins. Derived metrics may be computed once for immutable propositions if measurements demonstrate a benefit.

## 10. Delegate-backed participants and connectors

A participant should be expressible without a bespoke inheritance hierarchy:

```csharp
public sealed class LayoutParticipant : ILayoutParticipant
{
    public LayoutParticipant(
        Func<LayoutSize, LayoutOrientation,
            IEnumerable<LayoutProposition>> suggest,
        Action<LayoutProposition, LayoutPoint> arrange)
    {
        // Retain delegates and implement the participant contract.
    }
}
```

This sketch leaves self-identity construction to the implementation; ensure the suggestion callback can create propositions associated with the correct participant without awkward initialization or circular captures. A self argument or small proposition factory may suffice.

A fixed-size circle, triangle, rectangle, or adaptable nonvisual object should be able to participate through this mechanism. Prefer named methods for substantial callback bodies to retain useful stack traces, breakpoints, and independent testability. Delegates do not require anonymous lambdas.

ICrystal implementations may directly implement the participant interface or use adapters. Do not modify ICrystal to require layout participation. Glyph-based controls may convert realized glyph metrics into size suggestions at the connector boundary. Do not generalize GlyphMetrics prematurely.

## 11. CrystalLayoutDemo — implementation anchor

The demo should exercise the core independently of production-control migrations. Include simple colored shapes of differing aspect ratios, fixed and adaptable participants, delegate-based participants, nested strips, and meaningful horizontal/vertical alternatives.

Expose adjustable available size, orientation constraints, spacing, alignment groups, and Spread. Display the accepted proposition's size, orientation, child selections, Area, RecursiveArea, and ContentArea. Provide a diagnostic view of relative bounds and the proposition hierarchy where practical. Moving the origin independently of the offer should demonstrate that placement requires no renegotiation.

Make insufficient-space behavior visible and understandable. Avoid silently clipping or overlapping participants as a substitute for a successful negotiation. Use existing Crystal demo conventions where appropriate. Let practical experience in this demo refine the reusable contracts.

## 12. Benchmarking and diagnostics

Provide a reproducible, preferably headless benchmark harness for ILayoutStrategy, using the repository's existing tooling when suitable. Keep it separate from correctness tests and ordinary rendering. A lightweight console harness is acceptable; do not introduce a substantial dependency solely for benchmarking.

Measure composition/negotiation separately from arrangement. Use representative workloads: fixed-size strips, multiple alternatives per child, both orientations, nested composites, constrained or impossible offers, alignment/distribution, and increasing participant counts. Include repeated placement of an accepted proposition without new negotiation.

Record elapsed duration (prefer median and a useful spread over multiple measured iterations), allocated bytes where accurately measurable, Suggest calls, propositions generated and returned, child selections or combinations evaluated, and nesting depth. Define counters precisely. If instrumentation affects timings, measure timings and diagnostic counts separately. Use deterministic workloads and report their parameters, warm-up, iteration counts, build configuration, runtime, hardware/environment information available, and commit identifier.

Run optimized builds where practical; warm up JIT and caches, consume results, and avoid logging, drawing, or unrelated initialization inside measured loops. Report whether measurements are cold or warmed. Allocation measurements must match the execution model (for example, current-thread allocation counters only for synchronous same-thread work).

Work's execution environment may vary in hardware, contention, and scheduling. Treat timings as informational, especially across sessions. Same-run comparisons and deterministic negotiation counters are more useful than hard timing thresholds. Do not claim stable or representative workstation performance from an unverified environment. The harness should be runnable on the developer's own workstation for controlled comparisons.

An optional plain-text log is desirable, not mandatory. For example, a `--log <path>` option can persist the same summary printed to the terminal. Keep generated logs untracked by default; no automatic writes during ordinary composition. If logging adds undue complexity, retain console reporting. Do not introduce timing-based CI pass/fail gates. Deterministic bounded-work assertions can be appropriate correctness/regression tests when tied to a documented strategy contract.

## 13. Verification

Use native-free tests for the core, supplemented by demo smoke tests.

- Finite, nonnegative geometry; fractional sizes and offsets; empty and zero-size cases.
- Zero, one, and multiple propositions; deterministic enumeration; no mutation during suggestion.
- Horizontal, vertical, Either, and orientation-neutral participants.
- Heterogeneous items, spacing, margins if supported, cross-axis alignment, grouped main-axis alignment, and Spread.
- Exact fit, insufficient space, collision handling, and deterministic bounded exploration.
- Nested propositions retain the selected alternatives and relative composition; equal-size presentations remain distinguishable.
- Relocation leaves accepted decisions unchanged and causes no additional Suggest calls.
- Correct area arithmetic, including nested counting and margin semantics; deterministic selection and ties.
- Delegate participants and independence from ICrystal, Skia, and native resources.
- Validity and ownership contracts for stale/foreign propositions; immutable child snapshots.
- Benchmark workloads produce valid results and meaningful diagnostic counts, without timing assertions.

Use numerical tolerances appropriate to floating-point geometry rather than requiring exact equality for fractional calculations. Verify builds and tests in the available environment and disclose anything not run.

## 14. Experimental development and integration

Work within `experimental/crystal-layout`, based on the live repository. Push meaningful commits for review; do not merge without explicit approval. A separate local Git worktree is optional for the developer. Do not require a temporary repository or transplant the resulting infrastructure later.

Suggested milestones:

1. Inspect the project graph and establish portable contracts and tests.
2. Implement immutable propositions, delegate participants, and composite/strategy boundaries.
3. Implement StripLayout, orientation alternatives, cues, and placement.
4. Implement area-based evaluation and bounded negotiation.
5. Build CrystalLayoutDemo and refine contracts through actual use.
6. Add benchmarking, diagnostics, regression coverage, and documentation.

Keep ordinary development on main independent of the experiment. Review compatibility before integration. Favor meaningful history and a conventional merge if the commits remain useful; consolidate experimental churn if warranted. Decide the final merge method after reviewing the resulting history.

After the core is accepted, introduce CrystalToolBar or other production consumers in separate tasks. Existing working layouts need not be migrated merely because a new abstraction exists.

## 15. Scope and open implementation choices

The blueprint intentionally leaves exact signatures, presentation identity representation, immutable plan storage, strategy search policy, and connector placement flexible. The initial demo should resolve these choices, with decisions and limitations reported for review. In particular, grouped alignment versus Spread precedence, optional Stretch, and the exact area preference policy should be made explicit rather than assumed.

Defer general constraint solving, exhaustive optimization, arbitrary transforms, complex layout languages, speculative strategies, production-control migration, and native rendering dependencies in the core.

The measure of success is not the number of abstractions. It is whether a small portable protocol can express interesting compositions, retain their accepted decisions, and place them predictably with straightforward code.

**Suggest possibilities. Compose feasible alternatives. Select a proposition. Place without renegotiation.**
