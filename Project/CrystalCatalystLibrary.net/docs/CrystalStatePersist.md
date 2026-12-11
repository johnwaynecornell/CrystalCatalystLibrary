# Crystal state persistence

`ICrystalStatePersist` is an optional capability in the core
`CrystalCatalystLibrary.net` assembly, alongside `ICrystalInvalidation`. It
depends on `System.Text.Json.Nodes` and works through an independent interface
check on an element.

```csharp
if (element is ICrystalStatePersist persistent)
{
    JsonObject snapshot = persistent.CaptureState();
    // The caller owns the snapshot and may serialize it or keep it in memory.
}
```

## Snapshot contract

`CaptureState` returns an independent object and leaves the element's
application and presentation state untouched. The caller can edit, store or
discard the snapshot independently. A snapshot remains usable after disposal of
the source element. Graphics resources and control ownership stay with their
existing owners.

`RestoreState` treats its input as borrowed for the call. It validates the
snapshot before applying it and leaves the JSON unchanged. Any deferred work
uses values or copies owned by the receiving element. A null root throws
`ArgumentNullException`. Malformed, incomplete, incompatible and unsupported
snapshots throw `ArgumentException` before changing state. A supported schema
can define optional fields and defaults. Where constraints have changed, a
control can reconcile valid values, such as clamping a scroll offset to the
new content extent.

Each implementation documents its own fields and any versioning. Consumers
can treat the payload as opaque. A caller that stores long-lived snapshots can
handle a rejected schema by continuing with the replacement's default state.
Use application-defined keys to route snapshots to the corresponding
presentations. Class identity, construction and configuration stay with the
application. Text and other application data can be supplied independently
before restoration.

Controls may defer geometry-dependent work until their viewport and content
geometry are available. They should document when newer explicit input
supersedes pending state. Relevant changes use `ICrystalInvalidation` where
available. A scroll or caret change ordinarily requires a redraw. Focus,
pointer capture, hover and active gestures remain under interaction control.

## Composing panel state

A panel can compose opaque snapshots and apply them to independently constructed
replacements. This example assumes the panel has already matched the two keys
to configured controls. Each control validates its own payload, so a panel
requiring all-or-nothing semantics owns that policy.

```csharp
var panelState = new JsonObject();
if (sourceEditor is ICrystalStatePersist source)
    panelState["source"] = source.CaptureState();
if (resultEditor is ICrystalStatePersist result)
    panelState["result"] = result.CaptureState();

// Supply current content and configuration before handing over presentation state.
if (replacementSource is ICrystalStatePersist newSource &&
    panelState["source"] is JsonObject sourceState)
    newSource.RestoreState(sourceState);
if (replacementResult is ICrystalStatePersist newResult &&
    panelState["result"] is JsonObject resultState)
    newResult.RestoreState(resultState);
```

See [CrystalTextEditor behavior](GlyphRealization.md#read-only-editors) for
the first implementation.
