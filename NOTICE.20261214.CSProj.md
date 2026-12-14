# Coordinated review • CSProj manifests

Use branch `feature/csproj-manifests` in all three repositories.
Build JWCEssentials first, then CrystalCatalystLibrary, then NewLib.
Older staging scripts ignore offerings. Rebuild providers with the updated
scripts before staged discovery. Existing project dependencies are unchanged.
Keep these branches together during testing and remove this notice at release.

Use the JWCEssentials revision that publishes JWCEssentials.net,
AnsiEffectSniffer and FluentCommandLine (a5e30983 or later). Rebuild
its managed projects before staged application. CrystalOpenGL no longer
adds AnsiEffectSniffer and CrystalSkia uses Svg.Skia without adding the
older SkiaSharp.Svg package. Existing consumer XML is left in place.
If your app directly uses either former dependency, keep it explicitly.
