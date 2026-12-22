# Composable Crystal parameter editors

Namespace `CrystalSkia.net`, assembly `CrystalSkia.net.dll`. The authoritative
`IParameter` / `Parameter<T>` contract remains in
`JWCEssentials.net.Binding` (`JWCEssentials.net.dll`). No inspector, image
library or application is required.

## Explicit construction

```csharp
using CrystalSkia.net;
using JWCEssentials.net.Binding;

var radius = new Parameter<int>("radius",
    new("Radius", "Filter radius", 2, "pixels", range: new(0, 16)));
var options = new CrystalParameterEditorOptions(renderer);
using var editor = new CrystalTextParameterEditor(radius, options, step: 1);

// The parent layout negotiates editor.Host.Layout.
// Bind as a nested presentation, not as a collection of leaf controls.
parent.Bind(editor.Host);
// ... later, before editor disposal:
parent.Unbind(editor.Host.Layout);
```

Standard offerings:

- `CrystalTextParameterEditor`: string and invariant-culture int, float,
  double drafts. Optional positive numeric step (integer steps must be integral)
  and optional float slider range. Nonfinite numeric drafts are rejected.
- `CrystalChoiceParameterEditor`: permitted values, Boolean or enumeration
  values, cycling through the declared order.
- `CrystalSliderParameterEditor`: standalone float projection with explicit
  interaction bounds. The underlying CrystalSlider can be configured (mode,
  orientation, colors) without altering the semantic range.
- `CrystalParameterEditorOptions`: renderer, text-control construction
  (including clipboard service wiring), button/slider styles and a formatting
  delegate. A custom numeric formatter should provide a parseable spelling.

Use ordinary Crystal layout participants to arrange any of these. Labels and
units outside the editor belong to the composer. A compound editor may supply
its own internal labels.

## Contract and lifecycle

`ICrystalParameterEditor` exposes a fixed borrowed Parameter, an owned
CrystalLayoutHost, presentation Enabled, ValidationError, ValidationChanged,
Synchronize, RevertDraft and Dispose. No base class is required.
`CrystalParameterEditor` is an optional shared implementation: derive,
construct and bind the presentation, then call Initialize; implement Present
and DisposePresentation. TryCommit validates the complete proposed value,
honors enabled/read-only and observes the result after assignment.

Host enablement withdraws presentation interaction; it does not alter semantic
writability. Standard read-only text remains selectable/copyable, choice/step
buttons are disabled, and read-only sliders are draw-only. An application
controls overall focus and native text routing through its containing host.
The editor owns its controls and subscriptions, not the parameter, the renderer,
or borrowed application services. Withdraw the host from the parent before
disposing it; dispose the parent first if tearing down the entire hierarchy.
All operations are on the owning UI thread.

A draft and a committed value are different:
- Valid edits immediately propose a value. A successful equal assignment need
  not generate a parameter notification. Accepted spelling may be retained
  (e.g. `3.00`); a normalized result is presented as the actual value.
- Invalid or incomplete drafts retain their spelling and report an error; they
  do not overwrite the parameter. ValidationChanged denotes a changed error,
  not every keystroke.
- A subsequent **observed committed change** replaces a stale draft in another
  editor, even when that editor has focus. Explicit Synchronize/RevertDraft
  also replace drafts, without writing, resetting, or invoking Parameter.Refresh.
  Refresh external storage separately via the parameter. If no observable
  change occurred, no notification is implied.
- The optional write policy (`CrystalParameterWritePolicy`) adds validation
  and an assignment delegate to standard editors. The editor still validates
  the parameter first. A coordinated policy must validate all members before
  mutation, handle its own reentrancy and not promise rollback of arbitrary
  external setters. Execution failures are surfaced as validation messages.

## Composer-owned offerings

```csharp
var editors = new CrystalParameterEditors(options);
editors.Register<float>(p => new CrystalTextParameterEditor(p, options, step: .1), "stepper");
editors.Register<float>(p => new CrystalSliderParameterEditor(p, 0, 1), "slider");

using var automatic = editors.Create(amplitude);
using var specialized = editors.Create(amplitude, "slider");
```

The catalog implements the narrow `ICrystalParameterEditorSource`. Pass this
interface to a compound editor or a construction method that needs other
presentations, or close over it in a registration delegate. A composer may
instead explicitly construct constituent controls/editors. There is no global
catalog, implicit recursive resolution, required layout or plugin loading.

Selection priority for an exact offering identifier (case-sensitive; null
is default):

1. Registered parameter instance (reference identity).
2. Registered exact `Parameter<T>` semantic type, no subtype search.
3. First matching `ICrystalParameterEditorProvider` in registration order
   (or predicate/create delegates).
4. For a null identifier only: permitted-value/enum/bool choice, then
   supported text/scalar editor.

Duplicate parameter-instance/name, type/name and same provider-instance/name
registrations throw. Distinct predicate providers can overlap; first wins.
Empty identifiers are rejected. Unsupported types or unavailable explicitly
named presentations throw NotSupportedException. No named-to-default fallback.
A provider must return a new editor for the same parameter; a mismatched
editor is disposed and rejected. A catalog owns registrations, not editors.
Separate catalogs can select different defaults and specializations.

An external assembly can implement the interface directly, or derive the
optional base, and supply its constructor via registration. The semantic type
does not need to appear in CrystalSkia.

## Immutable structured values and member projection

The Showcase's WaveSettings record is owned by the consumer. WaveEditor
reads the current record, and each control gesture proposes a new record:

```csharp
TryCommit(settings.Value with { Amplitude = proposedAmplitude });
```

The parameter validates the complete record and produces at most one notification
per changed assignment. The editor and preview observe committed values only.
No extra authoritative members exist. For simple graphical controls,
delegate-based getters/setters over the latest parent are enough. A future
member-parameter projection could let standard editors edit a member, but
must relay parent normalization/whole-value validation and defer observation
during a child-originated write (Parameter.Refresh is not reentrant).
Projection subscriptions must be owned and withdrawn. No general binding
projection is promoted here; NewLib_Crystal's ColorChannels is a concrete
specimen. Do not manufacture independently stored child parameters just to
reuse a control.

## See it in action

Run CrystalUIShowcase, select **Switch showcase page**. Edit one scalar through
explicit text, a named stepper, and a standalone named slider; enter an invalid
draft and then change a different editor. The wave specimen registers a custom
immutable record and uses a lightweight live committed-value plot. See
[Showcase README](../CrystalUIShowcase/README.md) for smoke verification.
