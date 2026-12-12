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
| CrystalSplitter | Style, frame and divider delegates, pane bindings, direction, keyboard step and persistent ratio | Borrows panes. Internal ratio changes can retain the outer allocation. |
| CrystalPanelWindow | Background, margins, layout selection, commands, presentation hooks and clipboard services | Hosts input and presentation. Panel ownership is explicit. |

The audit prioritizes divider cursor providers and scrollbar appearance, including editor-owned scrollbars. Passive visual elements can use a containing interaction target. Existing host bindings and appearance hooks cover the remaining common cases.
