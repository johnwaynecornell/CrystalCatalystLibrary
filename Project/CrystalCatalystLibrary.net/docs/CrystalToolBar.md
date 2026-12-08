# CrystalToolBar

A toolbar owns a `CrystalLayoutHost` and uses a layout strategy to compose ordered, borrowed elements. Its `Layout` is the same participant as `Host.Layout`. Include it in the parent layout and bind the host for drawing and localized input.

```csharp
using var commands = new CrystalToolBar(new FlowLayout(6, 6))
{
    Style = CrystalButtonStyle.Default with { CornerRadius = 9 }
};
commands.Add(openButton, useSharedStyle: true);
commands.Add(saveButton, useSharedStyle: true);
commands.AddSpace(8);
commands.Add(runButton);

var group = new LayoutGroup(new StripLayout(), [new(commands.Layout)]);
using var parent = new CrystalLayoutHost(group);
parent.Bind(commands.Host);
```

Add buttons, passive text and images, or a nested host directly. To keep commands together, put them in a second toolbar and add its host to the outer toolbar. Custom controls can supply their layout participant, drawing callback, and optional input target. The caller manages notifications from custom bindings.

`Strategy` can be replaced while retaining the controls and application state. Offer a horizontal or vertical orientation through the parent layout or the usual `Layout.Suggest` argument. `FlowLayout` offers wrapped arrangements under constraint and `StripLayout` offers linear arrangements. Use the host's padding, background, border, clipping and frame delegate for the outer appearance. Button styling is opt-in and updates enrolled buttons when `Style` changes. Add independently styled buttons without enrollment.

`Insert`, `Remove`, and `Clear` change membership. Use the participant as the removal key. Disposal and removal detach bindings without disposing the elements. Dispose your parent binding before disposing the child toolbar, and dispose borrowed elements after detaching them. The toolbar's host provides `LayoutChanged` for renegotiation and `RedrawRequested` for repaint. Typed host bindings forward these signals. `CrystalPanelWindow` observes the panel's root host.

For state-dependent buttons, keep the selected state in your application. An activation handler and other application actions can use the same refresh method to replace an icon or repaint a custom frame. See [Crystal control extensibility](CrystalControlExtensibility.md).
