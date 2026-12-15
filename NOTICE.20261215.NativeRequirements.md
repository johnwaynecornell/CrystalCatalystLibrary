# Crystal native requirements

**Rebuild the managed tools before querying updated manifests.** Older
readers reject the `native` field anywhere in the selected catalog, even
when you request an unrelated offering. Existing consumer projects and
manifests need no migration.

In a configured NewAge workspace with current native builds, first check
that participating repositories are on their intended branches tracking
the updated main branches. From the workspace context, run the following
for Debug. Substitute Release if appropriate.

```bash
newage_refresh.sh &&
newage_all_build_managed.sh Debug
```

Refresh updates the current branches. The managed build runs in dependency
order, starting with JWCEssentials before its consumers. This update alone
requires no native rebuild.

Try `newage_csproj check CrystalOptics` to verify capture and windowing
libraries. For Wayland clipboard use, verify that the optional executable
`crystal-clipboard` is beside `libCrystalCatalystLibrary.so`. CrystalOpenAL
uses package assets and declares no NewAge-staged native files.

See the [application packaging walkthrough](https://github.com/johnwaynecornell/JWCEssentials/blob/main/docs/CSProj-Manifests.md#plan-a-package-from-a-build-directory)
to compare build outputs, declared requirements and available staged files.
