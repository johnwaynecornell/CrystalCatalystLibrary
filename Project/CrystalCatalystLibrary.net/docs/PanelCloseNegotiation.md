# Panel close negotiation

Native window-manager close events (Windows WM_CLOSE, X11 WM_DELETE_WINDOW)
and `CrystalWindow.PostClose()` now consult the optional native
`on_close_requested` callback, returning nonzero to authorize. With no
callback the behavior is unchanged. A declined event does not change native
closed state, unmap/destroy the window, release clipboard/capture or notify
`on_close`. Native direct `Close()` and destruction bypass negotiation.
The callback runs on the event/window thread. Do not destroy the handle or
throw across the native callback; nested negotiations are declined.

Managed `CrystalWindow.OnCloseRequested` binds the callback and preserves
delegate lifetime. Native and managed versions must match. The generated
binding and generator signature are updated together.

`ICrystalPanel.OnCloseRequested() => true` is a default interface member;
existing panels need no changes. A panel may return false, display its own
confirmation and later request closure through
`CrystalPanelServices.RequestClose` (optional) or
`CrystalPanelWindow.RequestClose()`. This posts another event, not a forced
close. The next event calls the panel again; the panel must authorize it.
The managed host refuses recursive negotiation, ignores attempts to post
from within the negotiation itself, and catches policy exceptions, reports
status and declines. Callbacks must be nonblocking; long-running work can
finish on a worker and be observed in AfterIdle. No confirmation UI is
provided by CrystalSkia.

`Dispose()` remains unconditional, including constructor failure, and
closes/disposes the native resource using the existing teardown sequence.
No additional panel callbacks are issued after session disposal.
Borrowed panels retain caller ownership and can use the window RequestClose
method directly; hosted factory panels receive the service.

## Verification

Managed session tests cover default allow, declined/repeated/reentrant
requests, continued drawing, authorization and disposed-session suppression.
The native desktop `test_window_lifecycle` adds a posted request declined then
authorized, checks the window stays open, and checks explicit forced Close
bypasses policy. Enable `CRYSTAL_DESKTOP_TESTS` for native desktop test
registration. On Windows and Linux (X11 or XWayland), also use the window
manager close button in CrystalImageLab; Keep must preserve the open window,
and Discard must close exactly once. Verify clipboard, resizing, cursor and
shutdown after declining. The review scratch environment lacks CMake and
desktop native dependencies, so native compilation and desktop test execution
remain required on the target platforms.
