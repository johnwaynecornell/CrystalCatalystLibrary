# Glyph realization in CrystalSkia

Create a `GlyphContext` with a primary font provider and an optional alternate typeface
resolver. The providers return borrowed resources and must keep them valid while the
context can call them. The context is UI-thread scoped and caches each text element by
its exact string. A `GlyphInstance` holds the original string, portable metrics, and an
optional transparent `SKImage`. Spaces have advance and font metrics even when their
image is absent.

```csharp
using var glyphs = new GlyphContext(() => font, renderer.TypefaceForGlyph);
glyphs.SuggestPaint = (text, paint) =>
    paint.Color = text == "!" ? SKColors.OrangeRed : SKColors.White;
var line = new GlyphLine("Ready!", glyphs);
line.Draw(canvas, x: 10, baseline: 28);
int sourceOffset = line.GetSourceOffset(line.HitTest(pointerX - 10));
```

## Geometry

The core library defines `GlyphMetrics` without a Skia dependency. All metrics use logical canvas pixels. `AdvanceX` moves the pen and can be fractional.
`BearingX` and `BearingY` place the image's upper-left corner relative to the pen and
baseline, with Y increasing downward. Bearings can be negative. Width and height cover
the image rectangle including transparent raster padding. This rectangle can extend
beyond the logical advance. `RasterScale` sets the number of image pixels per logical
pixel. The host can update it when the target display scale changes.

Ascent and descent are positive distances above and below the baseline. They cover the
font metrics and expand to fit the realized image when needed. A line starts with its
primary font's ascent and descent, so blank and empty lines retain vertical geometry.
`GlyphLine.Width` is the accumulated advance, including trailing spaces. `Left` and
`Right` also account for image overhangs. `GetCaretX` and `HitTest` use insertion indices
from 0 through the glyph count. Hit testing chooses the nearest insertion and resolves
ties, including coincident positions, to the right. `GetSourceOffset` maps insertions to
UTF-16 offsets. `GetInsertionIndex` snaps offsets inside a grapheme forward.

Each line enumerates .NET grapheme clusters. Skia draws each cluster independently.
The editor can soft-wrap these clusters into visual rows. Contextual shaping, bidirectional
text, and cross-cluster kerning are outside this implementation.

## Paint and lifetime

`SuggestPaint` runs on a cache miss. The renderer applies suggested color, antialiasing,
fill or stroke style, and stroke width. It uses round stroke joins and reserves coverage
for strokes and hairlines. It uses source-over compositing and ignores shaders, filters,
path effects and destination blending. The callback receives a temporary paint valid
during that call. Keep the callback free of changes to the active context or editor.

The context owns its images and releases them on invalidation or disposal. Lines and
consumers borrow the images until then. Discard all borrowed lines and instances before
invalidation or disposal, and rebuild lines before drawing with the new policy. If
multiple controls share a context, its owner must coordinate that sequence across
them. Drawing an invalidated line throws. Call `Invalidate` when changing the font
provider's effective configuration, the fallback resolver's behavior, or captured
paint state. Changing `SuggestPaint` or `RasterScale` invalidates automatically.

`CrystalTextEditor` owns a context per editor. It refreshes that context when the
renderer font family, size or file fallback changes, or when the active font's settings,
the editor color, the custom resolver, the paint callback or the raster scale changes.
Call `InvalidateGlyphs` when captured callback or resolver state changes. Dispose the
editor when its host removes it permanently. Dispose any caller-owned fonts and
fallbacks after their last consumer.


### Renderer-created contexts

`AnsiSkiaRenderer.CreateGlyphContext()` creates an owned cache using the renderer's
effective regular font, foreground and fallback. It observes renderer font and policy
changes before use. Explicit fonts and the renderer's font and typeface resources
remain borrowed. [CrystalText](CrystalButton.md) uses the context to measure without
raster allocation during negotiation and realizes glyphs at the selected font size.

Renderer defaults for regular glyph contexts include synthetic bold and italic
settings. A renderer-backed context owns its current effective SKFont and
replaces it when the font settings change. It borrows typefaces and fallback
resources from the renderer. Varying suggested sizes therefore does not populate
the renderer's ANSI font cache. Typeface caches retain faces by family. Changing
the default family clears family resolution results and advances the existing
glyph policy revision. Changing size, style, foreground, or the fallback object
advances that revision without disposing shared typefaces. Existing explicit
SKFont and GlyphContext borrowing rules still apply.

`GlyphLine.MeasureSize` uses the same bearings and descenders as rendering
without allocating glyph images. Consumers holding a realized line should
discard it after its glyph policy changes. Frame-only styling leaves these
resources alone.

## Editor tab stops

A literal tab is one logical text element with a borrowed, image-free glyph
realization. `GlyphLine` resolves its advance from the current row's pen
position and the context's space advance. A tab already on a stop advances to
the next stop. Soft wrapping starts a new tab grid on each visual row, and
measurement, selection, caret movement, and hit testing share the resulting
positions. Scrolling and drawing origin have no effect on the grid.

`CrystalTextEditor.Options` accepts an immutable `CrystalTextEditorOptions`
record. It can be shared across editors and independently updated with `with`.
Appearance remains configured separately. The convenience properties
`MultiLine`, `WordWrap`, `AcceptsTab`, and `TabSize` use the same options value.

```csharp
editor.Options = editor.Options with { MultiLine = true, AcceptsTab = true, TabSize = 8 };
```

`TabSize` defaults to four space advances and must be positive. Changing it
rebuilds tab-bearing line geometry while retaining the glyph image cache.
Changing `WordWrap` rebuilds visual rows. `AcceptsTab` defaults to false and
only affects keyboard behavior. Literal tabs in text and clipboard input
always use tab stops. With `AcceptsTab = true`, plain Tab replaces the
selection with one tab. Shift+Tab remains available to the host for backward
focus traversal.
