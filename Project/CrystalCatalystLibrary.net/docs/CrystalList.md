# CrystalList

CrystalList scrolls a logical collection of variable-sized items. Each item declares its space independently of its graphics. The list acquires a presentation only when a fulfilled item intersects the viewport.

## Start with borrowed controls

```csharp
var source = new CrystalListSource();
source.Add(CrystalListItem.Borrow(LayoutFulfillment.FixedHeight(36), heading));
source.Add(CrystalListItem.Borrow(LayoutFulfillment.FixedHeight(44), runButton));

using var list = new CrystalList(source)
{
    Strategy = new LinearCollectionLayout(
        LayoutOrientation.Vertical, spacing: 6, unfulfilledExtent: 24)
};
host.Bind(list);
```

Include `list.Layout` in the host's layout strategy. CrystalList accepts the full finite outer offer. Its content can extend beyond that envelope without becoming child propositions of the outer layout. The list borrows its source, strategy, selection policy, controls and cursor providers. Unbind and withdraw borrowed controls before disposing them. `Borrow` accepts a descriptor or a button, text, image, editor or layout host directly. The editor overload tries its own scrollbar axis first and hands wheel input back to the list at the editor's scroll limit. For a typed acquisition, pass `CrystalPresentation.ForEditor` as the descriptor factory.

Vertical collections offer width to their items, and horizontal collections offer height. Use a fixed height for a vertical row, a fixed width for a horizontal item, fixed size for an item with two fixed extents, or an aspect ratio for a proportional allocation. An `ILayoutOfferParticipant` can calculate its own preferred dimensions. See [partial offers and collection layout](CrystalCollectionLayout.md).

## Acquire on demand

```csharp
var item = CrystalListItem.Create(
    LayoutFulfillment.FixedHeight(42),
    acquire: () => CreateButton("Run tests"),
    present: button => new CrystalPresentation(
        button.Layout, button.OnDraw, button, button),
    release: button => button.Dispose());
source.Add(item);
```

Resources can be existing controls, newly created controls or application-owned bundles. `Create<T>` keeps the typed resource for release and cleans it up if descriptor construction fails. Each outstanding typed acquisition must return a distinct descriptor instance. The lower-level constructor accepts a descriptor acquisition delegate and its corresponding release callback.

`CrystalPresentation` describes layout, drawing, optional interaction and optional invalidation. It lives in CrystalSkia and is independent of list layout or identity. The item owns acquisition and release policy. The list removes drawing and input participation, cancels capture, clears focus and hover, and detaches callbacks before release. It releases removed, fully offscreen and disposed realizations, and retains identities that remain visible across reorder or source replacement. A failed presentation fit remains leased while visible to avoid repeated acquire/release cycles.

Persist presentation state in the item's policy when needed. Keep model data such as editor text independently, assign it during acquisition, then call `RestoreState` before arrangement. During release, save changes to model data and take an independent `CaptureState` snapshot before disposal. Neither returning to view nor restoring a snapshot restores focus or capture.

## Two layout negotiations

The collection strategy owns logical allocations, margins and alignment. Set the item's `CollectionLayout` to use CrystalLayout's existing child options.

```csharp
var row = CrystalListItem.Borrow(LayoutFulfillment.FixedHeight(120), editor);
row.CollectionLayout = row.CollectionLayout with
{
    Margins = new LayoutMargins(8, 4, 8, 4),
    CrossAlignment = LayoutAlignment.Center,
    Orientation = LayoutOrientation.Vertical
};
source.Add(row);
```

The child must describe the same stable participant as `Layout`. Assigning it on `CrystalListItem` publishes a spatial change. Custom `ICrystalListItem` implementations default to the usual child settings and can override `CollectionLayout` and publish `LayoutChanged` when those settings change. The presentation receives a bounded offer equal to the exact logical accepted region and starts at that region's origin. It can accept less space, leaving unused space at the trailing edges. It arranges its own proposition. Decorations see the full allocation, including margins, and the accepted graphical rectangle if available.

A logical failure uses the strategy's fallback region and skips acquisition. A graphical failure retains the original allocation and displays a placeholder. It retries on a changed offer or presentation layout notification. An exception or a foreign or expired proposition is an application error and propagates.

Sources and callbacks run on the Crystal UI thread. `CrystalListSource.Items` is a live read-only view. Add, insert, remove, move, clear and bulk `ReplaceAll` publish coherent membership before notifying observers. Each position requires a unique item reference. Custom sources must signal structural changes, and item authors must keep the layout participant stable. When its logical declaration changes, call `CrystalListItem.InvalidateLayout()`. This updates built-in participant revisions before notifying. Authors using custom revision sources must advance their own revision first.

Presentation `LayoutChanged` only renegotiates that realization. Presentation redraws, cursor changes, selection, scrolling and visual styles preserve the logical arrangement. Padding, scrollbar extent, changes in viewport dimensions, strategy changes and logical notifications rebuild the internal arrangement without invalidating the outer proposition. Notify with `InvalidateArrangement()` after changes to a mutable strategy. Custom horizontal strategies must report their orientation explicitly. Source indices belong to the current arrangement. Item references are stable across arrangements.

## Scroll and interact

`ScrollTo` and `ScrollBy` use logical pixels on the main axis. `Reveal(item)` brings an allocation into view and aligns the start of an oversized item when needed. Structural changes and resizes preserve and clamp the previous pixel offset. Orientation changes reset it. There is no identity-based scroll anchoring.

Wheel input accumulates against the requested offset. Thumb dragging retains the latest absolute position. `OnIdle` commits queued input up to about 60 times per second, and releasing the thumb commits the release position immediately. A track click also commits immediately. Between updates, drawing, hit testing, the thumb and `ScrollOffset` use committed geometry. Cancelling capture discards the pending thumb movement. Reflow and disposal discard queued input. A valid explicit `ScrollTo`, `ScrollBy` or `Reveal` supersedes pending input and takes effect immediately. A host calling the list directly should forward its idle callbacks.

The list first negotiates across the full interior. On overflow, if there is room for the track, it makes one more offer with scrollbar space reserved. It keeps that reservation for the arrangement even if the revised content fits, which prevents a visibility cycle. A zero scrollbar extent removes the reservation. Small viewports are clipped safely. `Viewport`, `ViewportExtent`, `ContentExtent`, `Arrangement`, and `RealizedCount` expose diagnostics.

Pointer events outside the viewport cannot start a child gesture. While captured, a child can continue to receive captured motion, subject to normal Crystal geometry and eligibility checks. An entirely offscreen child always loses focus and capture before release. The list can retain keyboard focus. Tab traverses visible targets and their nested scopes. An active child's keyboard input stays with the child. With no child focused, arrows along the collection axis and Home/End move and reveal the current item, Page Up/Down scroll, and Space toggles choice. A presentation can supply `ScrollWheel` to consume wheel events in its local coordinates, returning false at its scroll limit to let the list scroll. Without a handler the list scrolls on its main axis.

For optional cross-axis overflow, set `MinimumCrossExtent` to a measured logical
cross-axis size, without acquiring presentations. Zero (default) preserves the
single-axis adaptive layout. Independently scroll with `ScrollCrossTo`,
`CrossScrollOffset`, cross-axis wheel events, or the secondary scrollbar. Its
track can reduce the available main extent and vice versa; neither overlaps the
content viewport. `CrossContentExtent` and `CrossViewportExtent` expose the
committed sizes. Main-axis Reveal does not reset cross-axis position.
Both tracks share the scrollbar style, extent and cursor. For cross-scrollable
lists without a focused child, arrows across the collection scroll the other axis.

Child cursors and the scrollbar cursor resolve through the existing Crystal pointer router, including captured targets. The list's `Cursor` is the fallback. Assign `null` or an inherited provider to defer to a containing scope. These properties borrow providers and accept standard, custom and animated implementations.

## Current item and optional selection

Implement `ICrystalListSelectable` with `CanChoose` on eligible item identities. Assign an `ICrystalListSelection` policy or leave `Selection` unset. `CrystalListSelection` supports single choice by default and multiple choice with `multiple: true`. A click sets the current item, and a primary click on its background can also toggle choice. Embedded controls receive clicks without toggling choice. A custom control can invoke `list.ToggleChoose(item)` directly. `CurrentItem` accepts a source member or null, and moving it programmatically does not move focus or change choice. Call `Reveal` when needed.

Use `CrystalListItem.CreateSelectable` to add delegate-backed eligibility with a typed acquisition and release. `BorrowSelectable` takes an existing presentation descriptor and leaves ownership with the caller. The Inventory demo creates a circle button per visible eligible row. The list observes policy changes and redraws the row, so the button can read the policy directly each time it draws.

```csharp
CrystalListSelectableItem item = null!;
item = CrystalListItem.CreateSelectable(
    logicalLayout, () => model.CanRun,
    acquire: () =>
    {
        var button = new CrystalButton();
        button.Activated += _ => list.ToggleChoose(item);
        button.DrawFrame = (canvas, control) =>
            DrawCircleChoice(canvas, control.Bounds, list.Selection?.IsChosen(item) == true);
        return button;
    },
    present: button => PresentChoiceRow(model, button),
    release: button => button.Dispose());
source.Add(item);
```

Here, `PresentChoiceRow` places the button within the row and uses it as the presentation's interaction target. A programmatic choice or clear updates the same policy, and a newly acquired button reads the latest choice on its first draw.


The policy manages chosen identities. The default policy retains filtered or removed choices until explicitly cleared or replaced by a single choice. A choice that becomes ineligible can still be cleared. Clear permanent removals in the application if appropriate, and publish policy change notifications for external changes to selection or eligibility decorations. The list clears its current item when its identity disappears.

## Customize

Use `CrystalListStyle` for a transparent or opaque background, padding, border and state colors. `ScrollBarStyle` and `ScrollBarCursor` customize the owned scroll bar without exposing its offset model. Custom drawing delegates replace their defaults. Drawing order is frame, then each item's background, presentation or fallback, item overlay, then scrollbar. Frame and decoration coordinates are list-local. Child callbacks draw according to their arranged list-local geometry. Item decorations clip to the allocation and viewport, and the child also clips to its accepted presentation bounds. The canvas state is saved and restored around each callback. The overlay can indicate current and chosen on top of opaque presentations.

## Cost and examples

Linear layout builds the logical arrangement in source order, once per cross-axis offer. In the initial linear strategy, visible-region lookup starts with a binary search, with work then proportional to the intersecting slots. Scrolling and drawing visit visible allocations and active leases and do not scan all item revisions. Structural and item-layout notifications can trigger a full logical reflow. Application code should use bulk source replacement for a large change. Realization is synchronous and visibility-based. Applications define acquisition cost, state retention and any reuse policy.

The [Crystal List Lab](../CrystalListDemo/README.md) exercises borrowed elements, a 5,000-item lazy collection, stateful editors, a simulated test inventory and customization. See the [customization guide](CrystalCustomization.md) for more cursor and rendering examples.


For hierarchical sources, see [CrystalTree](CrystalTree.md), which composes the list without replacing its viewport realization.

### Independent pointer inspection and choice

The optional `ChoiceHitTest(item, point)` callback decides whether a plain
row's primary click toggles its choice; the point is list-local and
`ItemBounds(item)` supplies the logical allocation. Without the callback,
the historical background-click choice policy is unchanged. A click that
hits a dedicated choice affordance is not double-click activation. Embedded
interactive targets retain their own pointer authority. Space still toggles
the current eligible item when the list owns keyboard input.

The concrete `CrystalListSelection.ReplaceSelection(items)` replaces
eligible choices with one change notification; single selection retains the
first eligible supplied identity. CrystalFilePicker uses these offerings
for independent inspection and multiple choice without a second authoritative
selection collection.


### Optional modifier choice gestures

Set `EnableModifierSelection = true` when using a multiple
`CrystalListSelection` to opt into Ctrl-click toggle, Shift-click inclusive
range replacement within the current logical source, and Ctrl+Shift-click
range addition. A plain click or Ctrl-click on an eligible row establishes
the anchor; repeated Shift-clicks retain it while it remains in the source.
If it is unavailable, the previous eligible current item (or clicked row)
starts the range. Ranges skip ineligible items, retain eligible choices
outside the source, and publish through one `ReplaceSelection` call without
acquiring intermediate presentations. Modified gestures do not trigger
double-click activation. Embedded interactive targets keep input authority.
The default remains unchanged, as do custom selection policies.

`ICrystal.PointerDown(position, button, shift, control)` has a default
implementation delegating to the existing two-argument method. Composed
hosts forward the modifier snapshot from the panel session; direct
constructors can supply it through `CrystalInteraction.PointerDown`.
Existing controls and unmodified manual routing remain compatible.
