using System.Diagnostics;
using JWCEssentials.net.Binding;
using SkiaSharp;

namespace CrystalSkia.net;

/// <summary>An accessor-only image binding. Each read returns an independently owned image.</summary>
[DebuggerDisplay("Clipboard image binding")]
public sealed class CrystalImageClipboardBinding : BoundVar<SKImage?>
{
    public CrystalImageClipboardBinding(Func<SKImage?> read, Action<SKImage?> write) : base(read, write)
    {
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(write);
    }

    // BoundVar.Value stores the last value. Keep native image references out of that storage.
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    public override SKImage? Value
    {
        get => Getter?.Invoke();
        set => (Setter ?? throw new InvalidOperationException("The image clipboard is read-only."))(value);
    }
}
