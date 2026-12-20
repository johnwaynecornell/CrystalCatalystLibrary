# Maintenance — native overrides and managed warnings

Linux/X11 and Windows application/window implementations now declare inherited
methods explicitly with `override`. Managed null handling and selected demo
and test code have also been tidied. No intentional native ABI or callback
contract change is introduced.

After updating an independent checkout in a configured NewAge shell:

```bash
newage_build_coordinated.sh CrystalCatalystLibrary Debug
```

This refreshes native and managed CrystalCatalyst artifacts, whether or not
NewLib is present. Rebuild affected managed consumers afterward.

For a complete configured NewAge workspace, check that participating
repositories are on the intended branches, then run:

```bash
newage_refresh.sh &&
newage_all_build_coordinated.sh Debug
```

Substitute Release or Both for the lanes you consume. Keep staged artifacts
consistent with the checked-out revisions. The maintainer verified the
maintenance branches on Windows and Linux under Wayland.
