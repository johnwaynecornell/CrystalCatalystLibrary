# CrystalSlider

Namespace `CrystalSkia.net`, assembly `CrystalSkia.net.dll`. A scalar control
with a finite, increasing, constructor-supplied interaction range. It uses
Crystal layout, focus, pointer capture and invalidation like other controls.

```csharp
float authoritative = 1.5f;
using var slider = new CrystalSlider(() => authoritative,
    v => authoritative = v, minimum: 0, maximum: 1,
    mode: CrystalSliderMode.Open);
slider.UserValueChanged += actual => Console.WriteLine(actual);
host.Bind(slider.Layout, slider.OnDraw, slider, slider);
// An external text editor can change authoritative to -0.3:
authoritative = -0.3f;
slider.Refresh();
```

Open mode reports the actual value and projects the thumb onto the range,
with an extended-state color when outside it. Bounded mode reports a clamped
presentation value. Neither mode changes an external property on refresh,
creation or mode changes. Both modes constrain user gestures to the range;
normalizing external setters are observed after assignment. Nonfinite external
values are projected safely (NaN to minimum), with extended indication in Open.

For standalone use, construct with a value instead of delegates. Value is then
assignable (finite only), clamped in Bounded mode and retained in Open.
Changing a standalone slider to Bounded clamps its own storage. For a bound
slider set the property instead, then Refresh. UserValueChanged reports only
an actual change following interaction, never a refresh or programmatic edit.
There's no polling; the consumer wires external notifications to Refresh.

Pointer dragging, arrow keys (1% of range), Home and End work on the projection.
CrystalSliderStyle customizes track, accent, extended and focus colors.
Dispose after unbinding from the host; it drops notification subscribers and
capture state. Use on the UI thread. See [CrystalUIShowcase](../CrystalUIShowcase/README.md)
for a live authoritative numeric field and mode switch.
