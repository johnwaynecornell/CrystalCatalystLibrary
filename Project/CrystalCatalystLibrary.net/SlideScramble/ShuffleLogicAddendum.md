# Shuffle Logic Addendum

The Portable Lens lets you cycle three tiles inside a 2×2 window on the wraparound
board. This companion to the [Portable Lens guide](PortableLens.md) shows what
each live Shuffle drag does and how to undo it.

## Read the lens

The lens positions are Circle and Star on top, Triangle and Square below
(`○ ☆ / △ □`). Circle anchors the lens. In `○@(column,row)`, the column comes
first and both coordinates are one-based. The lens can wrap across either or
both board edges.

`Shuffle.CircleStar` means drag from the Circle position to the adjacent Star
position (`○→☆`). Every `Shuffle.<Source><Target>` name follows this convention.
The shapes in the **before** grid label the tiles by their starting positions.
The **after** grid follows those same tiles, with the same screen orientation.
The dashed outline marks the stationary cell.

## Follow the three-cycle

Drag to a horizontal or vertical neighbor. The source tile moves to the target,
the target tile moves to the source’s diagonal corner, and the diagonal tile
moves to the source. The source’s other neighbor stays fixed, and every tile
outside the lens returns to its starting cell. Three repetitions restore the
board.

For the inverse, keep the lens in place and read the symbols by position again.
Start at the corner diagonally opposite the original source and drag to the
same target. For example, after `Shuffle.CircleStar` (`○→☆`), use
`Shuffle.SquareStar` (`□→☆`) to restore the board.

Clockwise and counterclockwise describe the order in which the three tiles move
through their positions, viewed in the lens’s screen orientation.

Each 2×2 grid mirrors the lens. Find a gesture in the corner where its drag
starts. To find its inverse, switch grids and look in the diagonally opposite
corner. Both gestures end at the same symbol.

## Clockwise Shuffles

![Clockwise circular arrow](images/shuffle-logic/clockwise.svg)

| Left column | Right column |
| --- | --- |
| `Shuffle.CircleStar` (○→☆)<br>![Before: ○ ☆ / △ □. After: □ ○ / △ ☆. Fixed tile: Triangle. Inverse: Shuffle.SquareStar.](images/shuffle-logic/circle-star.svg)<br>Inverse: `Shuffle.SquareStar` (□→☆).<br>Atlas formula: `Lens.CircleSquare.A`. | `Shuffle.StarSquare` (☆→□)<br>![Before: ○ ☆ / △ □. After: ○ △ / □ ☆. Fixed tile: Circle. Inverse: Shuffle.TriangleSquare.](images/shuffle-logic/star-square.svg)<br>Inverse: `Shuffle.TriangleSquare` (△→□).<br>Atlas formula: `Lens.StarTriangle.B`. |
| `Shuffle.TriangleCircle` (△→○)<br>![Before: ○ ☆ / △ □. After: △ ○ / ☆ □. Fixed tile: Square. Inverse: Shuffle.StarCircle.](images/shuffle-logic/triangle-circle.svg)<br>Inverse: `Shuffle.StarCircle` (☆→○).<br>Atlas formula: `Lens.TriangleStar.A`. | `Shuffle.SquareTriangle` (□→△)<br>![Before: ○ ☆ / △ □. After: △ ☆ / □ ○. Fixed tile: Star. Inverse: Shuffle.CircleTriangle.](images/shuffle-logic/square-triangle.svg)<br>Inverse: `Shuffle.CircleTriangle` (○→△).<br>Atlas formula: `Lens.SquareCircle.B`. |

## Counterclockwise Shuffles

![Counterclockwise circular arrow](images/shuffle-logic/counterclockwise.svg)

| Left column | Right column |
| --- | --- |
| `Shuffle.CircleTriangle` (○→△)<br>![Before: ○ ☆ / △ □. After: □ ☆ / ○ △. Fixed tile: Star. Inverse: Shuffle.SquareTriangle.](images/shuffle-logic/circle-triangle.svg)<br>Inverse: `Shuffle.SquareTriangle` (□→△).<br>Atlas formula: `Lens.CircleSquare.B`. | `Shuffle.StarCircle` (☆→○)<br>![Before: ○ ☆ / △ □. After: ☆ △ / ○ □. Fixed tile: Square. Inverse: Shuffle.TriangleCircle.](images/shuffle-logic/star-circle.svg)<br>Inverse: `Shuffle.TriangleCircle` (△→○).<br>Atlas formula: `Lens.StarTriangle.A`. |
| `Shuffle.TriangleSquare` (△→□)<br>![Before: ○ ☆ / △ □. After: ○ □ / ☆ △. Fixed tile: Circle. Inverse: Shuffle.StarSquare.](images/shuffle-logic/triangle-square.svg)<br>Inverse: `Shuffle.StarSquare` (☆→□).<br>Atlas formula: `Lens.TriangleStar.B`. | `Shuffle.SquareStar` (□→☆)<br>![Before: ○ ☆ / △ □. After: ☆ □ / △ ○. Fixed tile: Triangle. Inverse: Shuffle.CircleStar.](images/shuffle-logic/square-star.svg)<br>Inverse: `Shuffle.CircleStar` (○→☆).<br>Atlas formula: `Lens.SquareCircle.A`. |

## Atlas formulas and recordings

Each directed gesture maps to an existing [Shuffle Atlas formula](PortableLens.md#shuffle-atlas).
For example, `Shuffle.CircleStar` uses `Lens.CircleSquare.A`. The `Shuffle.*`
names are reading notation for the live gestures. The `Lens.*.A` and
`Lens.*.B` names identify the four-step row and column rotation recipes.
A Shuffle counts as one logical move in the [ShuffleLogic preset](ShuffleLogic.md).

[Recording v5](SessionRecording.md) establishes the corrected gesture convention
for new Shuffles. Historical recordings retain their gesture metadata and
primitive expansions. Playback, animation, and time reversal follow the stored
rotations. The inverse gestures above describe live moves under the current
convention. The JSON `lensAnchor` is one-based in v4 and v5, and the internal
operation coordinates are zero-based.
