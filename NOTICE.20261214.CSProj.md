# Crystal .NET reference offerings

Refresh NewAge scripts and build JWCEssentials before rebuilding
CrystalCatalystLibrary. Named includes use the JWCEssentials.net,
AnsiEffectSniffer and FluentCommandLine offerings. Build NewLib last
if it is in your workspace.

Run `newage_csproj list --source --repo CrystalCatalystLibrary` to see
the [seven offerings](README.md#configure-a-net-10-consumer). Preview
with `newage_csproj apply MyApp.csproj CrystalSkia CrystalOpenGL --dry-run`.

CrystalOpenGL alone does not add AnsiEffectSniffer. CrystalSkia uses
Svg.Skia. Keep any additional packages or assemblies used directly by
your application. Applying an offering never removes unused references.
