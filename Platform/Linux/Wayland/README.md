# Native Wayland clipboard publication probe

`test_wayland_data_control` opens a dedicated Wayland connection, binds version 1
of `ext_data_control_manager_v1` and the first advertised seat, and publishes
two binary representations with one source. Registry visibility and permission
to bind the protocol depend on the compositor. The executable waits up to two
minutes for a replacement selection and reports whether the source was cancelled.

Run on an isolated Wayland desktop or with a disposable clipboard selection.
Set `probe` to the path to the built executable and provide real sample images.

```sh
"$probe" sample.png sample.bmp &
publisher=$!
# Wait for the probe to print "Published" before running the following commands.
wl-paste --list-types
wl-paste --no-newline --type image/png | cmp sample.png -
wl-paste --no-newline --type image/bmp | cmp sample.bmp -
printf 'replacement' | wl-copy
wait "$publisher"
```

Use `wl-paste` with access to the same seat. The utilities are independent
consumers for this test. The probe itself loads `libwayland-client.so.0`
dynamically and requires an implementation exporting
`wl_proxy_marshal_flags` (Wayland 1.20 or newer).

The source owns the selection while its connection is alive. A display sync
confirms that the compositor processed the requests. Reading the data from a
separate process verifies that the selection is available to consumers. Survival
after disconnection depends on another process taking ownership. The probe
handles transfers on its own thread of execution with nonblocking writes and
a deadline. A production implementation needs independent transfer progress
and must keep provider callbacks on their expected application thread. A
persistent helper would need to own fully materialized payloads and the
Wayland connection after its producer exits.

## Build and provenance

The ordinary native build requires no Wayland headers, scanner, or linker
flags. For a standalone Linux build of the probe from the repository root:

```sh
c++ -std=c++17 -Wall -Wextra Test/test_wayland_data_control.cpp \
  Platform/DynamicLibrary.cpp Platform/Linux/Wayland/WaylandClientAPI.cpp \
  Platform/Linux/Wayland/DataControlConnection.cpp -ldl -o test_wayland_data_control
readelf -d test_wayland_data_control
```

`wayland-util.h` is from Wayland commit
`f2ecaa61a3a82944ae069de5413104ab7ba2109f`.
`ext-data-control-v1.xml` is from wayland-protocols commit
`309f384d8811c424cee01fd91612c0c1b176ae36`, under
`staging/ext-data-control`. The upstream files retain their copyright and
license notices. The core registry, seat and callback descriptors come from
the loaded library. Regenerate the extension interface metadata with Python
3.9 or newer from this directory:

```sh
python3 generate-data-control.py > DataControlProtocol.inc
```

The generator covers the signatures used by this version of the extension.
The marshalling calls use libwayland's existing client ABI. If the protocol
changes, review the generated signatures, opcode order and listener layout
against `wayland-scanner` output.

## Portable loader

`Platform/DynamicLibrary.h` defines the native move-only loader. Use an
absolute UTF-8 path for application libraries or a bare system library name
for platform facilities. Windows uses the default secure search directories
and adds the DLL's directory for an absolute path. Linux uses the dynamic
linker's configured search paths for bare names. A failed load preserves any
previous handle. `Error()` describes the latest load or lookup failure.
Resolved functions and data require a live handle.

Run `test_dynamic_library` with the absolute path to the test fixture shared
library. The target is available on Linux and Windows.
