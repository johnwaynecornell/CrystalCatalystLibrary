# Semantic JSON clipboard — December 29, 2026

The coordinated semantic JSON branches in JWCEssentials, CrystalCatalystLibrary
and NewLib add typed JSON to the existing clipboard bindings. See
[CrystalClipboard](Project/CrystalCatalystLibrary.net/docs/CrystalClipboard.md).
Windows **requires a native rebuild** for the new format registrations;
Wayland uses the existing MIME representation support. Plain JSON text remains
available. After approved merges synchronize all three repositories and rebuild
JWCEssentials, CrystalCatalystLibrary (native and managed), then NewLib managed.
No manifest or dependency changes.
