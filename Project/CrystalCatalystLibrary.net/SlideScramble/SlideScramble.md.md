# SlideScramble — Documentation Index

SlideScramble is a wraparound sliding puzzle and an experimental playground for local permutations, symbolic operations, and puzzle-solving strategies.

This index organizes the project's documentation, game analyses, and emerging ideas.

## Getting Started

- [SlideScramble README](SlideScramble.README.md) — Project introduction, gameplay, and getting started.
- [Operation Rules](OperationRules.md) — Operation permissions, game presets, and rules governing scrambling and solving.

## Operations and Visualization

- [Portable Lens](PortableLens.md) — The 2×2 symbolic lens, its geometry, and local Shuffle and Swap operations.
- [Shuffle Logic](ShuffleLogic.md) — The mathematical and operational foundations of Shuffle.
- [Shuffle Logic Addendum](ShuffleLogicAddendum.md) — All eight directed drags, illustrated with their inverses.
- [Operation Animation](OperationAnimation.md) — Visualization of logical operations, primitive moves, and playback.
- [Notifications](Notifications.md) — Message placement, footer lifetime, and audio settings.

## Recording and Replay

- [Session Recording](SessionRecording.md) — The versioned recording format, operation history, playback, and reversal.

## Layout and Architecture

- [SlideScramble Board and Session Layout](SlideScrambleLayout.md) — Responsive sizing and placement of the board and Session panel.

## Puzzle Experiments and Analysis

- [ShuffleLogic — Game 1](ShuffleLogic_Game1.md) — A recorded exploration of ShuffleLogic gameplay.
- [Lens Parity Analysis](lens_parity_article/LensParityAnalysis.md) — Parity-based reasoning for solving puzzles with local lens operations.
- [TwoWideSlide — Eight-Operation AI Shortcut](TwoWideSlide%20-%208%20operation%20AI%20shortcut%20AI%20Analysis.md) — AI analysis of a 28-operation human solution and an eight-operation alternative.
- [The Traveling Transposition](The%20Traveling%20Transposition.md) — How to work out the knot with two rows.
- [The Three-Row ColumnSwap Spoiler](The%20Three-Row%20ColumnSwap%20Spoiler.md) -A 4×4 challenge with only ColumnSwap enabled. Three tiles in row 3 form a cycle, while the rest of the board is solved. Since every ColumnSwap affects two rows, the player must learn to use the neighboring rows as temporary working space and cancel their disturbances. An elegant example of controlled permutation through the Portable Lens.
---

## Documentation Notes

The articles serve different purposes: some explain implemented behavior, others examine mathematical properties, and others preserve experimental ideas.

Human-authored solutions and AI-generated analyses should retain clear attribution. Mathematical claims should distinguish observed behavior, computational verification, and general proofs.

The index is maintained as the documentation collection grows.