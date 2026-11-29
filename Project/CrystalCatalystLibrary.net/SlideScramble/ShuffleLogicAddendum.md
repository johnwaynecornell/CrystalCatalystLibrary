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

## Clockwise Shuffles

![Clockwise circular arrow](images/shuffle-logic/clockwise.svg)

### `Shuffle.CircleStar` (○→☆)

![Before: ○ ☆ / △ □. After: □ ○ / △ ☆. Fixed tile: Triangle. Inverse: Shuffle.SquareStar.](images/shuffle-logic/circle-star.svg)

Inverse: `Shuffle.SquareStar` (□→☆). Atlas formula: `Lens.CircleSquare.A`.

### `Shuffle.StarSquare` (☆→□)

![Before: ○ ☆ / △ □. After: ○ △ / □ ☆. Fixed tile: Circle. Inverse: Shuffle.TriangleSquare.](images/shuffle-logic/star-square.svg)

Inverse: `Shuffle.TriangleSquare` (△→□). Atlas formula: `Lens.StarTriangle.B`.

### `Shuffle.SquareTriangle` (□→△)

![Before: ○ ☆ / △ □. After: △ ☆ / □ ○. Fixed tile: Star. Inverse: Shuffle.CircleTriangle.](images/shuffle-logic/square-triangle.svg)

Inverse: `Shuffle.CircleTriangle` (○→△). Atlas formula: `Lens.SquareCircle.B`.

### `Shuffle.TriangleCircle` (△→○)

![Before: ○ ☆ / △ □. After: △ ○ / ☆ □. Fixed tile: Square. Inverse: Shuffle.StarCircle.](images/shuffle-logic/triangle-circle.svg)

Inverse: `Shuffle.StarCircle` (☆→○). Atlas formula: `Lens.TriangleStar.A`.

## Counterclockwise Shuffles

![Counterclockwise circular arrow](images/shuffle-logic/counterclockwise.svg)

### `Shuffle.StarCircle` (☆→○)

![Before: ○ ☆ / △ □. After: ☆ △ / ○ □. Fixed tile: Square. Inverse: Shuffle.TriangleCircle.](images/shuffle-logic/star-circle.svg)

Inverse: `Shuffle.TriangleCircle` (△→○). Atlas formula: `Lens.StarTriangle.A`.

### `Shuffle.SquareStar` (□→☆)

![Before: ○ ☆ / △ □. After: ☆ □ / △ ○. Fixed tile: Triangle. Inverse: Shuffle.CircleStar.](images/shuffle-logic/square-star.svg)

Inverse: `Shuffle.CircleStar` (○→☆). Atlas formula: `Lens.SquareCircle.A`.

### `Shuffle.TriangleSquare` (△→□)

![Before: ○ ☆ / △ □. After: ○ □ / ☆ △. Fixed tile: Circle. Inverse: Shuffle.StarSquare.](images/shuffle-logic/triangle-square.svg)

Inverse: `Shuffle.StarSquare` (☆→□). Atlas formula: `Lens.TriangleStar.B`.

### `Shuffle.CircleTriangle` (○→△)

![Before: ○ ☆ / △ □. After: □ ☆ / ○ △. Fixed tile: Star. Inverse: Shuffle.SquareTriangle.](images/shuffle-logic/circle-triangle.svg)

Inverse: `Shuffle.SquareTriangle` (□→△). Atlas formula: `Lens.CircleSquare.B`.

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
