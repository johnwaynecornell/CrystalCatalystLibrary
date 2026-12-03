using System.Drawing;
using CrystalLayout;
using SkiaSharp;

namespace CrystalSkia.net;

/// <summary>A layout participant that draws a proportionally scaled Skia image.</summary>
public sealed class CrystalImage : IDisposable
{
    private readonly LayoutParticipant participant;
    private readonly bool ownsImage;
    private SKImage image;
    private float preferredScale = 1;
    private CrystalSizeRange sizeRange = CrystalSizeRange.Adaptive;
    private bool disposed;

    public CrystalImage(SKImage image, bool ownsImage = false)
    {
        this.image = image ?? throw new ArgumentNullException(nameof(image));
        this.ownsImage = ownsImage;
        participant = new LayoutParticipant(Suggest, Arrange);
    }

    public ILayoutParticipant Layout => participant;
    public RectangleF Bounds { get; private set; }
    internal event Action? Changed;

    public SKImage Image
    {
        get => image;
        set
        {
            ThrowIfDisposed();
            ArgumentNullException.ThrowIfNull(value);
            if (ReferenceEquals(image, value)) return;
            if (ownsImage) image.Dispose();
            image = value;
            Invalidate();
        }
    }

    /// <summary>Preferred multiplier of native image dimensions.</summary>
    public float PreferredScale
    {
        get => preferredScale;
        set
        {
            ThrowIfDisposed();
            if (!float.IsFinite(value) || value <= 0) throw new ArgumentOutOfRangeException(nameof(value));
            if (preferredScale == value) return;
            preferredScale = value;
            Invalidate();
        }
    }

    public CrystalSizeRange SizeRange
    {
        get => sizeRange;
        set
        {
            ThrowIfDisposed();
            if (sizeRange == value) return;
            sizeRange = value;
            Invalidate();
        }
    }

    private IEnumerable<LayoutProposition> Suggest(LayoutParticipant owner, (float Width, float Height) offer,
        LayoutOrientation orientation)
    {
        ThrowIfDisposed();
        var natural = new SizeF(image.Width, image.Height);
        var (min, max) = sizeRange.ScaleLimits(natural, offer);
        min = Math.Max(min, float.Epsilon);
        if (!(max >= min)) yield break;
        var seen = new HashSet<SizeF>();
        foreach (var (scale, label) in new[] { (preferredScale, "Preferred image"), (1f, "Natural image"),
                     (max, "Fitted image"), (min, "Minimum image"), (min + (max - min) / 2, "Intermediate image") })
        {
            if (scale < min || scale > max) continue;
            var size = new SizeF(natural.Width * scale, natural.Height * scale);
            if (!sizeRange.Fits(size, offer) && scale == max && max > min)
            {
                float smaller = float.BitDecrement(max);
                if (smaller < min) continue;
                size = new SizeF(natural.Width * smaller, natural.Height * smaller);
            }
            if (size.Width > 0 && size.Height > 0 && sizeRange.Fits(size, offer) && seen.Add(size))
                yield return new LayoutProposition(owner, (size.Width, size.Height), label);
        }
    }

    private void Arrange(LayoutProposition plan, (float X, float Y) origin)
    {
        ThrowIfDisposed();
        Bounds = new RectangleF(origin.X, origin.Y, plan.Size.Width, plan.Size.Height);
    }

    public void Draw(SKCanvas canvas)
    {
        ThrowIfDisposed();
        if (Bounds.Width > 0 && Bounds.Height > 0)
            canvas.DrawImage(image, new SKRect(Bounds.Left, Bounds.Top, Bounds.Right, Bounds.Bottom),
                new SKSamplingOptions(SKFilterMode.Linear));
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(disposed, this);

    private void Invalidate()
    {
        Bounds = RectangleF.Empty;
        participant.Invalidate();
        Changed?.Invoke();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (ownsImage) image.Dispose();
        Invalidate();
    }
}
