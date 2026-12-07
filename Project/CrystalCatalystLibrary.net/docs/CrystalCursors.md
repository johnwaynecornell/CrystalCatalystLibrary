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

## Effective provider lifecycle

The window session activates the resolved provider before presenting its
first frame. When the effective provider changes, the session deactivates
the old provider before activating the new one. Moving between controls
that share a provider keeps it active. A child override deactivates the
parent's provider, and returning to the inherited cursor activates it
again. Session disposal deactivates the remaining provider before disposing
owned panel resources. These notifications follow provider identity even
when two providers expose the same native cursor value.

After control idle and panel `AfterIdle`, the session calls `CursorTick`
once on the effective provider, including when the pointer is stationary
or captured. All three callbacks receive window uptime in seconds, using
the same clock as `ICrystal.OnIdle`. Transitions during an idle pass share
that pass's timestamp. If the tick selects a different provider, the new
provider can activate and present during that idle cycle and starts ticking
on a subsequent cycle. Lifecycle callbacks can change the current selection.
If callbacks keep redirecting selection, reconciliation yields until the
next input or idle pass.

The three methods have default no-op implementations. A
`CustomCrystalCursor` can expose animation state through callbacks.
Each callback receives the cursor instance, so it can call `Invalidate()`
directly. This example restarts on activation and advances in quantized
steps. `RenderFrame` draws into a provider-owned backing store and returns
its borrowed descriptor and hotspot.

```csharp
double started = 0;
int frame = 0;
var cursor = new CustomCrystalCursor(() => RenderFrame(frame))
{
    OnCursorActivated = (self, time) =>
    {
        started = time;
        frame = 0;
        self.Invalidate();
    },
    OnCursorTick = (self, time) =>
    {
        int next = (int)((time - started) * 24) % 24;
        if (next == frame) return;
        frame = next;
        self.Invalidate();
    }
};
button.Cursor = cursor;
```

Providers choose whether to restart, resume, or release temporary resources
on deactivation. Keep callbacks and backing-store updates on the window
thread. A tick alone schedules neither a native cursor replacement nor a
panel redraw. Shared providers share their animation state. Use separate
instances when independent windows or controls need independent phases.

`CustomCrystalCursor` exposes two activation-relative timing properties, measured in seconds. `AnimationTime` reports the elapsed time since activation, while `DeltaTime` reports the elapsed time since the previous lifecycle clock update. Both reset to zero upon activation and are updated before tick and deactivation callbacks. These properties complement the window uptime supplied to lifecycle callbacks and require no additional timers.

`TickInterval` specifies the minimum elapsed time, in seconds, between accepted cursor ticks. The default value of zero permits unrestricted ticking. Skipped ticks do not advance the animation clock, so `DeltaTime` reflects the actual elapsed time between accepted updates. Activation and deactivation are not rate-limited.

```
var cursor = new CustomCrystalCursor(Render)
{
    TickInterval = 1.0 / 30.0,

    OnCursorTick = (self, time) =>
    {
        angle += 180f * (float)self.DeltaTime;
        angle %= 360;

        self.Invalidate();
    }
};
```

## Borrowed custom pixels

```csharp
// backing is provider-owned and remains valid through each native call.
var cursor = new CustomCrystalCursor(() => (backing, 3, 3));
button.Cursor = cursor;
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
on **Stationary spin** to see idle-driven SVG animation. Move away to stop
ticking and reenter to restart. Click the button to switch between spinning
and paused cursor artwork. The demo's `WithText` and `WithSpin` methods
mutate the artwork instance shared by controls using its provider. Move across the
position tile to change its label. Drag across the crosshair control to
see capture precedence, then release. In the tinted nested area, compare
the inherited pointer, the explicit arrow, the custom child, and the
panel padding. Click the assignment button repeatedly to cycle its cursor
between standard, custom and inherited.
