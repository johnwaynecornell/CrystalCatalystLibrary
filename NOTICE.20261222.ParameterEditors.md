# Composable Crystal parameter editors — coordinated managed update

CrystalCatalystLibrary and NewLib have matching
`feature/crystal-parameter-editors` branches for review. JWCEssentials main
already provides the described parameter contracts and does not participate
in the feature branches. Build in order: JWCEssentials (if not current),
CrystalCatalystLibrary, NewLib. Current native builds remain compatible.
CrystalSkia.net exports the editor contract and offerings; NewLib_Crystal
exports the RGBA editor, channels and named-color palette. CrystalImageLab
no longer defines local versions. No new native requirements or manifest
cycles. Rebuild managed consumers against the newly staged assemblies.

During review select the matching branches before building. After merge:

```bash
newage_refresh.sh &&
newage_all_build_managed.sh Debug
```

Use your configured lane. Partial workspaces need rebuild only their consumed
repositories in dependency order. No new application CSProj manifest is needed.
