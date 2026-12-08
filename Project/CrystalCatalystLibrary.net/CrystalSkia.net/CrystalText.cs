using CrystalCatalystLibrary.net;
using System.Drawing;
using System.Runtime.CompilerServices;
using CrystalLayout;
using SkiaSharp;

namespace CrystalSkia.net;

/// <summary>A single line of glyphs that participates in layout without receiving input.</summary>
public sealed class CrystalText : IDisposable, ICrystalInvalidation
{
    private readonly GlyphContext context;
    private readonly bool ownsContext;
    private readonly bool rendererBacked;
    private CrystalFontAppearance appearance = CrystalFontAppearance.Inherit;
    private readonly LayoutParticipant participant;
    private readonly ConditionalWeakTable<LayoutProposition, Presentation> presentations = new();
    private GlyphContext? scaledContext;
    private GlyphLine? line;
    private float arrangedScale;
    private int revision;
    private bool disposed;
    private string text = "";
    private CrystalSizeRange sizeRange = CrystalSizeRange.Adaptive;

    public CrystalText(string text, AnsiSkiaRenderer renderer, Action<string, SKPaint>? suggestPaint = null)
    {
        this.text = ValidateText(text);
        ArgumentNullException.ThrowIfNull(renderer);
        rendererBacked = ownsContext = true;
        context = renderer.CreateGlyphContext(() => appearance, suggestPaint);
        revision = context.Revision;
        participant = new LayoutParticipant(Suggest, Arrange);
    }

    public CrystalText(string text, SKFont font, Func<string, SKTypeface?>? fallback = null)
        : this(ValidateText(text), new GlyphContext(() => font, fallback), ownsContext: true)
    {
        ArgumentNullException.ThrowIfNull(font);
    }

    public CrystalText(string text, GlyphContext context, bool ownsContext = false)
    {
        this.text = ValidateText(text);
        this.context = context ?? throw new ArgumentNullException(nameof(context));
        this.ownsContext = ownsContext;
        revision = context.Revision;
        participant = new LayoutParticipant(Suggest, Arrange);
    }

    public ILayoutParticipant Layout => participant;
    public RectangleF Bounds { get; private set; }
    public event Action? LayoutChanged;

    // Text and glyph-policy changes currently require renegotiation.
    event Action? ICrystalInvalidation.RedrawRequested { add { } remove { } }

    public string Text
    {
        get => text;
        set
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            ValidateText(value);
            if (text == value) return;
            text = value;
            Invalidate();
        }
    }

    public CrystalSizeRange SizeRange
    {
        get => sizeRange;
        set
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (sizeRange == value) return;
            sizeRange = value;
            Invalidate();
        }
    }

    internal bool ApplyFontAppearance(CrystalFontAppearance value)
    {
        if (!rendererBacked || appearance == value) return false;
        ObjectDisposedException.ThrowIf(disposed, this);
        appearance = value;
        context.Synchronize();
        context.Invalidate();
        Synchronize();
        return true;
    }

    /// <summary>Adopts changes to a borrowed renderer or glyph policy before reusing a saved plan.</summary>
    public void RefreshGlyphPolicy() => Synchronize();

    internal void Synchronize()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        context.Synchronize();
        if (revision == context.Revision) return;
        revision = context.Revision;
        Invalidate();
    }

    /// <summary>Measures this text at its natural font size without allocating glyph images.</summary>
    public (float Width, float Height) MeasureNaturalSize()
    {
        Synchronize();
        return GlyphLine.MeasureSize(text, context);
    }

    private IEnumerable<LayoutProposition> Suggest(LayoutParticipant owner, (float Width, float Height) offer,
        LayoutOrientation orientation)
    {
        Synchronize();
        if (text.Length == 0 || offer.Width <= 0 || offer.Height <= 0) yield break;

        var measures = new Dictionary<float, SizeF?>();
        float limit = context.MaximumVisualScale();
        float reference = Math.Min(1, limit);
        SizeF? referenceSize = Measure(reference);
        for (int i = 0; i < 12 && referenceSize is null && reference > 0; i++)
            referenceSize = Measure(reference /= 2);
        if (referenceSize is not { Width: > 0, Height: > 0 } size) yield break;
        var (minRatio, maxRatio) = sizeRange.ScaleLimits(size, offer);
        float estimatedMin = minRatio * reference;
        float estimatedMax = maxRatio * reference;

        // Hinted advances and raster padding are not linear in font size. Verify
        // actual metrics, using the proportional limits only as starting estimates.
        float maximum = Boundary(0, Math.Min(limit, Math.Max(reference * 2, estimatedMax * 2)), UpperFit, wantLargest: true);
        float minimum = Boundary(0, maximum, LowerFit, wantLargest: false);
        var seen = new HashSet<SizeF>();
        (float Scale, string Label) natural = (1f, "Natural text");
        (float Scale, string Label) fitted = (maximum, "Fitted text");
        (float Scale, string Label) smallest = (minimum, "Minimum text");
        (float Scale, string Label) intermediate = (minimum + (maximum - minimum) / 2, "Intermediate text");
        // A styled suggested size establishes the measurement baseline. The fitted
        // candidate leads that stream regardless of whether the baseline fits.
        var options = appearance.SuggestedFontSize.HasValue
            ? new[] { fitted, intermediate, smallest, natural }
            : new[] { natural, fitted, smallest, intermediate };
        foreach (var (scale, label) in options)
        {
            if (scale <= 0 || Measure(scale) is not { } dimensions ||
                !sizeRange.Fits(dimensions, offer) || !seen.Add(dimensions)) continue;
            var plan = new LayoutProposition(owner, (dimensions.Width, dimensions.Height), label);
            presentations.Add(plan, new Presentation(scale, revision));
            yield return plan;
        }

        SizeF? Measure(float scale)
        {
            if (scale <= 0 || scale > limit) return null;
            if (measures.TryGetValue(scale, out var measured)) return measured;
            using var probe = context.CreateScaled(scale);
            try
            {
                var metrics = GlyphLine.Measure(text, probe);
                double pixels = 0;
                foreach (var glyph in metrics.Glyphs.DistinctBy(g => g.Glyph))
                    pixels += (double)glyph.Metrics.Width * glyph.Metrics.Height * probe.RasterScale * probe.RasterScale;
                measured = pixels > 8_388_608 ? null : new SizeF(metrics.Right - metrics.Left, metrics.Ascent + metrics.Descent);
            }
            catch (GlyphRasterLimitException)
            {
                measured = null;
            }
            measures.Add(scale, measured);
            return measured;
        }

        bool UpperFit(float scale) => Measure(scale) is { } dimensions &&
            dimensions.Width <= Math.Min(sizeRange.Maximum.Width, offer.Width) &&
            dimensions.Height <= Math.Min(sizeRange.Maximum.Height, offer.Height);

        bool LowerFit(float scale) => Measure(scale) is { } dimensions &&
            dimensions.Width >= sizeRange.Minimum.Width && dimensions.Height >= sizeRange.Minimum.Height;

        float Boundary(float low, float high, Func<float, bool> fits, bool wantLargest)
        {
            if (high <= 0 || (!wantLargest && !fits(high))) return 0;
            if (wantLargest && fits(high)) return high;
            if (!wantLargest && estimatedMin > 0 && estimatedMin <= high)
            {
                if (fits(estimatedMin)) high = estimatedMin;
                else low = estimatedMin;
            }

            for (int i = 0; i < 18; i++)
            {
                float mid = low + (high - low) / 2;
                if (fits(mid) == wantLargest) low = mid;
                else high = mid;
            }
            return wantLargest ? low : high;
        }
    }

    private void Arrange(LayoutProposition plan, (float X, float Y) origin)
    {
        Synchronize();
        if (!presentations.TryGetValue(plan, out var presentation) || presentation.Revision != revision)
            throw new InvalidOperationException("The text presentation has expired.");
        if (line is null || arrangedScale != presentation.Scale)
        {
            var replacement = presentation.Scale == 1 ? null : context.CreateScaled(presentation.Scale);
            try
            {
                line = new GlyphLine(text, replacement ?? context);
            }
            catch
            {
                replacement?.Dispose();
                throw;
            }
            scaledContext?.Dispose();
            scaledContext = replacement;
            arrangedScale = presentation.Scale;
        }
        Bounds = new RectangleF(origin.X, origin.Y, plan.Size.Width, plan.Size.Height);
    }

    public void Draw(SKCanvas canvas)
    {
        Synchronize();
        line?.Draw(canvas, Bounds.X - line.Left, Bounds.Y + line.Ascent);
    }

    private void Invalidate()
    {
        participant.Invalidate();
        Bounds = RectangleF.Empty;
        line = null;
        scaledContext?.Dispose();
        scaledContext = null;
        LayoutChanged?.Invoke();
    }

    private static string ValidateText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Any(char.IsControl)) throw new ArgumentException("CrystalText accepts a single line without control characters.", nameof(text));
        return text;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Invalidate();
        if (ownsContext) context.Dispose();
    }

    private sealed record Presentation(float Scale, int Revision);
}
