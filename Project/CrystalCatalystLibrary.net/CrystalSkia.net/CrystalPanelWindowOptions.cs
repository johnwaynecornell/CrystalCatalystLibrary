using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using SkiaSharp;

namespace CrystalSkia.net;

public readonly record struct CrystalPanelKey(KeyCode Key, bool Shift, bool Control, bool OtherModifiers);

public sealed class CrystalPanelWindowOptions
{
    /// <summary>Quiet period before applying a native resize. Zero applies every resize immediately.</summary>
    public TimeSpan ResizeDebounce { get; init; } = OperatingSystem.IsLinux() ? TimeSpan.FromMilliseconds(100) : TimeSpan.Zero;

    /// <summary>Maximum deferral during a burst. Zero allows the quiet period to keep restarting.</summary>
    public TimeSpan ResizeDebounceTimeout { get; init; } = TimeSpan.FromMilliseconds(250);

    public LayoutMargins Margins { get; init; }
    public SKColor Background { get; init; } = new(13, 21, 33);
    /// <summary>Present a borrowed RGBA8 frame synchronously. Return false for CPU presentation.</summary>
    public Func<CrystalWindow, SKBitmap, bool>? PresentOverride { get; init; }

    /// <summary>Release presentation resources during close, before the native window is destroyed.</summary>
    public Action? ReleasePresenter { get; init; }
    public Func<IReadOnlyList<LayoutProposition>, LayoutProposition?>? SelectProposition { get; init; }
    public Func<LayoutProposition, RectangleF, PointF>? PlaceRoot { get; init; }
    public Func<CrystalPanelKey, bool>? HandleCommand { get; init; }
    public Action<SKCanvas, Size>? BeforeDraw { get; init; }
    public Action<SKCanvas, Size>? AfterDraw { get; init; }

    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(ResizeDebounce, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(ResizeDebounceTimeout, TimeSpan.Zero);
        var m = Margins;
        if (!Valid(m.Left) || !Valid(m.Top) || !Valid(m.Right) || !Valid(m.Bottom))
            throw new ArgumentOutOfRangeException(nameof(Margins));

        static bool Valid(float value) => float.IsFinite(value) && value >= 0;
    }
}
