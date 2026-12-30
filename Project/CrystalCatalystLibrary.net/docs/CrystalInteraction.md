### Localized interaction and text editing

`ICrystal.Bounds` is relative to the target's containing surface. Each
`CrystalInteraction` accepts positions in that surface and subtracts the target's
origin once before dispatch. The router hit-tests in reverse registration order and
captures primary drags until release or cancellation.

Call `Refresh()` after arranging targets, changing visibility or input eligibility,
or invalidating a layout. It re-hit-tests the last known in-surface pointer position
and reapplies hover even if the hit target has not changed. It drops focus for empty
or ineligible targets and cancels capture if the target moved, was resized, or became
ineligible. Explicit focus can be set before initial arrangement. Refresh after the
arrangement to reconcile the resulting bounds. It sends no pointer down, move, up, or key events. Remove disposed targets
from the router when their lifetime ends. After a same-bounds change that should end
a gesture, call `CancelCapture()` explicitly.

On surface exit, call `PointerLeave()` to clear the known position while retaining
capture. A later refresh will leave hover clear until an in-surface position is
known. Use the `insideSurface` overloads of `PointerMove` and `PointerUp` when a
host can deliver coordinates outside its surface during capture. On window focus
loss, clear focus with `SetFocus(null)` and clear hover with `PointerLeave()`. If a host
receives a platform-specific capture-loss notification, forward it to `CancelCapture()`.
CrystalWindow exposes pointer-leave and focus callbacks on X11 and Win32. It does not
currently expose a separate capture-loss callback.

Targets can opt into `ICrystalInteractionTarget` to report input eligibility and
receive hover, capture-cancellation, and key-release notifications. Forward window
key releases through `KeyUp`. The X11 dispatcher preserves repeated key presses
and suppresses the synthetic release from an autorepeat pair. See
[CrystalButton](CrystalButton.md).

A composite can use its own router with child bounds relative to the composite.
Pass the composite-local positions supplied by the outer router directly to the
inner router. The inner router converts to the child's coordinates. For stationary
hover updates, implement `UpdatePointerOver(PointF?)` and call the inner router's
`Refresh(position)` overload. A null position means exit. Propagate capture
cancellation and focus loss explicitly. The routers do not automatically coordinate
child lifetimes or focus traversal.

`CrystalTextEditor` lives in `CrystalSkia.net` and implements `ICrystalSkia`. Construct it
with bounds and an optional `AnsiSkiaRenderer` to use the renderer's current font family,
size and fallback policy. The `SKFont` constructor and `Font` property set an explicit font.
`TypefaceForGlyph` can supply a typeface for glyphs missing from that font before the
renderer fallback runs. Call `UseRendererFont()` to clear the explicit font. The host
owns supplied renderers, fonts and fallback resources.

`Text`, `Caret`, `SelectionStart`, `SelectionLength`, `SelectedText`, and `IsFocused`
expose editing state. Positions are UTF-16 offsets at grapheme boundaries. Drawing,
hit testing, selection and caret movement share the realized line geometry. See
[Glyph realization](GlyphRealization.md) for cache, paint and ownership details.

Single-line mode is the default. The host handles Enter and Escape as before.
In `MultiLine` mode, Enter inserts LF and Ctrl+Enter raises `CommitRequested`. The
host handles commits and cancellation. Left and Right cross line boundaries, Up
and Down preserve the preferred horizontal coordinate between lines. Up on the first
line goes to the start of the text, and Down on the last line goes to the end. Home and
End go to the current line's ends. Ctrl+Home and Ctrl+End go to the start and end of
the text. Ctrl+Left and Ctrl+Right move between word starts. Shift extends the selection.
Backspace and Delete can join lines.
`Text`, `TextInput`, and `Paste` normalize platform line endings to LF in multiline
mode. Disabling multiline throws if text contains line breaks. Both modes reject
other control characters, including tabs.

Ctrl+C, Ctrl+Insert, and Ctrl+X send selected text to `WriteClipboardText` if supplied. The host
can convert LF to its platform conventions. Ctrl+V and Shift+Insert invoke `RequestClipboardText`
and the host can deliver the result through `Paste` when available. An asynchronous
host should confirm that the editor still owns focus when clipboard data arrives.
`ScrollBy` supports host wheel or scrollbar input in logical pixels. `ContentSize`
and `ScrollOffset` expose scroll geometry. Keyboard and pointer edits reveal the
caret automatically. Scroll bars appear where the content overflows and there is room for a usable track.
A short single-line field keeps its full height and scrolls horizontally with the caret.
Enable `WordWrap` in multiline mode to wrap at whitespace where possible and fall back
to grapheme boundaries for long words. Soft wraps leave the stored text unchanged.

`ICrystal.OnIdle` accepts monotonic seconds and `CrystalInteraction.OnIdle` forwards it
to registered targets for caret blinking. `OnDraw` translates and clips the canvas
to `Bounds`. `Changed` fires when logical text changes. Hosts should also invalidate
display after pointer, focus and key events. The current `CrystalWindow` binding
exposes named key events. Applications need a platform text-input source to deliver
committed Unicode text through `TextInput`.

### Selection control

`CrystalSelectionControl` (in `CrystalSkia.net`) composes a `CrystalTextEditor` with a
scrollable string list and an ordered row of action buttons. It implements `ICrystalSkia`
so it can be registered with `CrystalInteraction` like any other target. Dispose it
after removing it from its host to release the embedded editor.

Construct it with bounds, an enumerable of strings, an initial text value, an ordered
collection of button labels, and an `SKFont`. The editor sits at the top; clicking a list
item copies that item's string into the editor without closing the control. The current
editor text is exposed as `ResultText`; `SelectedIndex` returns the matching list position
or -1 when the edited text no longer identifies a selection.

Keyboard navigation uses Up/Down for single-step movement, PageUp/PageDown for page
jumps, and Home/End for first/last. All navigation updates the editor text and keeps the
selected item visible by adjusting the scroll offset automatically.
Tab cycles focus between the editor and enabled action buttons; Shift+Tab cycles in
reverse. Enter activates the focused button.

Button activations raise `ButtonActivated` with a `SelectionButtonEventArgs` carrying the
button label, current text, and selected index. The control does not impose accept/cancel
semantics — the caller decides what each button means.

`SelectionHint` is an `Action<string, int>` event raised when the resolved selected index
changes. Its arguments are the editor text and matching index, or -1 when unmatched.
`SelectionChanged` also fires on a resolved index change. A host can handle `SelectionHint`
to update its own preview, including clearing it when the text does not match an item. Populate an
initial preview explicitly, and keep preview separate from actions that mutate application
state. The host must also enforce any mutual exclusion between a modal selection, recording,
playback, and other application operations; `CrystalPopupHost` does not enforce those rules.
SlideScramble's challenge picker distinguishes loading a board for play from inspecting its
recorded moves.

`CalculateHeight(itemCount, buttonCount, width)` is a static helper that returns the
minimum height required for a given configuration.

**Example — loading a session file:**

```csharp
var items = Directory.GetFiles(sessionsDir, "*.json")
    .Select(Path.GetFileNameWithoutExtension).ToList();
float height = CrystalSelectionControl.CalculateHeight(items.Count, 2, 360f);
var control = new CrystalSelectionControl(
    new RectangleF(0, 0, 360f, height), items, "session",
    new[] { "Load", "Cancel" }, font);
control.ButtonActivated += e =>
{
    if (e.ButtonLabel == "Cancel") popupHost.Cancel();
    else if (e.ButtonLabel == "Load")
        popupHost.Accept(e.CurrentText, e.SelectedIndex);
};
```

### Generic popup host

`CrystalPopupHost` (in `CrystalSkia.net`) displays any `ICrystalSkia` content as an in-window
modal overlay. It owns the popup lifecycle, routes localized pointer and keyboard input,
coordinates focus, and returns a `PopupResult` when closed.

Call `Show(content, windowBounds)` to display the popup centered within the window. The
popup handles Escape to cancel and forwards all other keys to the content. When the caller
wants to close the popup, it calls `Accept(resultText, selectedIndex)`, `Cancel()`, or
`Close()`. A `Closed` event fires with the result.

`PopupResult.Type` distinguishes `Accepted`, `Cancelled`, and `Closed`. Accepting an empty
string produces `PopupResultType.Accepted` with an empty `ResultText`, which is
distinguishable from `PopupResultType.Cancelled`.

After closing, the popup releases the content reference and removes focus. The host is
independent of `CrystalSelectionControl` — any `ICrystalSkia` target can be displayed.

**Example — showing a selection popup:**

```csharp
var popupHost = new CrystalPopupHost();
popupHost.Closed += result =>
{
    if (result.Type == PopupResultType.Accepted)
        LoadSession(result.ResultText);
};

var control = new CrystalSelectionControl(
    new RectangleF(0, 0, 360f, 200f), filenames, "",
    new[] { "Load", "Cancel" }, font);
control.ButtonActivated += e =>
{
    if (e.ButtonLabel == "Cancel") popupHost.Cancel();
    else popupHost.Accept(e.CurrentText, e.SelectedIndex);
};

popupHost.Show(control, new RectangleF(0, 0, 800f, 600f));
```

The popup draws a semi-transparent backdrop and a border around the content. Register it
with `CrystalInteraction` so pointer and keyboard events reach it, or route events
manually when the popup is visible. Its public pointer methods accept window coordinates
for manual dispatch (including SlideScramble). Its explicit `ICrystal` methods receive
host-local coordinates from the router. Both paths dispatch child-local coordinates to
the content, including during a captured drag outside the popup. The popup's
internal router works in the same containing surface as its content, whose bounds
are already positioned for drawing. Manual dispatchers should also forward
`PointerLeave()`, `KeyUp`, and window focus changes. Call `RefreshInteraction()`
after changing the child's eligibility during manual dispatch. Routed callers can
refresh the popup and its outer router after such changes. Closing or replacing a
popup clears the old child's hover, capture, and focus. Escape remains available
while the visible popup's content is disabled.

### OpenGL PixData presenter

`GLPixDataPresenter` (in `CrystalOpenGL`) displays a CPU-side `PixData` buffer through an
OpenGL texture rendered as a full-screen quad. It is a reusable presentation component
that separates Skia drawing from framebuffer presentation.

**Architecture:**

Skia determines the pixels. `PixData` owns the CPU image. OpenGL presents that image.
The presenter owns its GPU resources (texture, shaders, VAO/VBO) but does not take
ownership of `PixData` — the caller retains ownership and lifetime.

**Usage:**

```csharp
// 1. Create a GL context on the window
wnd.GLInitVersioned(3, 3);
var gl = GL.GetApi(wnd.GLGetProcAddress);

// 2. Create the presenter
var presenter = new GLPixDataPresenter(gl);
presenter.SetViewport(width, height);

// 3. Each frame: draw to PixData with Skia, then present
PixData pixelBacking = FixedPixDataRenderer.CreateFixed(width, height, (canvas, info) =>
{
    // Draw game content with Skia
});

wnd.GLMakeCurrent();
presenter.Present(ref pixelBacking);
wnd.GLPresent();

// 4. On resize
presenter.SetViewport(newWidth, newHeight);

// 5. On shutdown
wnd.GLMakeCurrent();
presenter.Dispose();
```

**Pixel format support:**

The presenter uses `GLTextureHelper.WritePixels` for uploads, which supports all formats
mapped by `GLPixFormatMap`: `rgba:int8`, `bgra:int8`, `rgb:int8`, `bgr:int8`,
`rgba:float32`, `rgb:float32`, and their int16 variants. Unsupported formats are
automatically converted via fallback. SlideScramble's default `bgra:int8` format is
directly uploadable without conversion.

**Filtering:**

Set `presenter.Filter = TextureFilter.Nearest` for pixel-accurate presentation (default)
or `TextureFilter.Linear` for smooth scaling.

**Diagnostics:**

Enable `presenter.CollectDiagnostics = true` to collect per-frame timing data:
`TextureUploadMs` (CPU-side upload time), `DrawSubmissionMs` (CPU-side draw time),
and texture/viewport dimensions. These are CPU timings, not GPU completion times.

**Fallback:**

If GL context creation fails, fall back to `windowHandle.PresentPix(ref pixelBacking)`.
The presenter catches shader compilation errors and texture upload failures, setting
`LastError` for inspection.

**Relationship to OpenGLCrystalTest_Texture:**

The presenter follows the same GL context creation, shader compilation, and texture
management patterns established by `OpenGLCrystalTest_Texture`, but is designed as a
reusable component rather than a self-contained demo.

**Platform notes:**

- Requires OpenGL 3.3+ core profile.
- The GL context must be current on the calling thread.
- A non-GL window cannot be converted to a GL window after creation; call
  `GLInitVersioned` before the first draw.
### Reusable layout hosts

[CrystalLayoutHost](CrystalLayoutHost.md) packages a local interaction router
with a layout participant and optional drawing bindings. It can be registered
as one target in another router. The host forwards input using the same local
coordinate and capture contract described above.

## Control-level Tab handling

`ICrystalInteractionTarget.HandleTab(bool shift)` is optional and defaults
to unhandled. CrystalPanelWindow offers Tab to its application command first,
then to the eligible focused control. Nested layout hosts forward the request
to their focused descendants. A handled Tab stays with the control and does
not run traversal or the ordinary key handler. An unhandled Tab runs the
existing forward or backward traversal. Ctrl+Tab retains ordinary key
dispatch, and commands can still intercept modified keys.

A standalone editor can receive a named Tab via its existing `KeyDown` path.
Use `TextInput` for committed text such as paste. The native Tab key and text
input are separate paths, so a host handling the key should not synthesize
an additional text-input event for it.

See [Crystal cursors](CrystalCursors.md) for cursor inheritance, hover coordinates, and pixel ownership.

## Contextual input

See [Crystal contextual actions](CrystalContextualActions.md) for the optional
request route through hosts and realized list items and the managed panel overlay.
