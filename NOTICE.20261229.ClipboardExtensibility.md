# Clipboard extensibility and keyboard consistency

This coordinated change requires refreshing and rebuilding CrystalCatalyst's
**native and managed** outputs before building NewLib. NewLib now consumes the
consumer-owned clipboard descriptor. JWCEssentials needs no branch changes.

After synchronizing both repositories, use the standard NewAge coordinated
build and registered test commands (Debug and/or Release as appropriate).
See Project/CrystalCatalystLibrary.net/docs/CrystalClipboard.md for the API,
native registered-name convention and focused Wayland/Windows smoke.

No new native libraries, manifest entries or JSON schema versions.
