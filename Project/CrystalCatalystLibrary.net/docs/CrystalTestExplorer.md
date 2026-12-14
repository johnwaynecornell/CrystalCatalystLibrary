# Developing Crystal Test Explorer

[Crystal Test Explorer](../CrystalTestExplorer/README.md) is an official workspace application. Its test contract comes from [NewAge testing](https://github.com/johnwaynecornell/JWCEssentials/blob/main/docs/NewAge-Testing.md).

## Integration and model

`Workspace` resolves the configured workspace and supplies a working directory and Bash arguments. The static Git Bash/POSIX Bash entry sets `NewAge` to the working directory and forwards positional arguments to `bin/newage_test_invoke.sh`. The runner configures the requested lane itself. This keeps the context wrapper's human-readable banner outside JSON stdout.

Refresh calls `coordinated all <configuration> --list --json`. Execution groups a snapshot of eligible identities by repository and runner and passes repeated `--select` arguments. The composite key uses repository, dispatcher runner and the backend's stable ID. Direct report version validation, duplicate-ID checks and independent diagnostics keep malformed responses from creating results. The model handles eligibility, text search, retained current and chosen identities, execution snapshots and results independently of presentation acquisition.

`NewAgeCommand` supplies a redirected stdin handle and closes the write end at launch so the dispatcher receives EOF even when Explorer has no console. It drains stdout and stderr concurrently. Stdout goes to a report file, and stderr is appended to a bounded buffer. Worker tasks publish completed dispatches to a queue. The panel consumes those on idle, so all inventory, layout and appearance changes run on the application thread. The displayed transcript is throttled to ten updates per second during active streaming. Selection and result decoration keep layout changes separate from output updates.

Cancellation uses managed process-tree termination and checks that the dispatcher exited within a bounded wait. A failing termination is reported. Process-tree termination has a race with independently detached or reparented descendants. A cooperative NewAge cancellation acknowledgement, explicit managed build phase and structured per-stage progress would improve reporting across platforms. The first release consumes the existing dispatch contract.

## Public Crystal composition

`CrystalPanelWindow` hosts the application panel. An adaptive `CrystalToolBar` holds commands, while drawable layout participants handle the identity and status regions. The primary horizontal `CrystalSplitter` holds a `CrystalList` and a vertical inspector/output split. Clipboard bindings come from `CrystalPanelServices`. The output and inspector are read-only `CrystalTextEditor` instances. The application translates printable native key callbacks only for its two editable fields because the panel currently has no composed-text callback. Paste supports text outside the native printable-key range. Standalone editor wheel input uses the same scrolling path as editor presentations borrowed by a list.

Each registered test has a stable application row and a fixed-height logical layout declaration. `CrystalListItem.CreateSelectable` delegates eligibility to the current descriptor and creates a nested `CrystalLayoutHost` only when the row is acquired. The host covers the inspection region. Its circle button calls `list.ToggleChoose(row.Item)` and paints the fill from the selection policy. Ordinary row inspection reaches the host and establishes current without choosing. The list observes the policy at the collection level. Row controls are released on withdrawal and can be reacquired against the same model state.

`Appearance` owns the palette, toolbar styles, command icons, window emblem, splitter style and list style. Chosen circles, current outlines, focus frames and textual status use distinct visual cues. Drawing and interaction use public Crystal contracts throughout.

The root host and splitters borrow their panes. Disposal withdraws the host bindings before disposing the child controls. Row release disposes the nested host and button. The panel cancels active work on exit. Worker tasks own process and stream handles and have no graphical callbacks. Versioned local settings use `ICrystalStatePersist` snapshots for the two splitter ratios.

## Build and verify

From a configured workspace, use the CrystalCatalystLibrary managed build or build its solution. The app stages a `CrystalTestExplorer` launcher with the existing NewAge forwarding script. The registered `managed:CrystalTestExplorer.Tests` suite covers report parsing, identity and filtering, state reconciliation, snapshot grouping, argument boundaries, invalid startup, bounded output and interruption using controlled commands. Subprocess fixtures that require POSIX Bash run on Unix. The tests do not depend on a developer's personal workspace.

For a graphical smoke, confirm native and managed discovery, click a test label and its circle independently, hide the choice by filtering, run it, inspect the report and resize the splitters. For cancellation verification, use a controlled long-running registered test and check its process after both Cancel and application shutdown. Compare status against the saved raw report. X11 is the graphical path exercised during this change. Verify Git Bash path discovery, clipboard, fonts, resizing and cancellation on a Windows VM and verify the same application flow on a Wayland desktop before platform-specific release.
