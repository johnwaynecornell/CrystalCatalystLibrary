# Crystal application customization

| Element | Public customization | Ownership and invalidation |
| --- | --- | --- |
| CrystalButton | Cursor, style, frame override, padding, spacing, presentation modes and activation | Geometry changes expire plans. Frame and interaction colors repaint. |
| CrystalText | Typography, glyph context, size range and passive drawing | Glyph metrics affect layout. Supply input and cursors through composition. |
| CrystalImage | Image replacement, preferred scale and size range | Aspect-preserving geometry. Same-size image replacement repaints. Image ownership is explicit. |
| CrystalTextEditor | Cursor, font and glyph paint, editing options, clipboard callbacks, colors and presentation state | Owns glyphs and viewport interaction. |
| CrystalScrollBar | Normalized offset, viewport ratio, orientation, dimensions, colors and cursor | Consumers own their scroll model. |
| CrystalLayoutHost | Padding, frame, clipping, fallback cursor and generic bindings | Borrows bindings. Visual changes retain geometry. |
| CrystalToolBar | Layout strategy, opt-in shared button style and independent controls | Borrows elements. Per-element style remains available. |
| CrystalList | Frame and item delegates, list and scrollbar styles, cursors and optional selection policy | List-local decorations clip to the viewport and item allocation. Item authors control presentation ownership. |
| CrystalSplitter | Style, frame and divider delegates, pane bindings, direction, keyboard step and persistent ratio | Borrows panes. Internal ratio changes can retain the outer allocation. |
| CrystalPanelWindow | Background, margins, layout selection, commands, presentation hooks and clipboard services | Hosts input and presentation. Panel ownership is explicit. |

The audit prioritizes divider cursor providers and scrollbar appearance, including editor-owned scrollbars. Passive visual elements can use a containing interaction target. Existing host bindings and appearance hooks cover the remaining common cases.

## Cursors and ownership

```csharp
splitter.HorizontalDividerCursor = new StandardCrystalCursor(CrystalCursor.Crosshair);
splitter.VerticalDividerCursor = InheritedCrystalCursor.Instance;
splitter.Cursor = new StandardCrystalCursor(CrystalCursor.Arrow);
splitter.HorizontalDividerCursor = null;
```

Horizontal means left–right, with a west–east resize default. Vertical means
top–bottom, with a north–south resize default. For either divider property,
`null` resets to that orientation's default, while a provider whose kind is
`None` inherits through the splitter's fallback `Cursor` and then its containing
host. Pane cursor providers take precedence over the splitter fallback on the
panes. For ordinary `Cursor` properties, both `null` and `None` inherit.

```csharp
var cursor = new CustomCrystalCursor(() => (pixels, hotspotX, hotspotY))
{
    TickInterval = 1.0 / 30
};
cursor.OnCursorTick = (sender, _) =>
{
    PaintFrame(sender.AnimationTime);
    sender.Invalidate();
};
splitter.HorizontalDividerCursor = cursor;
```

The window activates, ticks, and deactivates the effective provider, including
during capture and replacement. An application owns assigned providers and
their backing pixels. Keep those pixels valid through synchronous application,
and detach the provider before freeing its resources. Provider changes and
animation frames affect cursor presentation without expiring layout. [Cursor guide](CrystalCursors.md)

## Appearance and drawing

Use record copies for shared defaults and per-element overrides. A toolbar
applies its shared `CrystalButtonStyle` only to enrolled buttons. Use an
editor's options for editing behavior and its style or color properties for
appearance.

```csharp
editor.ScrollBarStyle = CrystalScrollBarStyle.Default with
{
    BackgroundColor = Color.Transparent,
    ThumbColor = Color.SlateGray,
    ThumbHoverColor = Color.SteelBlue,
    ThumbDragColor = Color.DeepSkyBlue
};
editor.SelectionColor = Color.FromArgb(100, Color.SteelBlue);
editor.CaretColor = Color.White;
```

The editor's `ScrollBarStyle` applies to both owned scrollbars. Use
`CrystalScrollBar.Style` for a standalone bar. The optional `Draw` delegate
replaces track and thumb painting and receives a read-only snapshot with local
track and thumb bounds, orientation, hover, and drag state. The callback is
clipped to the track and its canvas state is restored afterward. An empty
callback makes the bar visually transparent while retaining interaction.
The editor owns its scrolling model. Its `Cursor` covers text and serves as
fallback for `HorizontalScrollBarCursor` and `VerticalScrollBarCursor`. A
visible track's cursor wins while hovered or captured. During text selection
capture, the text cursor remains active. Assigning `null` or a `None` provider
to a track uses the editor fallback, which can in turn inherit from its host.

Splitter frame delegates use containing-surface coordinates and divider
delegates use splitter-local coordinates. Each is clipped to its own bounds.
Button and host frame delegates use containing-surface coordinates and saved
canvas state. See their individual docs for frame and content clipping.
Prefer transparent paints or an empty delegate when the underlying surface
should remain visible.

Runtime visual setters repaint without changing spatial requirements. Font
metrics, padding and divider extent can require new geometry. Splitter
orientation also changes the negotiated layout. Before releasing a dynamically
realized item, withdraw it from layout and interaction so an immediate redraw
can safely use the current composition.

See the [Splitter Lab](../CrystalSplitterDemo/README.md) for custom and animated
divider cursors and application-matched scrollbar drawing, and the
[toolbar guide](CrystalToolBar.md) for opt-in shared styling.

## Caret drawing and editor padding

```csharp
editor.Padding = new SizeF(5, 5);
editor.Cursor = new StandardCrystalCursor(CrystalCursor.Text);
editor.VerticalScrollBarCursor = new StandardCrystalCursor(CrystalCursor.NSResize);
editor.DrawCaret = (canvas, caret) =>
{
    using var paint = new SKPaint { Color = caret.Color.WithAlpha(120) };
    canvas.DrawRect(caret.InsertionCell, paint);
};
```

The caret callback receives read-only editor-local coordinates. It runs
after selection and glyph painting for the caret's visual row, before the
editor frame and scrollbars. The padded text viewport clips it, and the
editor restores canvas state after the callback. Use the insertion cell for
block and underline styles, or use the insertion X and line bounds for a
line. The cell follows the next grapheme's advance. End-of-line and empty
lines use a space advance, with a minimum one-pixel width. The visible part
of a cell at the viewport edge is clipped. Assign `null` for the built-in line.

`Padding` insets the text horizontally and vertically while keeping
scrollbars at the outer edges. It changes the internal wrap width, hit
testing and scroll ranges and requests redraw while preserving the host's
assigned bounds. The library default is zero for existing layouts. The
[editor demo](../CrystalTextEditorDemo/README.md) starts at five pixels.
Padding and caret paint are configuration, so version 1 snapshots retain
their existing fields.

## Cursor-bearing regions for passive content

An actionable image or label can use a button as the interaction region.
Keep the `CrystalImage` or `CrystalText` as its passive content, and bind the
button as the layout member. In this example `poster` is caller-owned.

```csharp
using var openPoster = new CrystalButton(image: poster)
{
    Cursor = new StandardCrystalCursor(CrystalCursor.Hand),
    Style = CrystalButtonStyle.Default with
    {
        Background = SKColors.Transparent,
        Border = SKColors.Transparent
    }
};
openPoster.Activated += _ => ShowPoster();
var group = new LayoutGroup(new StripLayout(), [new LayoutChild(openPoster.Layout)]);
using var host = new CrystalLayoutHost(group);
host.Bind(openPoster);
```

For a hover-only region with an application-owned target, use the overload
`host.Bind(layout, draw, target, invalidationSource)`. Arrange the target
against the same accepted bounds as the content. The target supplies
`ICrystalCursor` and the passive visual supplies drawing and invalidation.

See [CrystalList](CrystalList.md) for item decoration, nonfulfillment rendering and viewport cursor resolution examples.
