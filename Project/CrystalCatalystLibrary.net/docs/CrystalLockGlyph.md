# CrystalLockGlyph

Namespace `CrystalSkia.net`, assembly `CrystalSkia.net.dll`. The padlock is
one scalable graphical definition, independent of any meaning assigned to
lock/unlock. Stroke and optional body fill are supplied by the consumer; the
background is transparent. Non-square bounds center the square shape.

```csharp
CrystalLockGlyph.Draw(canvas, new SKRect(0, 0, 32, 32), true, SKColors.Cyan);
using var image = CrystalLockGlyph.CreateImage(false, SKColors.Gold,
    width: 40, height: 32);
using var control = new CrystalImage(image, ownsImage: false);
using var realization = CrystalLockGlyph.Realize(true, SKColors.Cyan,
    width: 28, height: 28, rasterScale: 2);
GlyphInstance glyph = realization.Instance;
```

Draw borrows the canvas; CreateImage returns a caller-owned SKImage, which
can alternatively be transferred to CrystalImage with ownsImage: true.
Realize creates an owning disposable wrapper around a borrowing GlyphInstance.
Its metrics use logical dimensions and a bottom baseline, with raster scale
independent of logical size. Do not separately dispose its image or retain
the instance after disposing the realization. The renderer consumes the
instance through the existing GlyphInstance rendering path. GlyphContext's
text/font cache is not needed for this non-text shape. Consumers can cache
realizations by state, colors and dimensions, then dispose on replacement
after withdrawing borrowing presentations. No global cache is installed.

See [CrystalUIShowcase](../CrystalUIShowcase/README.md) for direct rendering,
an image-capable button and a realized glyph.
