# Crystal Text Editor Demo

A small Crystal window with a multiline editor and a status footer. It uses the same
windowing and Skia layers as SlideScramble. Run it from the repository root in a
configured NewAge environment with the CrystalCatalystLibrary native library built.

```bash
dotnet run --project Project/CrystalCatalystLibrary.net/CrystalTextEditorDemo
```

Click to focus the editor, drag to select, and use Ctrl+C, Ctrl+X, and Ctrl+V with the
system clipboard. Enter adds a line, Ctrl+Enter commits an in-memory snapshot, and
Escape restores that snapshot. Use the arrow keys, mouse wheel, or visible scroll bars to scroll. F2 toggles word wrap.
Ctrl+Insert copies and Shift+Insert pastes.
Typed input follows the window binding's printable ASCII key events. Paste can deliver
Unicode text.

`EditorWindow` registers the editor with `CrystalInteraction` as an `ICrystal` target.
The router handles pointer capture, focus, and conversion from window coordinates to
editor coordinates. The host forwards key, text, and idle events to the router and
calls `ICrystalSkia.OnDraw` to draw the editor on a raster surface. The window presents
that surface through `PresentImage`. The host keeps the commit snapshot and connects
the editor's clipboard callbacks to `CrystalTextClipboard`.
