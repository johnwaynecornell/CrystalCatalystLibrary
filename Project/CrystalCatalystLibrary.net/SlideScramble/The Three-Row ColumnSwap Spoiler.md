# The Three-Row ColumnSwap Spoiler

*Four ColumnSwaps, three working rows, and one disappearing three-cycle.*

**Board:** 4 × 4  
**Rule set:** `ColumnLogic` (ColumnSwap only; no Slides, Shuffles, or RowSwaps)  
**Challenge:** Restore a three-cycle in row 3 without changing the solved board elsewhere  
**Example solution:** 4 logical operations  
**Coordinates:** One-based `[column,row]`; `○@(c,r)` names the Circle anchor of the Portable Lens

## What is the challenge?

All four rows initially appear solved except for three displaced tiles in row 3:

```text
                  Columns
                   1  2  3  4
Row 1              1  2  3  4
Row 2              1  2  3  4
Row 3              1  3  4  2   ← three-cycle
Row 4              1  2  3  4
```

The numbers in each row are the **column identities** of its tiles, so `1 3 4 2` in row 3 corresponds to these one-based tile identities:

```json
[
  [[1,1], [2,1], [3,1], [4,1]],
  [[1,2], [2,2], [3,2], [4,2]],
  [[1,3], [3,3], [4,3], [2,3]],
  [[1,4], [2,4], [3,4], [4,4]]
]
```

Every ColumnSwap exchanges adjacent columns **in two adjacent rows at once**. Correcting row 3 therefore seems to spoil an otherwise completed row. The challenge is to make those disturbances cancel, using only ColumnSwaps.

> **Play first, if you like.** The next sections explain why the puzzle is solvable and then reveal an exact four-operation solution.

## Why a three-cycle?

A ColumnSwap consists of two transpositions, one in each affected row. Its overall permutation is **even**. Any number of ColumnSwaps remains even.

That means a challenge made by exchanging just two tiles—for example `[3,4]` with `[4,4]` in an otherwise solved board—has **odd** parity and cannot be solved by ColumnSwap alone.

A three-cycle, by contrast, is even. It is the simplest nontrivial disturbance that can remain in one row while still allowing a ColumnSwap-only solution.

This is also a useful endgame to study: solving a board in a natural top-to-bottom, left-to-right order can leave a small cycle in the last active row. Here we deliberately place it in **row 3** instead, keeping rows **2 and 4 visible as working rows**.

## How do three rows solve one row?

Let **A** and **B** be two neighboring ColumnSwaps. Use the ordinary Portable Lens geometry:

```text
○  ☆
△  □
```

Both example moves use **Circle → Star** (`UpLeft`), with the Circle anchor at the listed coordinate.

- **A:** `○@(2,2)` — exchanges columns 2 and 3 in **rows 2 and 3**.
- **B:** `○@(3,3)` — exchanges columns 3 and 4 in **rows 3 and 4**.

Each move is its own inverse: performing A twice restores rows 2 and 3, and performing B twice restores rows 3 and 4. But A and B overlap on **row 3**, where their exchanges do **not** commute.

That gives us the sequence:

```text
A → B → A → B

○@(2,2)  ○→☆
○@(3,3)  ○→☆
○@(2,2)  ○→☆
○@(3,3)  ○→☆
```

### Follow the rows

Each row below shows column identities at that step. Rows 1 and 4 are not omitted from the calculation: row 1 is never touched, while row 4 is deliberately disturbed and then restored.

| Step | Row 2 (buffer) | Row 3 (target) | Row 4 (buffer) |
|---|---|---|---|
| Start | `1 2 3 4` | **`1 3 4 2`** | `1 2 3 4` |
| **1. A** · `○@(2,2)` | `1 3 2 4` | `1 4 3 2` | `1 2 3 4` |
| **2. B** · `○@(3,3)` | `1 3 2 4` | `1 4 2 3` | `1 2 4 3` |
| **3. A** · `○@(2,2)` | **`1 2 3 4`** | `1 2 4 3` | `1 2 4 3` |
| **4. B** · `○@(3,3)` | **`1 2 3 4`** | **`1 2 3 4`** | **`1 2 3 4`** |

After the second A, row 2 is back where it belongs. After the second B, row 4 is also restored. Row 3, however, has undergone a useful net three-cycle because A and B exchange *different neighboring pairs* within that row.

The outer rows cancel; the middle row changes. **That is the spoiler.**

## What makes this technique useful?

The important lesson is not that every puzzle ends with exactly four operations. It is that a locally solved row need not remain untouched throughout a solution. A neighboring row can safely serve as temporary working space when the disturbance is deliberately undone.

More abstractly, this four-move construction is the commutator of two overlapping involutions: `A B A B`, since `A⁻¹ = A` and `B⁻¹ = B`. The overlap creates a change in the target row while the exclusive effects in the two buffer rows cancel.

This example uses three consecutive rows without crossing the wraparound boundary. On a toroidal board the same idea can also use a wrapped pair, such as rows 4 and 1. The wraparound offers more places to position the working rows, but **it is not required** for this particular solution.

## Try it yourself

See the `The Three-Row ColumnSwap Spoiler` challenge in-game through the Callenges menu.

Create or load the starting board above with the **ColumnLogic** preset, then attempt the challenge before reading the four-move sequence. Experiment with which rows are disturbed, and look for ways to use the same neighboring row twice so that it returns to its original state.

**Related idea:** The same construction works with rows and columns exchanged, using **RowSwap** to solve a three-cycle in a column while borrowing two adjacent columns.
