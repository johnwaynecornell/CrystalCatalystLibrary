# Crystal Text Editor Demo

A Crystal panel with a multiline editor, command toolbar and status footer. It uses the same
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

| Key | Action |
| --- | --- |
| F3 | Toggle read-only mode. Try typing, Backspace, Enter, Tab, cut or paste. Selection and Copy still work. |
| F4 | Cycle default, thick-line, block, and underline carets. |
| F5 | Capture caret, selection and scroll offsets. |
| F6 | Restore the saved state in the current editor. |
| F7 | Replace the editor, dispose the old one, and restore the saved state before assigning the replacement's viewport. |
| F8 | Copy the captured JSON to the system clipboard. |
| F9 | Toggle between five logical pixels of padding and zero. |
| F10 | Toggle regional cursors. Hover the text, bottom scrollbar and right scrollbar to compare. |

Select some text and scroll away from it using the wheel or scrollbars, then
capture with F5. Move the caret, resize the window, or edit the text before
pressing F6 or F7. The saved state applies to the current text and viewport.
If the restored selection is offscreen, scroll back to inspect it.

`CrystalPanelWindow` supplies clipboard services and routes input through
`CrystalLayoutHost`. The panel binds a replacement editor at the same layout
slot and restores it before giving it the viewport. The panel separately keeps
the application text used by Ctrl+Enter and Escape.
