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
