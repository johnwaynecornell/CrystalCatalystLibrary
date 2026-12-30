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
