# Coordinated review • CSProj manifests

Use branch `feature/csproj-manifests` in all three repositories.
Build JWCEssentials first, then CrystalCatalystLibrary, then NewLib.
Older staging scripts ignore offerings. Rebuild providers with the updated
scripts before staged discovery. Existing project dependencies are unchanged.
Keep these branches together during testing and remove this notice at release.
