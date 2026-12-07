# Native X11 resize normalization

Crystal delivers initial X11 sizing immediately. During subsequent
size changes, each window keeps its latest size and reports it after a
100 ms quiet period or 250 ms from the start of the burst, whichever
comes first. A report starts a new burst. Repeated dimensions do not
restart the quiet period. A return to the reported size cancels the
pending report and makes drawing available again.

Adjacent compatible `ConfigureNotify` events are still coalesced
without waiting for future events. The dispatcher checks deadlines
during event traffic and before returning to application idle.
The X11 connection wait is capped at the nearest resize deadline so
the final size can be reported when no more events arrive. All work
happens on the application thread. A long-running application callback
can delay delivery until control returns to dispatch.

`Windowing/ResizeDebouncer.h` implements the timing and pending-size
mechanism with caller-supplied monotonic timestamps. It has no platform
dependencies. X11 owns the policy and keeps independent instances per
window. Windows continues to report its native `WM_SIZE` notifications
directly.

## Geometry and presentation

`GetSize()` queries the actual native client size, which can be ahead
of the most recent resize callback. Use callback dimensions for backing
stores and viewports. Programmatic `SetSize()` requests go through the
same X11 configure path once the server reports their geometry.

Expose-driven draws, CPU presentation and GL buffer swaps pause while
a new size is pending. A commit reports the size before rescheduling a
draw. Redraw requests received during deferral are covered by that draw.
Unmapping cancels deferral and mapping again synchronizes the size.
Closing or destroying the window cancels pending work.

## Pointer behavior

During deferral, ordinary pointer movement, entry and new presses pause.
On entering deferral, X11 sends a leave notification and completes
already-delivered presses with an outside release at `(-1, -1)`.
The matching physical releases are filtered, and X11 can retain its
implicit grab until the physical button comes up. This uses the existing
pointer callbacks to clear hover and capture. A normal pointer sample
restores hover when drawing and input resume. Keyboard, focus, idle and
clipboard dispatch continue.

`CrystalPanelWindowOptions.ResizeDebounce` is disabled by default.
Applications can enable it on either platform for expensive
compositions. On X11 that explicitly adds a second deferral after the
native notification. ConstructorTransformDemo uses the default unless
`--resize-debounce-ms` is supplied.

## Regression checks

`test_resize_debouncer` uses supplied timestamps and runs without a
display. On an X11 display, run `test_x11_resize_queue` for event ordering
and `test_x11_resize_policy` for real window resize delivery. Run the
latter with `--gl` to exercise the GLX presentation path.
