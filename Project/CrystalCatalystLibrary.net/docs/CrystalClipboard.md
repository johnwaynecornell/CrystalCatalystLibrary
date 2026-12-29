# Crystal clipboard services

A `CrystalPanelWindow` factory receives clipboard bindings for the system
clipboard. Callers embedding a panel can supply their own accessors through
`CrystalPanelServices`.

```csharp
var text = services.GetClipboard?.Invoke("text");
if (text is not null)
{
    text.Value = "Café · 漢字 · 🙂";
    string? currentText = text.Value;
}

var html = services.GetClipboard?.Invoke("html");
if (html is not null)
{
    html.Value = "<b>Hello Crystal!</b>";
    string? fragment = html.Value;
}

var images = services.GetImageClipboard?.Invoke();
if (images is not null)
{
    using var image = images.Value;
    if (image is not null)
        images.Value = image;
}
```

## Access and ownership

Acquiring or inspecting a binding does not contact the native clipboard.
Evaluating `Value` runs its accessor on the window thread. Read and write
accesses are fresh, including repeated writes of the same value. Bindings
can be retained for the lifetime of the window.

A null binding means an unknown or unavailable capability. A null read means
no compatible payload is available, or that the owning window has closed.
An empty text string is valid. Assigning null is invalid and leaves the
clipboard alone. A write through a retained binding after window closure
throws `ObjectDisposedException`. Native or conversion failures are sent to
`ShowStatus` and thrown to the typed caller. A nested native read or write
fails while an existing transfer is pumping events.

`ReadClipboard` and `WriteClipboard` still supply plain text for existing
panels. Their window implementations use the same transport and report
recoverable failures through `ShowStatus`. A failed legacy read returns null.
Panels should keep checking the intended editor and its focus after a
synchronous paste.

Each image read gives the caller an independently disposable `SKImage`.
An image write borrows the image for the call and encodes it immediately.
Deferred delivery retains only encoded bytes, so the source image can be
disposed when the call returns. Use the image binding's `Value` as exposed
by `GetImageClipboard`. Its specialized accessor avoids the last-value
storage used by the general JWCEssentials `BoundVar<SKImage?>` property.

## Formats

All bindings are views of the same clipboard. Writing replaces its content
with the representations provided by that write.

| Binding | Representations |
| --- | --- |
| `text` | Unicode text. Windows uses CF_UNICODETEXT. X11 reads plain-text, UTF-8 and legacy STRING/TEXT targets. |
| `html` | HTML source or fragment. Windows wraps and unwraps CF_HTML. Linux uses text/html and can read legacy HTML aliases. No plain-text rendering is synthesized. |
| `rtf` | RTF source. Windows uses registered Rich Text Format. X11 offers text/rtf and application/rtf. The string preserves RTF bytes as Latin-1. Use RTF escape sequences for non-Latin-1 text. |
| `svg` | SVG source. Linux uses image/svg+xml. Windows uses the registered format of the same name. |
| `files` | One absolute local path per line. Windows uses CF_HDROP and Linux uses text/uri-list. The clipboard contains path references. |
| Image | Writes PNG to preserve alpha and pixels. Reads prefer PNG and also accept BMP, including Windows DIB/DIBV5 translated by the native layer. X11 also accepts advertised JPEG, WebP, and GIF decodable by Skia. Animated images are read as a still. |

Markup is exchanged as source. The bindings validate encoding but do not
parse RTF, SVG, or HTML. Which formats another application exposes and
requests depends on that application. PNG-only writes require a recipient
that accepts PNG. Desktop and window-server resource limits still apply to
large selections.

Windows writes materialize formats before transferring ownership. X11
typically provides data on request while the window owns the selection.
X11 persistence transfers bytes to an external clipboard manager via
`SAVE_TARGETS`.

On Wayland, Crystal prefers the native backend when it can bind
`ext_data_control_manager_v1` and a seat. It advertises the supplied MIME
representations together and reads each representation independently.
For native publication, deploy the Crystal-built `crystal-clipboard`
executable beside `libCrystalCatalystLibrary.so`. The build stages them
together. Crystal materializes the offered bytes on the calling thread
and passes them to the owner through a private socket. Ordinary copy
ends when the source window closes. Persistent copy keeps serving the
materialized bytes after the producer exits, until another owner replaces
the selection or the compositor disconnects.

When native support is unavailable, visible XWayland windows can use
the desktop's X11 bridge for interactive copy and paste. The utility
fallback uses `wl-copy` and `wl-paste`. It publishes one representation
per write, with PNG first, then the first BMP, plain text, HTML, or file
URI in enumeration order, then the first format if none match. Utility
publication lasts as long as the compositor and `wl-copy` owner are
available.

See the [native clipboard test guide](../../../Test/ClipboardTests.md)
for backend prerequisites and isolated test commands.

## ClipboardDemoPanel

From the managed solution directory:

```sh
dotnet run --project CrystalClipboardDemo
```

Select Text, HTML, RTF, SVG, Files, or Image. Edit the source and use
**Write Clipboard**, then use **Read Clipboard** to inspect the current
representation. Image mode displays the generated sample and a separate
result preview. **Copy Result Image** sends the retrieved image back.
For a file-list write, enter paths that the receiving application can use.
The source and result editors also support the existing plain-text clipboard
shortcuts.

Content selectors and commands are ordinary CrystalButtons in a wrapping
FlowLayout. The editors and previews use a StripLayout. The panel tracks
the selected type and uses the same read and write commands for each
selection. This leaves the grouping, selection styling, and retained
clipboard accessors available as patterns for future toolbars.

## Semantic JSON interchange

The existing `GetClipboard(format)`/text binding supports these string formats:

- `application/json`
- `application/vnd.newage.palette+json`
- `application/vnd.newage.operation-preset+json`

Writing a vendor format offers the same UTF-8 JSON in the vendor format,
generic JSON and ordinary plain text. Generic JSON offers JSON and plain text.
Reading prefers the requested representation, then generic JSON, then supported
plain-text aliases. Always validate the payload's format/version/contents:
clipboard MIME labels are not proof of validity. The binding does not interpret
JSON itself. Existing text and PNG semantics remain unchanged.

Windows registers these identifiers in the existing native data-object markup
table and transfers them as NUL-terminated UTF-8 markup. Wayland's native
multi-representation backend carries the MIME names directly; the legacy
utility fallback may expose only plain text. No new native dependency or
clipboard service interface is required. Rebuild the Windows native library
as well as managed CrystalSkia before cross-platform smoke testing.
