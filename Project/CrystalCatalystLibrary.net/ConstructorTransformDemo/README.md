# Constructor Transform Demo

A constructively authored panel with three directly bound multiline editors and
application-supplied transformation delegates. Launch `ConstructorTransformDemo`
after a managed NewAge build, or run the project with `dotnet run --project
Project/CrystalCatalystLibrary.net/ConstructorTransformDemo` from the configured
repository. The demo can be composed as an independent panel.

The panel obtains editor layouts through `CrystalPresentation.ForEditor`, binds
the actual editor, and supplies standard contextual actions through the host's
`ContextFallbackProvider`. Application delegates remain the authority for
transformation; editor shortcuts and menus share editing commands. Optional
clipboard availability discovery controls Paste; existing read/write callbacks
remain supported. Keyboard, wheel and text input follow the editor's own contracts.

Smoke: type or paste Unicode into Source, transform to Constructor and back into
Result, verify clipboard shortcuts and right-click / Menu / Shift+F10 in each pane,
then resize narrowly. Apply appearance changes in an embedding application and
verify focus and selection survive where the layout remains valid.

See [Crystal contextual actions](../docs/CrystalContextualActions.md).
