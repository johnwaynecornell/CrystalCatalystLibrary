# CrystalToolBarDemo

Run this project from a configured NewAge workspace.

```sh
dotnet run --project CrystalToolBarDemo
```

Use **Change layout** to cycle through wrapped rows, a horizontal strip, and a vertical strip. A strip falls back to wrapped rows or columns when constrained. **Change colors** updates the shared command style while the image-only stop button retains its own style. **Add or remove Details** changes membership while keeping the same button instance.

Use Tab and Shift+Tab to move through the controls, and Space or Enter to activate them. The transparent Native and Managed selectors draw their circles and focus frames from application state and ordinary button interaction state. Select all and Clear update both selectors through the same state method. Run and Stop simulate execution, and the status line reports how many categories are selected.

## Repository Test Explorer

A toolbar can hold commands and small groups of independent or exclusive selectors. A large inventory needs a scrollable item collection that keeps its selection model independent of rendering and filtering. Search, caller-defined item rendering, progress feedback, and read-only multiline output are separate application needs. The demo uses two sample categories and a simulated run state.
