# CrystalPanelWindow

CrystalPanelWindow runs an ICrystalPanel on a native Crystal window. The panel
supplies its CrystalLayoutHost and application behavior. The window owns the
framebuffer, root router, native callbacks, and the layout offer.

## Start an application

```csharp
Application.Init(args);
using var window = new CrystalPanelWindow(
    services => new ConstructorTransformPanel(
        readClipboard: services.ReadClipboard,
        writeClipboard: services.WriteClipboard),
    "Constructor Transform", 1080, 630);
return window.Run();
```

Initialize the native application once and create, run, and dispose windows on
the window thread. The factory receives optional window clipboard delegates.
Its returned panel belongs to the window. The overload that accepts an existing
panel borrows it by default and leaves its services intact. Set `ownsPanel:
true` to transfer ownership. A factory is responsible for resources it creates
before it returns a panel. Closing or disposing the window detaches callbacks and
notifications, clears the root interaction, releases surfaces and clipboard
resources, and disposes owned panels. A borrowed panel can be arranged and
registered elsewhere after detachment.

A minimal reusable panel can wrap any already configured host:

```csharp
sealed class SimplePanel(CrystalLayoutHost host) : ICrystalPanel
{
    public CrystalLayoutHost Host { get; } = host;
    public event Action? LayoutChanged;
    public event Action? RedrawRequested;
    public void LayoutUpdated() => LayoutChanged?.Invoke();
    public void DisplayUpdated() => RedrawRequested?.Invoke();
    public void Dispose() => Host.Dispose();
}
```

## Layout, redraw and input

Raise `LayoutChanged` when the next frame needs a new layout offer. Raise
`RedrawRequested` for display-only changes. The window coalesces redraw requests.
Initial dimensions apply immediately. `ResizeDebounce` defaults to zero
on all platforms, so the panel applies each delivered native resize
immediately. On X11, the native backend delivers the latest size once per
event batch before painting, with no timed wait by default. Explicitly
enabling managed debounce adds an application-level wait after native
delivery. See [native X11 resize normalization](../../../docs/x11-resize.md).

The managed session applies the latest dimensions after the quiet period
or after `ResizeDebounceTimeout` from the first pending request, whichever
comes first. The timeout defaults to 250 ms. Zero timeout removes the
maximum deferral. Both durations must be nonnegative. Each applied size
starts a new sequence. Returning to the current dimensions discards the
pending resize. Zero-sized surfaces are released immediately.

The managed session checks its deadline on idle and during incoming
resize callbacks. During managed deferral, it pauses drawing and pointer
routing, clears hover, and cancels capture. Keyboard focus and idle
processing continue. Pointer movement restores hover after layout is
applied. The same policy applies to CPU and custom presentation. Other layout notifications are applied
before drawing or explicit relocation when no resize is pending. The first
current feasible proposition is used by default. A custom `SelectProposition`
can choose from the offered candidates or decline the offer. A missing plan
clears the host's interactive bounds. The frame can still be drawn and presented.

Set `Margins` to reserve client space. `PlaceRoot` receives the accepted plan and
available content rectangle in window coordinates. Change your placement policy's
captured state and call `Relocate()` to reuse a current plan at another location.
The window refreshes the router after arrangement.

The window routes pointer events through CrystalInteraction. Tab and Shift+Tab
traverse the root focus scope. `HandleCommand` receives the named key and modifier
state before ordinary dispatch. Return true to consume it. Key releases still
reach the router. Use `TextInput(string)` to forward committed text from a source
that supplies it. The current CrystalWindow binding supplies named key events.
The demo's editor adapter continues to interpret printable keys and clipboard
text without requiring editor checks in the generic window.

Each tick dispatches idle through the root host once, then calls the panel's
`AfterIdle()`. A panel can observe a caret or animation transition and request a
redraw from that hook. An outer panel can forward the hook to embedded panels,
whose controls already received idle through the root. The window observes
[ICrystalInvalidation](CrystalInvalidation.md) events from the root host and the
panel. Host bindings propagate control changes through nested hosts. Forward
embedded panel events when they carry application-specific changes beyond
those host notifications. A panel that forwards its root host events can deliver
the same signal twice. The session coalesces both deliveries into one pending
frame and one pending layout request.
Clipboard failures go to `ShowStatus`. Panels still verify their own paste target
and focus before applying clipboard data.

## Native and rendering extensions

`Window` exposes the underlying CrystalWindow. The shell owns its close,
resize, draw, idle, mouse, focus-out, and key handlers. With factory clipboard
services it also owns the clipboard provider and interchange-error handlers.
Use the options, notifications and window methods to extend those behaviors.
Consumers can use independent native callbacks that the shell does not manage.
Use `CancelCapture()` when a host has an additional capture-loss signal.

`Background` controls frame clearing. `BeforeDraw` and `AfterDraw` paint in
window coordinates, each with isolated canvas state. Keep those callbacks
limited to drawing. CPU presentation uses packed RGBA8 pixels from the Skia
bitmap. Set `PresentOverride` to receive the native window and completed
bitmap synchronously on the window thread. Return true if the frame was
presented, or false to use CPU presentation for that frame. The bitmap and
pixels remain window-owned and must not be retained or disposed by the callback.
Use `ReleasePresenter` to release any custom presentation resources during close,
while the native context is still available. The callback should tolerate
partial initialization. Exceptions from the override propagate to the caller.

ConstructorTransformDemo supplies this override for `--gl`, using CrystalOpenGL's
GLPixDataPresenter to upload the same CPU-rasterized frame. The demo initializes
OpenGL 3.3 and reports initialization or presentation failures before falling
back to CPU presentation. The CrystalSkia assembly remains independent of
CrystalOpenGL.

## ConstructorTransformDemo

From the managed solution directory:

```sh
dotnet run --project ConstructorTransformDemo
dotnet run --project ConstructorTransformDemo -- --gl
dotnet run --project ConstructorTransformDemo -- --resize-debounce-ms=0
dotnet run --project ConstructorTransformDemo -- --gl --resize-debounce-ms=100 --resize-debounce-timeout-ms=250
```

The demo uses the platform defaults unless a command-line override is provided.
The footer identifies the active presentation path. F2 cycles the appearance,
and **Relocate panel** moves the current root plan. The demo keeps its appearance
presets, outer composition, relocation policy, and diagnostics. The
ConstructorTransformPanel remains independently usable with caller-supplied
transform and clipboard delegates.

See [Crystal clipboard services](CrystalClipboard.md) for typed text, markup, and image access.

See [Crystal cursors](CrystalCursors.md) for native cursor reconciliation and the cursor demo.
