# Crystal List Lab

Run from an active NewAge workspace with the matched managed and native dependencies.

```sh
dotnet run --project Project/CrystalCatalystLibrary.net/CrystalListDemo
```

| Scenario | Try |
| --- | --- |
| Borrowed | Resize and rotate. Use the nested toolbar and editor. Inspect the aspect-preserving image and compare logical and graphical fallback rows. |
| Lazy | Spin the wheel or drag the thumb rapidly across 5,000 logical items. Compare acquisition, release, active presentations and the committed pixel offset. The arrangement count stays steady during scrolling. |
| Editors | Type and select text, scroll inside an editor, then scroll the editor completely away. Return to it to see the saved text and presentation state. Focus it again with a click or Tab. |
| Inventory | Click a circle to toggle choice. Try Choose current and Clear chosen, then scroll away and back. Use arrows to change current independently. Filter, add, remove, reverse order and simulate running the chosen tests. Informational rows cannot be chosen. |
| Style | Toggle Theme to compare default transparent presentation with a custom frame color, item overlays, scrollbar and cursors. |

The list implementation and authoring examples are described in [CrystalList](../docs/CrystalList.md).

## Contexts and realization

Right-click the borrowed editor or an acquired editor, or focus it and press Menu / Shift+F10.
The panel supplies inherited standard text actions for the actual editor, not the
logical row. Scroll an acquired editor fully away while its context is open
(or change the source); the outgoing request must not execute after withdrawal.
Scroll back and verify that its text and state are retained and a fresh context is
available. In Inventory, right-click the test label or invoke the context while
the list itself owns keyboard navigation to choose/unchoose or copy that test’s
identifier. The independent logical choice survives realization changes.
