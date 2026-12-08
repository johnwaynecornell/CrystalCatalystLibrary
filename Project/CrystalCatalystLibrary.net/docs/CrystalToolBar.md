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

Add buttons, passive text and images, or a nested host directly. To keep commands together, put them in a second toolbar and add its host to the outer toolbar. Custom controls can supply their layout participant, drawing callback, and optional input target. An input target implementing [ICrystalInvalidation](CrystalInvalidation.md) participates automatically. For a passive element, use the overload that supplies an explicit invalidation source.

`Strategy` can be replaced while retaining the controls and application state. Offer a horizontal or vertical orientation through the parent layout or the usual `Layout.Suggest` argument. `FlowLayout` offers wrapped arrangements under constraint and `StripLayout` offers linear arrangements. Use the host's padding, background, border, clipping and frame delegate for the outer appearance. Button styling is opt-in and updates enrolled buttons when `Style` changes. Add independently styled buttons without enrollment.

`Insert`, `Remove`, and `Clear` change membership. Use the participant as the removal key. Disposal and removal detach bindings without disposing the elements. Dispose your parent binding before disposing the child toolbar, and dispose borrowed elements after detaching them. The toolbar's host provides `LayoutChanged` for renegotiation and `RedrawRequested` for repaint. Host bindings forward these signals. `CrystalPanelWindow` observes the panel's root host.

For state-dependent buttons, keep the selected state in your application. An activation handler and other application actions can use the same refresh method to replace an icon or repaint a custom frame. See [Crystal control extensibility](CrystalControlExtensibility.md).

## State-dependent command

```csharp
using var icon = new CrystalImage(playImage);
using var playback = new CrystalButton(image: icon);
void RefreshPlayback() => icon.Image = player.IsPlaying ? pauseImage : playImage;
void TogglePlayback(CrystalButton _) => player.Toggle();

playback.Activated += TogglePlayback;
player.PlaybackChanged += RefreshPlayback;
RefreshPlayback();
commands.Add(playback);

// When detaching:
commands.Remove(playback.Layout);
player.PlaybackChanged -= RefreshPlayback;
playback.Activated -= TogglePlayback;
```

The player owns playback state and raises `PlaybackChanged` for any state
change. Keep both borrowed images alive while a button can use them. Use
equal-size icons to swap them while retaining the committed placement.

## Transparent circular selector

Supply a frame callback to an ordinary button. This example draws only a circle,
leaving the corners transparent. Keep the rectangle as the hit region and use
the same application refresh path for pointer, keyboard, and external changes.

```csharp
selector.DrawFrame = (canvas, button) =>
{
    var box = button.Bounds;
    float x = box.Left + box.Width / 2, y = box.Top + box.Height / 2;
    float radius = Math.Max(0, Math.Min(box.Width, box.Height) / 2 - 2);
    if (radius == 0) return;

    using var ink = new SKPaint { IsAntialias = true };
    ink.Color = !button.Enabled ? SKColors.Gray : button.IsPressed ? SKColors.Navy
        : button.IsHovered ? SKColors.Teal : selected ? SKColors.RoyalBlue : SKColors.DarkSlateGray;
    canvas.DrawCircle(x, y, radius, ink);
    if (button.Enabled && button.IsFocused)
    {
        ink.Color = SKColors.White;
        ink.Style = SKPaintStyle.Stroke;
        ink.StrokeWidth = 2;
        canvas.DrawCircle(x, y, radius, ink);
    }
};

void SetSelected(bool value)
{
    selected = value;
    selector.RequestRedraw();
}
selector.Activated += _ => SetSelected(!selected);
```

A standalone window can wire the host's `LayoutChanged` to its layout-and-paint
scheduler and `RedrawRequested` to its repaint scheduler. It can use
`Host.RefreshInteraction()` after changing which controls accept input. The
panel window supplies its own frame scheduler and reconciles pointer state.

See the [toolbar demo](../CrystalToolBarDemo/README.md) for nested commands,
style changes, and a simulated test-selection panel.
