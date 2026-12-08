# Composable visual elements and CrystalButton

CrystalText and CrystalImage draw at accepted window-coordinate bounds. Each exposes an
`ILayoutParticipant` through `Layout`. Neither registers for input. CrystalButton owns the
frame and interaction state and borrows its content elements. Give each independently
arranged button or group its own visual instances. Fonts, contexts, and images can be
shared using the borrowing conventions below.

## Text and glyph ownership

Construct `new CrystalText("Play", renderer)` to inherit an AnsiSkiaRenderer's current font
family, size, fallback policy, and foreground. Pass an optional paint suggestion callback
to customize individual glyphs. The glyph renderer decides which paint properties apply.
The callback must be deterministic for a glyph under the current policy because layout
uses it to measure stroke geometry as well as to rasterize accepted content.

`AnsiSkiaRenderer.CreateGlyphContext()` creates a caller-owned, context-local cache.
A text element constructed with a renderer or explicit `SKFont` owns its context.
An injected `GlyphContext` is borrowed unless ownership is explicitly transferred.
Fonts, renderers, and typefaces supplied to contexts are always borrowed. Invalidate a
context after changing a borrowed font or custom paint or fallback policy in place.
Renderer family, size, foreground, and fallback-object changes automatically refresh
factory-created contexts. Dispose consumers before their borrowed resources.

CrystalText handles a single line of Unicode grapheme clusters, including proportional
advances, spaces, bearings, and descenders, through GlyphLine. Suggestion measures
the same glyph geometry as realization without allocating raster images. An accepted
non-natural font size uses its own context, replacing the previous scaled cache.
Natural-size glyphs can reuse a shared context. Text follows GlyphLine's rendering
model, which does not perform paragraph shaping or bidirectional layout.

## Adaptive sizing and images

`CrystalSizeRange` describes inclusive logical minimum and maximum dimensions.
The parent offers a width and height. The elements preserve proportions and return
a bounded set of distinct feasible alternatives, including the natural, fitted, minimum,
and an intermediate presentation when feasible. An image may additionally advertise a
preferred multiplier of its native dimensions. Exact ranges are optional. An offer below
the feasible minimum yields no plan.

Text fitting probes glyph metrics at effective font sizes, so hinted advances, raster
padding, and strokes are taken into account. Fitting searches a bounded range and
advertises only sizes verified against the actual offer. Large decorative Unicode
glyphs are supported. Text plans have a raster budget of at most 4,096 pixels per
edge and 4,194,304 pixels per glyph, and about 8 million pixels across distinct
glyphs in a line. The fitter treats over-budget sizes as infeasible.

`CrystalImage` draws a Skia image with linear sampling and preserves non-square
aspect ratios. By default the image is borrowed. With `ownsImage: true`, replacing
or disposing the image element disposes its old image. Replacing an image
with another of the same dimensions preserves its layout and emits
`RedrawRequested`. Different dimensions expire saved plans and emit
`LayoutChanged`.

## Button composition and input

```csharp
using var label = new CrystalText("Play", renderer);
using var icon = new CrystalImage(sharedImage);
using var button = new CrystalButton(label, icon)
{
    PermittedPresentations = ButtonPresentation.All,
    Padding = new System.Drawing.SizeF(10, 6)
};
interaction.Add(button);
button.Activated += _ => StartPlayback();

var plan = button.Layout.Suggest((200, 100)).First();
new LayoutPlacement(plan, (24, 36)).Arrange();
button.OnDraw(canvas);
interaction.Remove(button);
```

`PermittedPresentations` controls Text, Image, and ImageAndText individually.
`ContentOrientation` can constrain combined content to horizontal or vertical.
The button uses a LayoutGroup with StripLayout for natural and compact combined
options, and adds one balanced fitted option per allowed orientation. This option
budgets about half the usable main axis for the image and gives its remainder to
the text. It can miss other feasible size allocations. Every button plan retains the
exact child propositions, content offsets, and padding. The mode is determined by
the child participant's identity. `Accepted` and `CurrentPresentation` expose the
committed result. Relocation reuses the exact plan.

Button is a delegate-backed participant whose arrangement callback commits both the
content and button bounds. Existing LayoutGroup arrangement therefore reaches a
button within StripLayout or FlowLayout directly, with no change to CrystalLayout.
Content or layout-policy changes expire saved plans. Setting Bounds directly with the
same accepted size relocates that content. Setting a different size clears the accepted
content and allows the caller to negotiate a replacement.

### Frame styling

`CornerRadius` defaults to 6, `BorderThickness` to 1, and
`FocusBorderThickness` to 2, in logical pixels. Set the radius to zero for
square corners. Set both border widths to zero and use transparent backgrounds
for a frameless button. The default renderer keeps strokes within the bounds and
clamps radii to fit small presentations.

Assign `DrawFrame` to replace the default background and border. The delegate
receives the canvas and button and can inspect `Bounds`, `Enabled`, `IsFocused`,
`IsHovered`, and `IsPressed`. Draw in the containing-surface coordinates used by
`Bounds`. The button restores the canvas state before drawing its content. Treat
the supplied button and canvas as borrowed during the call. Frame properties are
visual and leave layout and glyph realization intact. Change `Padding` if a
different frame needs more space for content. Frame and enabled-state changes
emit `RedrawRequested` through [ICrystalInvalidation](CrystalInvalidation.md). Call `RequestRedraw()` when state read by a frame
delegate changes. See [CrystalToolBar](CrystalToolBar.md) for examples.

CrystalText uses its existing renderer, explicit font, or injected GlyphContext for
styling. Paint policy and sizing remain independent of the button frame.

Register the button with CrystalInteraction and route the window's pointer events,
`KeyDown` and `KeyUp`. Primary press captures and activates once on a matching
release inside the button. An outside release cancels. Space and Enter arm on key
down and activate on key up while focused. Focus loss, removal, explicit capture
cancellation, and disabling clear the corresponding pressed state. Call
`PointerLeave()` for window hover exit. Disabled buttons are skipped for hit testing
and key dispatch. Call `Refresh()` on the router after layout or eligibility changes. The caller remains responsible for keyboard focus traversal and
requesting redraws after input. See [CrystalInteraction](CrystalInteraction.md).

## Demo

Run `dotnet run --project CrystalButtonDemo` from the managed solution directory
with the native CrystalCatalyst library available. The demo shows a standalone
adaptive pictograph, independent image and text participants in a group, and
Text, Image, horizontal and vertical ImageAndText, and adaptive buttons. The five buttons show default, square, rounded, frameless, and custom frames.

| Control | Action |
| --- | --- |
| F1 / F2 | Switch StripLayout and FlowLayout, or cycle layout orientation |
| F3 | Cycle natural, reduced, and fitted pictograph sizes |
| F4 / F5 | Toggle the adaptive button's enabled state, or cycle its permitted modes |
| Left / Right or resize | Change the space offered to the buttons |
| Page Up / Page Down | Select an advertised root plan |
| Tab, click, Space, Enter | Focus or activate a button |

Hover the custom Adaptive button and press F4 twice to see hover return without moving the pointer.
The footer lists accepted button modes and dimensions and shows the activation count.

### Reusable button styles

Share a `CrystalButtonStyle` across a group of buttons and use `with` to customize
it. `CrystalButtonStyle.Default` matches the default frame, padding and spacing.
The individual properties on CrystalButton update the same style record.
`DrawFrame` remains an independent per-button callback. Frame colors, radii and
border widths leave the current presentation and glyphs intact. Padding and
content spacing expire saved plans.

```csharp
button.Style = CrystalButtonStyle.Default with
{
    CornerRadius = 0,
    Font = new CrystalFontAppearance { SuggestedFontSize = 23, Bold = true }
};
```

Unset font fields inherit from the renderer. Style overrides are local to text
created with the renderer constructor. Text supplied with an explicit SKFont or
GlyphContext keeps its own font and paint policy. Image-only buttons have no
font work. Paint suggestions supplied to renderer-backed text still run after
the style's foreground is set. Give separately styled buttons separate
CrystalText elements, even when they share a renderer.

SuggestedFontSize supplies the natural measurement size. It leaves available
space, CrystalSizeRange, and accepted dimensions independent. Renderer-backed
text with an explicit suggestion advertises the fitted alternative before the
natural alternative, when both fit. Layout strategies still select among the
offered alternatives. Updating an effective glyph policy expires the old text
presentation. After changing a shared renderer outside style application, call
`CrystalText.RefreshGlyphPolicy()` on affected labels before reusing saved plans.
