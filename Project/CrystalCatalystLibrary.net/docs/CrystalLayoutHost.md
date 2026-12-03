# CrystalLayoutHost

A host packages one layout participant with optional Skia drawing and a local
CrystalInteraction router. A parent arranges `host.Layout` and can register the
host as one input target. Layout remains independent of drawing and input.

## Bind and arrange

```csharp
var row = new LayoutGroup(new StripLayout(8), [new(caption.Layout), new(button.Layout)]);
using var host = new CrystalLayoutHost(row)
{
    Padding = new SizeF(8, 6),
    Background = new SKColor(22, 34, 50)
};
host.Bind(caption);
host.Bind(button);
var plan = host.Layout.Suggest((240, 80)).First();
new LayoutPlacement(plan, (24, 32)).Arrange();
windowInput.Add(host);
```

Bindings associate a participant identity with a drawing delegate, an input
target, or both. There are convenience overloads for CrystalText, CrystalImage,
CrystalButton, another host, and an ICrystalSkia control with a separate layout
adapter. Participants without a binding still arrange through their layout plan.
The accepted tree is visited in slot order. A binding handles its entire subtree
at that point, so a bound nested host draws and routes its own descendants. A
bound participant can occur only once in an accepted host plan, and an input
target can be bound once per host. Later slots draw on top and are hit-tested
first. A custom participant with child slots remains responsible for arranging
those slots according to its own layout contract.

The owner of a binding retains responsibility for disposal. Unbind or detach
borrowed controls before disposal. Unbinding, removing an active target from the
next plan, and disposing the host clear the associated router state. The host
maintains no subscriptions to child layout events. Remove the host from its
parent router before disposal.

The accepted host proposition contains the exact child proposition and padding
offset. Its outer bounds are in parent-surface coordinates; all content bounds
are local to the host. Arranging the same plan at another origin reuses the
local arrangement. Changing the ICrystal bounds to the same accepted dimensions
relocates the host. A different size clears the current placement. Offer the new
available size through `Layout.Suggest` and arrange the chosen plan.

## Frames and layout invalidation

Hosts are transparent by default. Background, border, radius, thickness,
and clipping can be set independently. A custom `DrawFrame` replaces the default
frame and receives the canvas in parent-surface coordinates. The host restores
canvas state before translating and drawing local content. Clipping defaults to
the host's local rectangular bounds, and input hit testing remains confined to
the host even if drawing extends beyond it.

Padding affects geometry and expires the host's old propositions. For an
application-owned policy change, invalidate the relevant delegate-backed participant
or call `host.InvalidateLayout()`. The host checks the retained proposition tree's
revisions. This detects invalidation through nested host and group boundaries,
including unbound layout participants. Group arrangement checks the tree before
committing siblings. As elsewhere in CrystalLayout, a custom participant must
explicitly invalidate mutable sizing inputs. Font policy changes discovered lazily
by an element remain subject to that element's existing invalidation behavior.
After changes, negotiate a new plan and refresh the parent router.

## Nested input and focus

A host passes its incoming local pointer coordinates directly to its internal
router. Each router subtracts one target origin. Captured motion and release
continue outside the host until release or cancellation. A hover exit clears
the remembered position, and refreshing the parent router updates stationary
hover through the nested hosts. Hiding or disabling the host clears its internal
focus and capture. `RefreshInteraction()` reconciles internal changes, such as a
child becoming disabled. After a new placement or eligibility change, refresh
the parent router as well.

On focus entry, the host restores its previous eligible child when available,
otherwise it selects the first eligible binding. Losing focus clears the active
child focus and capture. Use `MoveFocus(backwards)` for Tab or Shift+Tab. Nested
hosts traverse their children first and return false at their boundary. The
parent can then continue among siblings. Use `wrap: true` at the root only if the
window wants cycling. The window continues to own native key mapping, clipboard
access, and the choice of which gestures trigger traversal.

## ConstructorTransformDemo

Run `dotnet run --project ConstructorTransformDemo` from the managed solution
directory with the native CrystalCatalyst library installed. Type or paste into
Source, then use the two transform buttons. The default public demo copies the
text through each stage. Real conversions can be passed as the panel's
`toConstructor` and `fromConstructor` delegates.

The panel owns its labels, editor adapters, clipboard target checks, and status.
Its nested toolbar uses FlowLayout; a small local strategy reserves the toolbar,
heading, and footer heights and divides the remaining area into three editor
columns. It offers an application-specific `Appearance` record for panel,
heading, button, and editor colors. Editor and frame colors update in place.
Changing the glyph foreground refreshes realization and requires a new layout
offer. The panel accepts clipboard read and write delegates borrowed from its
owner. The editor adapter interprets wheel button events at the hit editor and
forwards ordinary editing, including committed Unicode text, through the editor.

The outer window owns the native callbacks, frame buffer, clipboard service,
and root layout offer. It registers only the root host. A **Relocate panel**
button sits outside the panel's input and layout scope and reuses the accepted
root plan to move it horizontally. Tab and Shift+Tab cross the outer, panel,
and toolbar focus boundaries. Resize the window to watch the toolbar wrap.
