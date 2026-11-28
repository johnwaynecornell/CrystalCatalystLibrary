# SlideScramble board and Session layout

The Session panel previously picked the largest gutter around a board that had already been sized. A wide board could leave no gutter large enough for readable controls. The layout now reserves room for the panel and fits the board into the remaining content rectangle.

The calculator evaluates a panel to the right and a panel below. Each candidate reserves HUD and footer space and separates the panel from the board frame. The panel keeps its normal text and control sizes, uses a width from 240 to 320 pixels, and fits three or four button columns. The board is centered in its region with square cells. Stacked wins when it makes cells more than four pixels larger or when side by side cannot fit. The four-pixel threshold gives close comparisons a consistent outcome without retaining resize history.

A candidate needs at least 24 pixels per board cell and enough room for the whole panel. If neither arrangement fits, the board uses the centered board-only layout and the footer asks for a larger window. Session controls return automatically when space permits, and the filename editor releases focus and capture while unavailable. Hiding Session controls or entering the board editor also uses the full board region.

`Window.UpdateTileView` caches an immutable snapshot by window dimensions, grid dimensions, effective media visibility, and layout constraints. Drawing, resize, and board pointer entry points refresh that key. The window projects the board bounds into the existing tile view consumed by editor, lens, and animation code. Session drawing and hit testing use the same panel and button bounds. The filename editor receives its window-relative bounds from the same panel.

A future CrystalLayout could share rectangle partitioning, constrained aspect fitting, and snapshot caching or publication. SlideScramble would continue to supply its HUD reservations, board aspect ratio, Session control dimensions, and arrangement preference. The window would continue to apply the snapshot to rendering and input targets.
