# Crystal invalidation

`ICrystalInvalidation` lives in `CrystalCatalystLibrary.net` alongside the
independent interaction and cursor contracts. It has two events.

| Event | Work requested |
| --- | --- |
| `LayoutChanged` | Renegotiate the layout and repaint. Invalidate any affected saved propositions before raising this event. |
| `RedrawRequested` | Repaint using the current geometry. |

The consumer schedules the work. A layout notification already includes a
repaint request. Cursor and input eligibility remain part of Crystal interaction.
Button, image, text, layout host, and panel expose the contract. Current text
and glyph-policy edits use the layout event. A toolbar exposes its host's events.

## Binding an application element

A passive element can supply its layout, drawing method, and notification
source independently. For example, a badge that implements
`ICrystalInvalidation` can register like this.

```csharp
parent.Bind(badge.Layout, badge.Draw, target: null, invalidationSource: badge);
```

The badge raises `RedrawRequested` after changing its color. After changing its
size, it invalidates its layout participant and raises `LayoutChanged`. For an
interactive element, the host automatically observes the target when it implements
the interface. An explicit source lets the caller choose who supplies notifications
when drawing and interaction come from different objects. Bindings borrow the
source and unsubscribe on unbind or disposal.
