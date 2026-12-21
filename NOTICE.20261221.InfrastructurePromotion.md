# Infrastructure promotion — coordinated managed update

The three repositories JWCEssentials, CrystalCatalystLibrary and NewLib
participate in `feature/crystal-infrastructure-promotion`. During review use
matching feature branches; after merge use their updated main branches.
Build in dependency order: JWCEssentials, CrystalCatalystLibrary, NewLib.
Parameter types now come from JWCEssentials.net.Binding (same namespace,
new assembly); CrystalTabs, CrystalSlider and CrystalLockGlyph are public
in CrystalSkia.net. CrystalImageLab no longer defines these locally.
Rebuild managed consumers; mixing old staged assemblies and new sources may
fail compilation. There are no new native ABI or CSProj manifest requirements.
Current compatible native builds may be reused.

After the coordinated merge, in a configured NewAge workspace:

```bash
newage_refresh.sh &&
newage_all_build_managed.sh Debug
```

For review, first select and update the matching branches rather than
refreshing onto main. Substitute the appropriate lane. On a partial workspace,
build just the participating repositories you consume in the same order.
See the destination documentation for ownership and notification contracts.
