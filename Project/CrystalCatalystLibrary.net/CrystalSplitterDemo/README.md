# Crystal Splitter Lab

Run from a configured NewAge workspace after building the native library.

```bash
dotnet run --project Project/CrystalCatalystLibrary.net/CrystalSplitterDemo
```

| Scenario | What to exercise |
| --- | --- |
| Editors · F1 | Drag, select, copy and paste in two editor panes. The reference pane is read-only. |
| Competing · F2 | Change either pane's spatial requirements. Raise them until the split becomes infeasible, then lower them or resize. The toolbar stays available. |
| Adaptive · F3 | Narrow the toolbar allocation and rotate the split. Watch the diagnostics as buttons wrap and use smaller presentations. |
| Aspect · F4 | Watch the centered 5:3 image retain its aspect ratio while unused space in pane A grows or shrinks. |
| Nested · F5 | Resize the simulated test inventory, output and details independently. Tab through both dividers and try both sets of directional keys. |

Rotate the outer divider with **F6**. In Competing, **Ctrl+1 / Ctrl+2**
decrease or increase A's requirement, and **Ctrl+3 / Ctrl+4** do the same
for B. While dragging, push beyond a constraint and then reverse. The
requested percentage tracks the pointer and the achieved percentage tracks
the displayed division.

**F7** captures the current scenario's divider state and **F9** copies the
capture as JSON. **F8** restores it in place. **F10** constructs a replacement
outer splitter using the same borrowed panes and restores the capture before
negotiation. The Nested scenario captures its inner divider independently.
Try capturing a constrained ratio, resizing the window, and restoring it.

**F11** cycles line, dots, rounded handle, and hover-only divider painting.
**F12** toggles opaque fill. Both editors and the nested explorer use normal
Crystal input routing and clipboard services.

Use **Cursor** or **Ctrl+F11** to cycle standard, graphic, animated, and
inherited divider cursors. The graphical arrows change axis and color with
orientation. Try the same modes on both dividers in Nested. **Fill** also
switches Editors between the default scrollbar paint and a transparent-track,
inset-thumb treatment matched to the filled splitter.

## Text contextual actions

Both the Editors and Nested scenarios bind the actual editors into the splitter panes.
The root composer delegates standard text actions through the layout host. Right-click
or press Menu / Shift+F10; the read-only Nested panes still permit copy and selection.
Changing scenarios withdraws the old interaction before disposing its resources.
