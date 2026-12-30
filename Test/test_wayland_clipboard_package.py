"""Exercise the packaged native Wayland backend in a disposable compositor session."""

import argparse
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
import time


def require(condition, message):
    if not condition:
        raise RuntimeError(message)


def owner_pids(helper):
    owners = set()
    for process in Path("/proc").iterdir():
        if process.name.isdecimal():
            try:
                if (process / "exe").readlink() == helper:
                    owners.add(int(process.name))
            except (FileNotFoundError, PermissionError, ProcessLookupError):
                pass
    return owners


def wait_for_exit(helper, owner):
    deadline = time.monotonic() + 5
    while owner in owner_pids(helper):
        require(time.monotonic() < deadline, f"clipboard owner {owner} survived replacement")
        time.sleep(0.05)


def check_linkage(path, env):
    dynamic = subprocess.check_output(["readelf", "-d", path], env=env, text=True, timeout=10)
    linkage = subprocess.check_output(["ldd", path], env=env, text=True, timeout=10)
    require(not re.search(r"libwayland[^\s\]]*\.so", dynamic + linkage),
            f"{path.name} has a mandatory Wayland dependency:\n{dynamic}\n{linkage}")
    require("=> not found" not in linkage, f"{path.name} has unresolved dependencies:\n{linkage}")
    return linkage


def exercise(build):
    with tempfile.TemporaryDirectory(prefix="crystal-clipboard-") as root:
        scratch = Path(root)
        package = scratch / "Crystal package with spaces"
        elsewhere = scratch / "unrelated working directory"
        utilities = scratch / "utility stubs"
        for directory in (package, elsewhere, utilities):
            directory.mkdir()
        library = package / "libCrystalCatalystLibrary.so"
        helper = package / "crystal-clipboard"
        test = package / "test_data_interchange"
        for source, destination in ((build / library.name, library),
                                    (build / helper.name, helper),
                                    (build / "Test" / test.name, test)):
            shutil.copy2(source, destination)

        env = os.environ.copy()
        env.pop("CRYSTAL_DISABLE_NATIVE_WAYLAND_CLIPBOARD", None)
        env["LC_ALL"] = "C"
        search = [str(package), str(build)]
        if env.get("LD_LIBRARY_PATH"):
            search.append(env["LD_LIBRARY_PATH"])
        env["LD_LIBRARY_PATH"] = ":".join(search)
        check_linkage(library, env)
        check_linkage(helper, env)
        linkage = subprocess.check_output(["ldd", test], env=env, text=True, timeout=10)
        require(f"{library.name} => {library} (" in linkage,
                f"test does not resolve the packaged library:\n{linkage}")
        print("[PASS] Packaged library and helper have no mandatory Wayland dependency")

        marker = scratch / "utility-invoked"
        env["CRYSTAL_TEST_UTILITY_MARKER"] = str(marker)
        for name in ("wl-copy", "wl-paste"):
            stub = utilities / name
            stub.write_text('#!/bin/sh\nprintf "%s\\n" "${0##*/}" >> "$CRYSTAL_TEST_UTILITY_MARKER"\nexit 1\n')
            stub.chmod(0o755)
        env["PATH"] = str(utilities)

        def run(operation, success=True):
            result = subprocess.run([test, operation], cwd=elsewhere, env=env, text=True,
                                    stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=30)
            require((result.returncode == 0) == success,
                    f"{operation} returned {result.returncode}:\n{result.stdout}")
            return result.stdout

        try:
            run("--wayland-native-produce")
            owners = owner_pids(helper)
            require(len(owners) == 1, f"expected one owner after producer exit, saw {owners}")
            owner = next(iter(owners))
            run("--wayland-native-consume")
            require(not marker.exists(), "native operations invoked an external clipboard utility")
            print("[PASS] All eight formats (including custom JSON, binary and empty) survived producer process exit from a path with spaces")
            run("--wayland-native-produce")
            wait_for_exit(helper, owner)
            owners = owner_pids(helper)
            require(len(owners) == 1, f"expected one replacement owner, saw {owners}")
            run("--wayland-native-clear")
            wait_for_exit(helper, next(iter(owners)))
            require(not marker.exists(), "native replacement or clear invoked an external utility")
            print("[PASS] Replaced and cleared owners exited")

            helper.unlink()
            output = run("--wayland-native-produce", success=False)
            require(f"no executable crystal-clipboard beside {library}" in output,
                    f"missing helper did not name the packaged library:\n{output}")
            require(marker.exists() and marker.read_text().splitlines() == ["wl-copy"],
                    f"expected one compatibility copy attempt:\n{output}")
            require("native Wayland publication did not succeed" in output, output)
            print("[PASS] Missing helper triggered the compatibility route and native test failure")
        finally:
            run("--wayland-native-clear")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("build", type=Path, help="native CMake build directory")
    args = parser.parse_args()
    require(os.environ.get("WAYLAND_DISPLAY") and os.environ.get("DISPLAY"),
            "an isolated Wayland session with XWayland is required")
    exercise(args.build.resolve())


if __name__ == "__main__":
    main()
