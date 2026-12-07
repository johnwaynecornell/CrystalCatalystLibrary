# Native clipboard tests

Build `test_data_interchange` and `test_clipboard_persistence` with the
native CMake build. The examples below use `BUILD` for the build directory
that contains `Test/test_data_interchange`.

```sh
cmake --build "$BUILD" --target test_data_interchange test_clipboard_persistence
"$BUILD/Test/test_data_interchange" --common
"$BUILD/Test/test_clipboard_persistence"
```

`--common` runs format enumeration, binary payload, BMP/DIB conversion,
and available file URI tests without opening a display. On Linux,
`test_clipboard_persistence` uses test doubles for `wl-copy` and
`wl-paste` to cover routing, file URI conversion, missing utilities,
and command failures. The Windows build of that target exercises real
clipboard file persistence and replaces the current selection.

## Linux integration

The clipboard integration fixtures use hidden X11 windows, including on
a Wayland desktop. They consult the production selector. A hidden window
in a session with a configured `WAYLAND_DISPLAY` uses `wl-copy` and
`wl-paste`. A visible XWayland window can use the X11 clipboard bridge
for interactive copy and paste. X11 atom tests run whenever a reachable
X11 display is available, even when the clipboard fixtures use Wayland.

Running without a flag automatically chooses the applicable group.
`--x11` and `--wayland` check that production selects the requested
route. With an explicit group, a missing prerequisite or route mismatch
returns a failure status. The output labels skipped groups separately.

Integration runs replace the active clipboard. Prefer a disposable
display or test session. Run X11 in a fresh Xvfb instance with no
clipboard manager so the fixtures can test both the absence of a manager
and ownership transfer to their own simulated manager.

```sh
env -u WAYLAND_DISPLAY xvfb-run -a "$BUILD/Test/test_data_interchange" --x11
```

X11 covers simultaneous PNG and BMP offers, BMP atom aliases, file
targets, and `SAVE_TARGETS` with and without a manager. The tests skip
manager-dependent fixtures if an existing manager owns the selection.

For Wayland, use a test compositor session with a reachable XWayland
`DISPLAY`, working `wl-copy` and `wl-paste`, and GNU `timeout` on
`PATH`.

```sh
"$BUILD/Test/test_data_interchange" --wayland
```

The Wayland group tests PNG and BMP independently, PNG priority when both
are offered, BMP MIME aliases, and persistence after the Crystal
producer window and application are destroyed. Its fixture clears the
test selection on completion or a reported test failure. The `wl-copy` backend currently publishes
one MIME representation per write. This is a Crystal clipboard backend
policy. Wayland itself supports offers with multiple MIME types.

## ClipFlow

Run these from the repository root with the matching native library
available to the managed projects.

```sh
dotnet test Project/ClipFlowPack/ClipFlow.Tests/ClipFlow.Tests.csproj
dotnet run --project Project/ClipFlowPack/ClipFlow.Smoke/ClipFlow.Smoke.csproj
```

Use an isolated clipboard for the smoke suite. Real X11 smoke runs
require a clipboard manager for cross-process persistence. Real Wayland
smoke runs require the clipboard utilities in the compositor session.
See the [ClipFlow smoke guide](../Project/ClipFlowPack/ClipFlow.Smoke/README.md).

## Native Wayland data-control probe

See [the publication probe](../Platform/Linux/Wayland/README.md) for the
independent PNG and BMP retrieval test on a compositor exposing
`ext_data_control_manager_v1`. The existing utility fallback tests continue
to exercise single-representation publication.
