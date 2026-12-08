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
a Wayland desktop. The native Wayland group requires a compositor that
exposes `ext_data_control_manager_v1`, plus a reachable XWayland display
for window creation. The native build places `crystal-clipboard` beside
the library. X11 atom tests run whenever a reachable X11 display is
available.

```sh
cmake --build "$BUILD" --target test_data_interchange crystal-clipboard
"$BUILD/Test/test_data_interchange" --wayland-native
```

The native group requires native clipboard routing. It tests independent
PNG and BMP publication, simultaneous formats after producer teardown,
and a 2 MiB replacement transfer. It checks native publication separately
from native paste and requires no clipboard utilities. If the test reports a
missing owner, the diagnostic names the loaded library path. Use
`ldd "$BUILD/Test/test_data_interchange"` to check whether the test is picking
up a copy of the library from another build or staging directory. The build
stages the executable `crystal-clipboard` beside the shared library in the
same NewAge `lib` lane. Package both together and preserve the helper's
execute permission.

Running without a flag prints usage and exits with status 2.
Use `--help` to show usage with status 0. Pass `--auto` to choose the X11
group or the Wayland utility fallback group according to the test session. `--wayland` explicitly
exercises the utility fallback by setting
`CRYSTAL_DISABLE_NATIVE_WAYLAND_CLIPBOARD=1` in the test process. With an explicit group, a missing prerequisite or route mismatch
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
smoke runs can use the native backend or the utility fallback.
See the [ClipFlow smoke guide](../Project/ClipFlowPack/ClipFlow.Smoke/README.md).

## Native Wayland data-control probe

See [the publication probe](../Platform/Linux/Wayland/README.md) for the
independent PNG and BMP retrieval test on a compositor exposing
`ext_data_control_manager_v1`. The existing utility fallback tests continue
to exercise single-representation publication.

## Packaged Wayland lifecycle

Run this from the repository root in a disposable Wayland session with
XWayland and `ext_data_control_manager_v1`. The script requires Python 3,
`readelf`, and `ldd`. It replaces and clears the session clipboard.

```sh
cmake --build "$BUILD" --target test_data_interchange crystal-clipboard
python3 Test/test_wayland_clipboard_package.py "$BUILD"
```

The script copies the library, owner, and test into a temporary directory
whose path contains spaces. It verifies that the test resolves the copied
library, checks linkage for both packaged binaries, and runs the producer
and consumer from a separate working directory. The consumer reads PNG,
BMP via an offered alias, plain text, HTML, and file URIs after the
producer process exits. The script tracks the owner processes by their
packaged executable path and verifies exit after replacement and clear.
It then removes only the temporary helper and checks the missing-helper
diagnostic and the compatibility copy attempt with a local stub.
