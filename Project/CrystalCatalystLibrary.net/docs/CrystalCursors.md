# Crystal cursors

`ICrystalCursor` is a UI-thread capability in CrystalCatalystLibrary.net.
A provider exposes a cheap `CursorKind` and raises `CursorChanged` when the
preference, pixels, or hotspot changes. It can be used without Skia or an
`ICrystal` implementation.

```csharp
button.Cursor = new StandardCrystalCursor(CrystalCursor.Hand);
editor.Cursor = new StandardCrystalCursor(CrystalCursor.Text);
```

CrystalButton, CrystalTextEditor, CrystalScrollBar, and CrystalLayoutHost
borrow their assigned providers. Replacing or clearing `Cursor` does not
dispose the old provider. None and a null assignment defer to the containing
element. These controls have no intrinsic cursor override by default.
An explicit `CrystalCursor.Arrow` wins over an enclosing custom cursor.

## Hover, capture, and inheritance

CrystalInteraction follows the existing eligible hover or capture target.
Capture takes precedence even outside the target's bounds. A layout host
tries its child scope first, then its own assigned preference. A window with
no effective preference restores its native default.

A positional control can implement `UpdatePointerOver(PointF?)` for
entry, exit and explicit refresh, and `UpdatePointerPosition(PointF)` for
movement within the same hovered target. Coordinates are local to the
control. The movement callback does not repeat legacy Boolean hover
transitions. `PointerMove` still supplies captured motion outside the
bounds. Native entry notifications without coordinates use the next
pointer-position sample for hit testing.

CrystalPanelSession reconciles after input, layout and idle. It compares
standard cursor values, and observes the identity and change revision of
the effective custom provider. A composite can return its ultimate provider
from `ResolveCursor()`. The interaction also observes the applicable target
when it currently resolves to None, so a later preference can take effect
without pointer motion. Assignment, invalidation and resource mutation
belong on the window thread.

## Borrowed custom pixels

```csharp
// backing is provider-owned and remains valid through each native call.
var cursor = new CustomCrystalCursor(() => (backing, 3, 3));
button.Cursor = cursor;

// An idle-driven animation owner updates its state and signals a new frame.
cursor.Invalidate();
```

`GetCustomCursor` returns borrowed, provider-owned PixData. The hotspot is
in image pixels and must be inside its bounds. Keep the descriptor and
pixels stable until synchronous application returns. The window applies a
copy of the descriptor with `CursorPix` and does not dispose it or keep
the pixel pointer. Use packed pixels with premultiplied alpha for custom
color cursors. The owner may reuse the same buffer and descriptor for
every frame, then release them when the cursor is no longer in use.

Windows copies the pixels into a square DIB with transparent right or bottom
padding as needed, preserving the artwork scale and hotspot. It
replaces owned cursors with matching cleanup, and leaves shared standard
handles to the system. X11 copies into an Xcursor image, installs the
server-side cursor, and releases the client resource. Native restore
removes the cursor override on both platforms.

For a Skia backing store, allocate one BGRA premultiplied bitmap and create
one `ToPixDataView()` descriptor. Keep a canvas on the bitmap, update
the frame on demand, and flush before returning the descriptor. Dispose
the canvas, the descriptor and the bitmap in that order. This avoids
managed pixel-buffer and format allocations during animation. Native
cursor creation and synchronous copying still occur for each applied
frame. Cursor animation does not require a panel redraw or a timer.

## Demo

From the managed solution directory:

```sh
dotnet run --project CrystalCursorDemo
```

Hover **Custom cursor** to see the pointer and label. Leave the pointer
on **Stationary spin** to see idle-driven SVG animation. Move across the
position tile to change its label. Drag across the crosshair control to
see capture precedence, then release. In the tinted nested area, compare
the inherited pointer, the explicit arrow, the custom child, and the
panel padding. Click the assignment button repeatedly to cycle its cursor
between standard, custom and inherited.
