# Native X11 resize normalization

Crystal delivers initial X11 sizing immediately. After that, each
window keeps the latest dimensions seen in a bounded event batch.
At the end of the batch, the dispatcher delivers at most one resize
callback per window and then paints each window that needs a redraw.
Adjacent compatible `ConfigureNotify` events are also coalesced as
they are read from the queue. The batch limit gives resize delivery,
painting and application idle a turn even while events keep arriving.

The native X11 policy uses a zero quiet period. A pending resize
is eligible in the current batch, with no timed wait. The portable
`Windowing/ResizeDebouncer.h` still supports a nonzero quiet period
and a maximum deferral. X11 configures a 250 ms cap for use with a
nonzero quiet period. Each window has its own state and uses
caller-supplied monotonic timestamps. Repeated dimensions leave the
deadline alone, and returning to the last reported size cancels the
pending report. The X11 connection wait accounts for pending deadlines.

All callbacks run on the application thread. A long-running callback
can delay the next batch. Windows continues to report its native
`WM_SIZE` notifications directly.

## Geometry and presentation

`GetSize()` queries the actual native client size, which can be ahead
of the most recent resize callback. Use callback dimensions for backing
stores and viewports. Programmatic `SetSize()` requests go through the
same X11 configure path once the server reports their geometry.

Expose events, explicit redraw requests and resize commits all set the
same pending draw flag. Drawing, CPU presentation and GL buffer swaps
pause while a new size is pending. The resize callback runs before
the draw callback, so the application can update its backing store or
viewport first. A redraw requested from inside the draw callback can
run in the next batch. Unmapping cancels pending work, and remapping
synchronizes the size before painting. Closing or destroying a window
cancels its pending work.

## Pointer behavior

While geometry is pending, ordinary pointer movement, entry and new
presses pause. Zero quiet time does not synthesize an outside release
on resize. If a nonzero native quiet period is used, X11 clears hover
at the start of the timed deferral and ends already-delivered presses
with an outside release at `(-1, -1)`. The matching physical releases
are filtered. Keyboard, focus, idle and clipboard dispatch continue.

`CrystalPanelWindowOptions.ResizeDebounce` is disabled by default.
Applications can enable it on either platform for expensive
compositions. On X11 that explicitly adds a second deferral after the
native notification. ConstructorTransformDemo uses the default unless
`--resize-debounce-ms` is supplied.

## Regression checks

`test_resize_debouncer` uses supplied timestamps and runs without a
display. On an X11 display, run `test_x11_resize_queue` for event ordering
and `test_x11_resize_policy` for resize and paint ordering, including
interleaved configure events across windows. Run the latter with
`--gl` to exercise the GLX presentation path.
