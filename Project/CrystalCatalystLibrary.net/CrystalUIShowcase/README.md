# Crystal UI Showcase

A live technology reference built with CrystalPanelWindow, CrystalLayoutHost
and the controls themselves. Source: ShowcasePanel.cs. Build CrystalCatalystLibrary
in a configured NewAge shell and launch `CrystalUIShowcase` using its staged
launcher (Windows or Linux). The native host must already be built.

## Specimens and maintainer smoke

- **Lock/unlock** — toggle state and palette. Compare direct drawings at
  different sizes, image button and realized glyph. Check transparent edges
  and the visibly open shackle.
- **Slider** — starts at 1.5. Enter -0.3 or 2, switch Bound/Open and verify
  the text stays unchanged until you drag either slider or use axis-specific arrows/Home/End.
  Both sliders must project the same value; vertical increases upward. Invalid text
  remains a draft. Check capture on pointer departure and focus changes.
- **Tabs** — add/remove, switch positions, select any header, overflow by
  adding items, and resize. Watch header and content acquisition/release
  counts. The active content alone is realized; closing the selected item
  chooses its neighbor. Remove every item, then add again.
- Resize from wide to narrow, check adjacent notes and controls, then close.
  Repeat on Windows and Linux under Wayland; watch for shutdown exceptions.

The headless draw test is in CrystalCatalystLibrary.Tests. The showcase
does not replace the standalone [glyph](../docs/CrystalLockGlyph.md),
[slider](../docs/CrystalSlider.md) and [tabs](../docs/CrystalTabs.md) contracts.

## Parameter editor page

Select **Switch showcase page** at the upper right. The three presentations
share one unrestricted finite float. Enter 2.5, then an incomplete minus sign;
the other presentations and committed-value label must retain 2.5. Step or
drag another presentation to replace the draft, or use Set 1.5 externally.
Try tab focus and keyboard editing on both platforms. The WaveSettings record
is defined by the Showcase, not CrystalSkia: move amplitude/period and toggle
symmetry; the graph and committed summary must follow. Resize the window,
switch back to the first page and repeat the old glyph/slider/tabs smoke.
See [parameter editor contracts](../docs/CrystalParameterEditors.md).

## Contextual interaction page

Select **Switch showcase page** twice from the initial page. Try the standard
menu inherited from the host, the local specialized composer menu, read-only
inherited editing, and the editor that explicitly declines the fallback. Right-click preserves selection even outside it; Menu or
Shift+F10 opens the focused offering. Resize, dismiss with Escape or the
outside pointer, and switch pages. The invocation counter changes only when a
provider is requested. See [contextual actions](../docs/CrystalContextualActions.md)
and [Crystal Object Experience](../../../docs/CrystalObjectExperience.md).

## Hierarchical navigation page

Select **Switch showcase page** three times from the initial page. Both trees
navigate the same artistic composition; A uses standard solid connectors,
B uses a composer-drawn dashed treatment. Expand *Radial ornaments* and
*Crystal crown* independently. Use the archive disclosure to discover 300
studies and scroll: the acquired/released/live counts track viewport leases,
not the logical hierarchy.

Use Add variation, Remove last, Reorder and Reveal crown. Confirm the other
tree reflects source mutation without copying navigation state. Right-click
an unselected row; the menu title and actions must name that row. Reveal in
the other tree, then use arrows, Space, Enter, Menu key or Shift+F10, Escape
and outside dismissal. Open a menu and collapse/removal via another source
mutation in a custom consumer; ensure the stale context is withdrawn. Switch
pages and return: viewport leases are released while hidden and expansion
and scroll preferences survive. Check narrow layouts, variable-height inner
prism row, offscreen connector continuation, rapid expansion/scroll, and
closing the window. Repeat on Wayland and Windows. No native rebuild is
needed beyond the matching existing clipboard/window binaries.

[CrystalTree developer guide](../docs/CrystalTree.md).

The filesystem page follows the hierarchy page. Use the current policy button to cycle
selection policy, exercise the tree, browse history, filter and hidden entries,
Ctrl-click toggles, Shift-click ranges and Ctrl+Shift-click additive ranges,
and observe the current logical entry (name, directory/file, link/hidden flags)
independently of the accepted path reported below it. In Save mode type a filename,
select a directory, navigate through history, and refresh: the draft stays intact.
Selecting a file populates the filename. Switch to Open to exercise its existing
directory selection and acceptance behavior. The demonstration observes semantic
selection without realizing another row or opening the selected file. It does not
execute any file writes. See [CrystalFilePicker](../../../docs/CrystalFilePicker.md).

The filesystem page cycles six composer policies (single/multiple files,
single/multiple directories, mixed multiple, Save). Choose via checkboxes,
Space, Select all or Clear; inspect independently and try entering a filename
twice to toggle it on and off. Directory modes expose the synthetic current
directory `.`, even at a root. Accepted paths are displayed, never written.
