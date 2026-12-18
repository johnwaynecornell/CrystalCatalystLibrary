# Panel window close negotiation

This change requires **matching native and managed CrystalCatalyst builds**.
An older native library does not recognize `on_close_requested`; the managed
window host fails explicitly rather than silently bypassing document protection.

In NewAge, with the intended dependency and feature branches checked out:

```bash
newage_build_native.sh JWCEssentials Debug
newage_build_managed.sh JWCEssentials Debug
newage_build_native.sh CrystalCatalystLibrary Debug
newage_build_managed.sh CrystalCatalystLibrary Debug
newage_build_managed.sh NewLib Debug
```

Rebuild NewLib consumers after updating CrystalCatalyst. For this coordinated
review, use NewLib `feature/crystal-image-lab-operations` with CrystalCatalyst
`feature/panel-close-negotiation`. Merge CrystalCatalyst first only after
approval and verification on both native platforms.

See [Panel close negotiation](Project/CrystalCatalystLibrary.net/docs/PanelCloseNegotiation.md).
