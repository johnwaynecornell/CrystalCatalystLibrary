# SlideScramble

**SlideScramble** is a wraparound row-and-column puzzle built as a showcase application for **CrystalCatalyst**.

Unlike the traditional missing-tile sliding puzzle, SlideScramble has no empty space.

Instead, the player may grab an entire row or column and slide it in either direction. Tiles wrap around the opposite edge of the board, allowing every move to transform the puzzle while preserving the complete grid.

Browse the [SlideScramble Documentation Index](SlideScramble.md.md) for guides, technical notes, and puzzle analyses.

<p align="center">
  <img src="SlideScramble.png"
       alt="SlideScramble running on a 4x4 grid"
       width="900">
</p>

For a documented technique for manipulating small groups of tiles, see the [Portable Lens Guide](PortableLens.md), including the verified swap formulas and Shuffle Atlas diagrams.

## The Puzzle

Each tile has a home coordinate.

The goal is simple:

> Return every tile to its original position.

In **Classic** mode, the mechanism is equally simple:

- drag a row left or right;
- drag a column up or down;
- movement wraps continuously around the grid;
- release to commit the move.

From those rules comes a surprisingly rich puzzle.

A single move affects an entire line of tiles, and fixing one relationship may disturb another. The player therefore works with the structure of the board rather than moving isolated pieces.

## Build Your Own Puzzle

SlideScramble is not limited to a single board size.

The grid can be configured independently in each dimension, making boards such as:

```text
2 x 4
3 x 3
3 x 5
4 x 4
5 x 7
9 x 9
```

possible from the same game.

This changes more than the amount of work required.

A narrow rectangular board behaves differently from a square one. Row and column cycles interact differently, visual strategies change, and patterns that are useful on one geometry may be much less useful on another.

For that reason, grid dimensions act almost like **puzzle parameters or levels**.

SlideScramble can therefore be thought of not only as one puzzle, but as a small generator for a family of related puzzles.

## Command menu

Press **Space** to open the centered command menu. Use **Up** and **Down** to
highlight a command, then **Enter** to run it. You can also click an entry or
use its listed shortcut directly during play. Running a command closes the menu
first. Press **Space** again or **Esc** to close it without running a command.

| Command | Shortcut | What it does |
| --- | --- | --- |
| **Edit Board** | | Opens the board editor. It is the first entry, so **Space**, then **Enter**, opens it. |
| **Rules and Input Preferences** | | Choose a rules preset, customize scramble and solve permissions, or change initial and live input preferences. |
| **Settings** | | Set application preferences or restore their defaults. |
| **Position Portable Lens** | | Click a 2 × 2 lens anchor on the board, then press **Enter** to accept it. |
| **Scramble** | **S** | Mixes the board using the current scramble rules. |
| **Generate Challenge** | | Opens the 1–10 challenge-size control and starts from a solved board. |
| **Reset Board** | **X** | Returns the current grid to its solved arrangement. |
| **Grid Setup** | **G** | Opens the column and row controls. Set each dimension independently from 2 to 9. |
| **3 × 3 Grid** | **1** | Switches to a 3 × 3 square grid. |
| **4 × 4 Grid** | **2** | Switches to a 4 × 4 square grid. |
| **6 × 6 Grid** | **3** | Switches to a 6 × 6 square grid. |
| **8 × 8 Grid** | **4** | Switches to an 8 × 8 square grid. |
| **Session Controls** | **R** | Shows or hides the recording and playback panel. |
| **Challenges** | **C** | Opens the challenge picker and board preview. |
| **Copy Board** | **B** | Copies the current board as JSON containing each tile’s one-based home coordinate. |
| **Copy Lens** | **L** | Copies the positioned lens anchor and its four current tile coordinates as JSON. |
| **Time Reversal** | **Ctrl+Shift+R** | Opens the reversed recording for inspection, starting from the original recording's final board. |
| **Close Menu** | **Space** or **Esc** | Returns to the board. |

The default **Classic** preset uses row and column slides. Other presets enable
Portable Lens operations such as **Shuffle**, **ColumnSwap**, and **RowSwap**;
presets include ShuffleLogic, SwapLogic, TwoWide, TwoTall, Hybrid, ZeroSlide,
and FreeStyle. Scramble permissions, solve permissions, initial input preferences,
and live input preferences are distinct settings. Lens operations require a board
at least 3 × 3; the Rules menu marks them unavailable on smaller boards. See
[Operation and rule architecture](OperationRules.md) for preset behavior and move
costs.

After positioning the lens, drag between neighboring symbols to request Shuffle;
hold **Ctrl** while dragging horizontally or vertically to request a swap. The
available operation depends on the active rules and live input preferences. See
the [Portable Lens Guide](PortableLens.md) for the controls and verified formulas.
The animation menu controls how these operations appear; see
[Operation animation](OperationAnimation.md) for the animation styles and playback
behavior. **Copy Lens** requires a lens to be positioned first.

Turn on **Settings → ShufflePop** to push along the second leg of a Shuffle
cycle. With the lens arranged as `○ ☆ / △ □`, drag `☆ → □` to perform
`Shuffle.CircleStar`. This mapping applies to new ordinary lens drags. Ctrl
swaps and playback retain their usual controls and behavior. See the
[Shuffle Logic Addendum](ShuffleLogicAddendum.md) for the canonical cycles.

ShufflePop adds a brief compression and bounce to the selected animation.
**Primitive** shows all four Atlas rotations between those effects. Choose
**Operation Animation → Instant** to skip the effect.
ShufflePop is off by default, so ordinary drags use Standard Shuffle.

During classic play, drag a row or column and release to commit a move. **Esc**
cancels an active drag or closes Grid Setup or Session Controls.

## Settings

Changes in **Space → Settings** take effect immediately and are saved automatically
to the versioned `settings.json` in your user configuration directory.

| Platform | Settings file |
| --- | --- |
| Linux | `$XDG_CONFIG_HOME/SlideScramble/settings.json` when `XDG_CONFIG_HOME` is an absolute path, otherwise `~/.config/SlideScramble/settings.json` |
| Windows | `%LOCALAPPDATA%\SlideScramble\settings.json` |

| Preference | Default |
| --- | --- |
| Audio | On |
| Notification Chirp | Off |
| Operation Sound | Off |
| Scramble Sound | Off |
| ShufflePop | Off (Standard Shuffle) |
| Operation Animation | Automatic, per operation |
| Lens in scramble and playback | On |

**Operation Sound** plays one pop per committed player move and during forward or
backward Playback, including autoplay. **Scramble Sound** plays one pop per committed
operation during Generate Challenge and Scramble. The two settings work independently
with every animation style and either Shuffle input interpretation. A lens
operation's primitive rotations share one pop. Rejected and canceled operations
produce no pop.

**Notification Chirp** is a separate cue for confirmations. Turning **Audio** off
mutes the optional cues and the game-start and victory chimes while retaining the
individual preferences. The game-start chime follows **Audio** when scrambling ends.

Choose **Reset Settings…** and confirm to restore and save the defaults. Game
rules, board state, challenges, playback position, and recording history belong
to the current game or session and are unaffected by reset. Settings apply only to
how recorded operations are presented during playback.

## In Game Lens UI
The game includes a PortableLens UI. Dragging from one symbol to the next selects an action. An ordinary drag requests Shuffle. Hold `Ctrl` and drag horizontally for ColumnSwap or vertically for RowSwap, when the active input rules allow it.

The Lens will always be abstract and does not need the UI to be of value.

### Summoning the Lens
- Use the "Position Portable Lens" command in the game menu. Click to position the lens then press 'enter' to set
- Double Click a cell in play

### Commands while the in game lens UI is active
| Action | Policy | Reason |
| --- | --- | --- |
| Scramble (`S`), Reset Board (`X`), grid presets (`1`–`4`), Grid Setup (`G` or the Grid button), Edit Board, Generate Challenge | Reject with a footer hint in positioning and accepted states | These commands compete with board interaction. Press Esc to leave the lens explicitly before continuing. |
| Drag from a board cell outside an accepted lens | Reject with a footer hint | Board drags belong to the lens while it is accepted. A stationary double-click can still reposition it. |
| Open Commands (`Space`) or browse Challenges (`C`) or Session Load during a lens drag | Reject with a footer hint | Opening a popup would intercept the drag release. Release the drag or press Esc first. |
| Browse or cancel a selector with a stationary lens, copy, toggle Session visibility, record or stop recording, save, change input preferences | Keep the lens | These actions can coexist with positioning or an accepted lens. Normal session and rule restrictions still apply. |
| Load a board or recorded moves, reverse a session (`Ctrl+Shift+R`), enter Session playback, select different scramble or solve permissions | Dismiss on the validated transition | The board, playback state, or rules for using the lens change. Dismissal clears any pending lens gesture and double-click history. |
| Enter or keypad Enter while positioning, Esc, double-click, Position Portable Lens | Use the existing lens controls | Enter accepts placement, Esc cancels, double-click repositions and accepts, and the menu command starts positioning. |


## Board editor

Open **Edit Board** from the command menu to create a draft of the current
layout. Select a tile, then select another tile to swap the pair. Select the
highlighted tile again to clear the selection. Use **Undo** to reverse the last
swap. Stop any active recording and let the current move or scramble finish
before editing.

| Editor action | Effect |
| --- | --- |
| **Commit & Play** | Uses the draft as the starting board for a fresh run. The timer, move cost, goal, and in-memory recording and playback state reset. |
| **Cancel** or **Esc** | Discards the draft and resumes the previous run. The timer excludes the time spent editing. |
| **Save Challenge** | Saves the current draft as a named starting board with zero recorded moves. You can keep editing, commit, or cancel afterward. The saved challenge remains available in the picker. |

An editor swap changes the starting layout. It does not count as a game move
or appear in a replay. To record a solution from an edited layout, choose
**Commit & Play**, then start recording before making the first game move.
A draft can be saved or played without a known solution.

## Challenge catalog

The picker lists both bundled challenges and boards saved with **Save Challenge**.
Editor saves are separate JSON files in `user-challenges/` beside the executable.
Rebuilding the bundled catalog leaves those files alone. Keep a copy of
`user-challenges/` before deleting or replacing the entire build output directory.

`challenges.json` is a JSON object keyed by challenge names, with session recordings
as values. The bundled file is
copied to the build and publish output; `ChallengeCatalog.LoadBundled()` reads it from
`AppContext.BaseDirectory`, not from the current working directory or `sessions`.
To add a challenge, add a named recording to the source file and rebuild or republish, or edit
the deployed app-base copy. For example, this complete catalog swaps the two bottom-right
tiles of a 4×4 board:

```json
{
  "Bottom-right swap": {
    "format": "SlideScramble",
    "version": 2,
    "width": 4,
    "height": 4,
    "initialCells": [
      [[1, 1], [2, 1], [3, 1], [4, 1]],
      [[1, 2], [2, 2], [3, 2], [4, 2]],
      [[1, 3], [2, 3], [3, 3], [4, 4]],
      [[1, 4], [2, 4], [3, 4], [4, 3]]
    ],
    "moves": []
  }
}
```

Each board is a rectangular permutation of its home coordinates. This version-2 example
uses one-based coordinates and an empty `moves` array, which is valid: the initial
arrangement alone describes the challenge and there are no recorded moves to replay.
Catalogs can also contain current version-5 recordings. Versions 1–2 use the legacy
`moves` representation; versions 3–5 use an `operations` history and a rules snapshot.
All supported versions load, and saving a loaded recording writes version 5. See
[Session Recording](SessionRecording.md) for the versioned format details.

Names must be nonblank and are case-sensitive. Invalid entries are skipped; a missing,
unreadable, malformed, or non-object catalog produces an empty catalog. The recording
parser accepts dimensions up to 256, but the current session-loading UI limits each
dimension to 2–9; use 2–9 for challenges intended for the game.

Press **C** to open the challenge picker. Selecting a challenge previews it without
changing the board. **Load** starts play from its initial arrangement, while **Moves**
opens its recorded sequence for inspection. A zero-move challenge has no steps to inspect.
Use **Tab** or **Shift+Tab** to move between the editor and enabled actions, and **Enter**
to activate the focused action.
Only one selector can be open at a time. Stop recording and finish any board motion or
grid setup before opening it; existing playback pauses while the selector is open.

The preview and game HUD show **Goal cost** as the first move cost at which the recorded
sequence reaches the solved board. `0` means the starting board is already solved.
If the recording does not establish a solution, the preview shows `?` and the HUD omits
the goal; this does not mean the puzzle is unsolvable.
The goal is a benchmark, not necessarily an optimal solution, and stays fixed during
manual moves. Reset, grid changes, scrambling, and committing an edited board clear it.
Playback separately shows its primitive position out of the total recorded moves, even
when the sequence does not solve the board.

## Session recording and playback

Press **R** to show or hide the translucent Session panel. When it fits, the layout
places it beside or below the board and reserves its space; if the window is too small,
the panel is deferred rather than drawn over the board. It returns automatically when
space permits. See [Board and Session layout](SlideScrambleLayout.md). Click the filename
field to edit it. Enter accepts and Escape restores the previous name. Ctrl+C or Ctrl+Insert copies, Ctrl+X cuts, and Ctrl+V or Shift+Insert pastes while
the field has focus. Paste accepts a single line. Game shortcuts are suppressed while editing. Click **Rec** to capture the current arrangement, play,
then click **Stop Rec**. The recording is available for inspection at its final position.
**Save** writes it to a file. **Load** opens the session selector. Its **Load** starts a
playable board and **Moves** opens the recording for inspection. **|<**, **<**, and **>**
reset, step backward, and step forward by recorded operation. **Play/Pause** advances
automatically; operations animate according to the animation preference. The playback
position is reported in primitive moves. During manual row or column play, the drag-start
cell remains highlighted through release or cancel. **Stop** leaves inspection and
preserves the session for resuming.

**Continue a recording from the current index:** Open a saved session or challenge
through **Moves**, then step to the position where you want to change the solution.
Continue is available only at a complete operation boundary. In the Session Controls
panel, click **Continue**. A centered confirmation popup shows how many primitive moves
to retain and discard. Click **Confirm** (or press Enter) to keep the completed-operation
prefix, crop the remaining suffix from the *working* recording, and immediately start
recording from the board now on screen. **Cancel** (or Esc) returns to inspection without
changing the recording. Use the board controls, then click **Stop Rec** and **Save**.
The new recording retains its original starting board and rule snapshot; new operations
are appended after the selected prefix. Its move-cost tally begins with the cost of that
prefix. The original file is not modified until you explicitly save, and Save under the
same name overwrites that file. Use a different filename to preserve both versions.

The Session panel reports completed operations and the primitive playback position.
The game HUD's **Move cost** is a separate score: a directly solve-allowed logical
operation costs one, while an operation solved through Slide fallback costs its number
of primitive moves. **Goal cost** is the first solved position in that scoring system;
the position counter still advances by the stored primitive moves.

Recording,
loading, and playback wait until the current drag, snap, or scramble finishes. Reset,
scramble, and grid changes are unavailable while recording or inspecting.

Use **Time Reversal** (**Ctrl+Shift+R**) to reverse a loaded session in play mode.
For example, record a sequence from the solved board, stop recording, then reverse it:
the reversed recording starts at the sequence's final board and returns to solved.
Save it if you want to keep the reversed challenge.

**To save a board for loading later**, click **Rec**, then **Stop Rec** without
moving any tiles. Enter a filename and click **Save**. The empty recording keeps
the exact starting layout. Open it through **Session Controls → Load**, then
choose **Load** in the picker. **Moves** is unavailable because there are zero steps.

Files are stored as `.json` in the `sessions` directory next to the executable. Names
cannot contain paths or reserved filename characters. Saving under an existing name
replaces that file. The session panel shows status and errors.
Loading validates the file before replacing the current board. Playback does not add
game moves or record itself.

New recordings use version 5 and store an ordered operation history, a rules snapshot,
and the exact primitive row/column moves used by each operation. JSON board coordinates
are one-based; version 1 used historical zero-based coordinates. Versions 1–4 remain
readable, and saving any imported recording writes version 5. See
[Session Recording](SessionRecording.md) for field-level compatibility and replay details.

```json
{"format":"SlideScramble","version":2,"width":2,"height":2,
 "initialCells":[[[1,1],[2,1]],[[1,2],[2,2]]],
 "moves":[{"axis":"Row","index":2,"dragStart":[1,2],"delta":1}]}
```

This is a legacy version-2 example, retained to illustrate the import format; current
recordings use version 5.

`Grid` owns the rotations; `SessionRecording` validates and serializes the starting
arrangement, rule snapshot, operations, and their move expansions;
`SessionRecordingController` manages recording and inspection.
`ICrystal`, `CrystalInteraction`, and `CrystalTextEditor` provide renderer-independent
input and editing models. The reusable `CrystalCommandMenu` implements
`ICrystalSkia` and uses `CrystalPopupHost` for modal input and focus.

The window binding exposes named key events. The filename entry accepts printable
ASCII through key events and Unicode through the clipboard. It scrolls horizontally
to keep the caret visible. SlideScramble tries font files in platform-specific order
for glyphs missing from the configured editor font.

## Scrambling

Classic **Scramble** performs legal row and column transformations. With a non-Classic
ruleset, it uses the selected scramble permissions and preserves the current board only
when a solution has been verified under the active solve rules; otherwise generation
starts from the solved board. The resulting challenge is reachable using the selected
solve permissions. The player score starts at zero when scrambling is complete.

### Generate Challenge

Open **Generate Challenge** from the Space menu and choose a **1–10×** multiplier
with the slider or **Left** and **Right**. The displayed operation count is the
multiplier times `2 × (columns + rows)`. Click **Generate** or press **Enter** to
start from the solved grid at the current dimensions. The scramble uses the active
scramble permissions; the app retains a replayable inverse only when it verifies a
solution under the active solve rules.

When scrambling ends, play from the generated layout with zero player move cost. The
goal is the first solved position in the verified inverse recording. Open **Session
Controls** to replay that solution or **Save** it under a filename of your choice.
Generation creates no file on its own.

## Audio

SlideScramble uses **CrystalOpenAL** for lightweight game audio.

Sound is deliberately restrained and serves primarily as interaction feedback rather than as a continuous soundtrack.

The application also exercises the managed CrystalOpenAL infrastructure, including `AudioEngine`, synthesized PCM effects, and the pointerless OpenAL bridge layer.

## CrystalCatalyst Showcase

SlideScramble was created both as a game and as a practical consumer of the CrystalCatalyst libraries.

It exercises several parts of the platform together:

- CrystalCatalyst window creation and input;
- CrystalSkia rendering;
- pointer-driven interaction;
- responsive layout;
- HUD controls;
- game-state management;
- CrystalOpenAL audio;
- managed/native bridge infrastructure.

It is intentionally a complete interactive program rather than an isolated API test.

## Design

The program keeps the puzzle model separate from presentation where practical.

The core concepts include:

```text
Tile
    remembers its home coordinate

Grid
    owns the current tile arrangement
    performs row and column transformations

GameState
    tracks Ready, Scrambling, InGame, and completion state

Window
    handles presentation, input, animation, HUD, and integration
```

This makes the grid mechanics independently understandable and testable while allowing the showcase application to remain visually rich.

## Why Wraparound?

Wraparound movement removes the special empty-cell state of a conventional sliding puzzle.

In **Classic** mode, every row and every column is always available.

This creates a different kind of reasoning problem.

Instead of asking:

> Which tile can move into the empty space?

the player asks:

> Which cyclic transformation improves the relationships among several tiles at once?

The resulting puzzle is spatial, but it also has an algebraic flavor: every move is a reversible permutation of the board.

## Reversibility

Every legal SlideScramble move has an immediate inverse, including Portable Lens operations.

Moving a row one position to the right can be undone by moving it one position to the left. The same is true for columns and for larger shifts.

This gives the game a useful property:

**the puzzle changes through reversible transformations rather than destructive state changes.**

That makes experimentation natural. A player can try a move, observe its effect, and reason backward when necessary.

## Difficulty Is More Than Size

Larger boards generally provide more relationships to manage, but board area is not the only source of difficulty.

Geometry matters.

For example:

```text
2 x 4
```

and

```text
4 x 2
```

contain the same number of tiles, yet emphasize different row and column structures.

Likewise, a long narrow grid may encourage very different strategies from a compact square grid.

Future experimentation may reveal useful categories of board geometry, move efficiency, or characteristic solving strategies.

## Development Status

SlideScramble is an active CrystalCatalyst showcase and experimental puzzle.

Current work has focused on:

- polished row and column dragging;
- wraparound animation;
- configurable grid dimensions;
- rules presets and separately configurable scramble, solve, and input permissions;
- logical Portable Lens operations and configurable operation animation;
- a complete in-window command menu, including JSON clipboard export;
- operation-aware recording, playback, reversal, and continuation;
- draft board editing and local challenge saves;
- rule-aware challenge generation and the bundled challenge catalog;
- responsive fitting of different board geometries;
- restrained game audio;
- CrystalOpenAL integration;
- automated tests around puzzle and audio infrastructure.

The game is intentionally being allowed to develop through play as well as implementation.

## Project Location

```text
Project/CrystalCatalystLibrary.net/SlideScramble
```

The accompanying source is intended to remain readable as a practical CrystalCatalyst application example.