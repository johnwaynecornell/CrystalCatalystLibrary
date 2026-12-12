# CrystalSplitter

`CrystalSplitter` combines [SplitLayout](SplitLayout.md) with an ordinary
Crystal layout and interaction scope. It accepts two borrowed panes.
Each pane supplies a `LayoutChild` and optional draw, interaction and
invalidation capabilities. The splitter owns its divider, internal host and
subscriptions. The application owns and disposes the panes.

```csharp
using var splitter = new CrystalSplitter(
    new CrystalSplitter.Pane(
        new LayoutChild(image.Layout, CrossAlignment: LayoutAlignment.Center,
            MainAlignment: LayoutAlignment.Center),
        image.Draw, Invalidation: image),
    new CrystalSplitter.Pane(editorLayout, editor),
    LayoutOrientation.Horizontal, ratio: 0.35f);

// Include splitter.Layout in the containing composition and bind its capabilities.
host.Bind(splitter);
```

A `CrystalLayoutHost` can be used directly through the two-host constructor or
`new CrystalSplitter.Pane(childHost.Layout, childHost)`. Use the latter form
with `nestedSplitter.Layout, nestedSplitter` for nested splitters. An input
target should keep its `Bounds` synchronized with its own participant's
arrangement. The optional invalidation source defaults to the input target when
it implements `ICrystalInvalidation`.

## Layout and interaction

- `Ratio` is the requested allocation of pane A. `AcceptedSplit` reports
  the current arrangement with interior-relative regions and exact child
  propositions. `ActualRatio` is nullable and `DividerBounds` is empty
  while the splitter has no arranged plan. `Bounds` is in its containing
  surface. `DividerBounds` is splitter-local and includes the padding offset.
- Pointer capture starts on primary-button down inside the divider. The
  pointer's absolute position within the splitter, minus the original grab
  offset, determines the request. A constrained divider can therefore move
  when the pointer retraces into feasible space. Each application idle update
  considers the latest motion, at most 60 times per second while dragging. Button
  release applies its exact position immediately. Moving the divider within a
  fixed outer allocation keeps capture. Removal, disabling, location
  changes, disposal and normal capture cancellation end the gesture.
- Focus traverses pane A, the divider and pane B, including nested scopes. The
  divider handles the arrows along the split axis. `KeyboardStep` defaults to
  eight logical pixels and Shift takes four steps. Keyboard movement starts at
  the achieved divider position. Children receive their normal keys when focused.
  The standard resize cursor follows divider hover and capture.
- Ratio changes renegotiate inside the accepted outer envelope. The outer
  proposition reserves that envelope and the internal host retains the currently
  arranged split. If bounded exploration misses a compatible split within an
  unchanged envelope, its still-current internal arrangement is a valid
  fallback. Padding, divider extent, orientation and child layout invalidation
  expire outer propositions and request a new negotiation. Pure visual changes
  request redraw. Changes to a passive child's spatial policy should invalidate
  its participant and raise its bound `LayoutChanged` notification.

## Appearance

`CrystalSplitterStyle` is an immutable record. Its defaults use a transparent
interior and border and a subtle visible divider. Set `Background` to fill the
interior. `Padding` reserves space around the split independently of the
border thickness. Children draw their own surfaces.

`DrawFrame` replaces the default frame and runs first in containing-surface
coordinates, clipped to `Bounds`. The splitter then draws pane A, the divider,
and pane B. `DrawDivider` replaces the default divider and runs in splitter-local
coordinates, clipped to `DividerBounds`. The host isolates each binding and
callback with a canvas save and restore. Child drawing is clipped by the
containing splitter envelope. A thin line, hover-only grip or empty delegate
can use the full invisible hit region defined by `Style.DividerExtent`.
`IsDividerHovered`, `IsDragging`, and `IsDividerFocused` are available to
drawing callbacks.

```csharp
splitter.DrawDivider = (canvas, control) =>
{
    var bar = control.DividerBounds;
    using var paint = new SKPaint { Color = control.IsDragging ? SKColors.Cyan : SKColors.SlateGray };
    canvas.DrawCircle(bar.X + bar.Width / 2, bar.Y + bar.Height / 2, 3, paint);
};
```

## State

`ICrystalStatePersist` captures an independent `{"version":1,"ratio":0.42}`
object. Apply it to a configured replacement before or after arrangement.
The ratio is the requested preference and remains intact while available
space constrains the divider. Missing fields, unsupported versions and invalid
ratios throw `ArgumentException` before changing the splitter. A null root
throws `ArgumentNullException`. Orientation, appearance and interaction
ownership are configuration or runtime state. Persist child snapshots
independently and compose them using application-owned keys.

See [CrystalSplitterDemo](../CrystalSplitterDemo/README.md) for nested state
composition, diagnostics and interchangeable grips.

Set `HorizontalDividerCursor` and `VerticalDividerCursor` independently.
`null` restores the orientation's resize cursor. Use
`InheritedCrystalCursor.Instance` to use the splitter's fallback `Cursor`
or its containing host's preference. See [Crystal customization](CrystalCustomization.md)
for ownership and animated providers.
