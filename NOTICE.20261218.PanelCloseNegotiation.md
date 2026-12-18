# Panel window close negotiation — coordinated rebuild required

The native CrystalWindow callback contract has been extended with
`on_close_requested`, enabling panels to decline or defer a close request.
Existing panels retain their default close behavior without source changes.

**All CrystalCatalyst users should rebuild both native and managed components,
even in workspaces that do not contain NewLib.** An older native library does
not recognize the new callback; the updated managed window host fails
explicitly rather than silently bypassing close negotiation.

After updating your checkout, in a configured NewAge shell run:

```bash
newage_build_coordinated.sh CrystalCatalystLibrary Debug
```

Use `Release` or `Both` instead if those are the build lanes you consume.
Keep native and managed artifacts from the same revision and lane together
when staging or distributing applications. Rebuild affected downstream
consumers against the updated libraries.

For CrystalImageLab users, rebuild NewLib after CrystalCatalyst:

```bash
newage_build_managed.sh NewLib Debug
```

NewLib is not required to use or rebuild CrystalCatalyst itself.

This change has been built, tested and interactively smoke-tested by the
maintainer on Windows and Linux under Wayland (X11 backend).

See [Panel close negotiation](Project/CrystalCatalystLibrary.net/docs/PanelCloseNegotiation.md).
