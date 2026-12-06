using SkiaSharp;

namespace CrystalSkia.net;

/// <summary>
/// UI-thread cache for a stable font, fallback and paint policy. Font and typeface
/// providers return borrowed resources. This context owns the resulting images.
/// </summary>
public sealed class GlyphContext : IDisposable
{
    private readonly Func<SKFont> primaryFont;
    private readonly Func<string, SKTypeface?>? resolveTypeface;
    private readonly Dictionary<string, GlyphInstance> cache = new(StringComparer.Ordinal);
    private Action<string, SKPaint>? suggestPaint;
    private float rasterScale = 1;
    private bool disposed;
    private Func<long>? policy;
    private long policyRevision;
    private float fontScale = 1;
    private bool limitRaster;
    private IDisposable? ownedFont;
    internal int Revision { get; private set; }

    /// <param name="primaryFont">Supplies the font whose settings and line metrics are used.</param>
    /// <param name="resolveTypeface">Supplies an alternate face, or null to use the primary face.</param>
    public GlyphContext(Func<SKFont> primaryFont, Func<string, SKTypeface?>? resolveTypeface = null)
    {
        this.primaryFont = primaryFont ?? throw new ArgumentNullException(nameof(primaryFont));
        this.resolveTypeface = resolveTypeface;
    }

    /// <summary>Called on cache misses. Call Invalidate if captured state changes.</summary>
    public Action<string, SKPaint>? SuggestPaint
    {
        get => suggestPaint;
        set
        {
            if (suggestPaint == value) return;
            Invalidate();
            suggestPaint = value;
        }
    }

    /// <summary>Raster pixels per logical pixel. Changing it invalidates all borrowed images.</summary>
    public float RasterScale
    {
        get => rasterScale;
        set
        {
            if (!float.IsFinite(value) || value <= 0) throw new ArgumentOutOfRangeException(nameof(value));
            if (rasterScale == value) return;
            Invalidate();
            rasterScale = value;
        }
    }

    internal void OwnFont(IDisposable font) => ownedFont = font;

    internal void TrackPolicy(Func<long> source)
    {
        policy = source;
        policyRevision = source();
    }

    internal void Synchronize()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (policy is null) return;
        long current = policy();
        if (current == policyRevision) return;
        Invalidate();
        policyRevision = current;
    }

    internal float MaximumVisualScale()
    {
        float natural = primaryFont().Size;
        return float.IsFinite(natural) && natural > 0
            ? (float)Math.Min(float.MaxValue, 16384d / natural / rasterScale) : 0;
    }

    internal GlyphContext CreateScaled(float scale)
    {
        Synchronize();
        return new GlyphContext(primaryFont, resolveTypeface)
        {
            fontScale = scale,
            limitRaster = true,
            rasterScale = rasterScale,
            suggestPaint = suggestPaint
        };
    }

    internal SKFontMetrics GetFontMetrics()
    {
        Synchronize();
        var font = primaryFont();
        using var scaled = fontScale == 1 ? null : DeriveFont(font, font.Typeface);
        return (scaled ?? font).Metrics;
    }

    /// <summary>The returned instance and its image are valid until invalidation or disposal.</summary>
    public GlyphInstance Get(string glyph)
    {
        Synchronize();
        ArgumentException.ThrowIfNullOrEmpty(glyph);
        if (cache.TryGetValue(glyph, out var instance)) return instance;
        instance = Realize(glyph, rasterize: true);
        cache.Add(glyph, instance);
        return instance;
    }

    internal GlyphInstance Measure(string glyph) => Realize(glyph, rasterize: false);

    private GlyphInstance Realize(string glyph, bool rasterize)
    {
        if (glyph == "\t") return new GlyphInstance(glyph, null, default);
        var font = primaryFont();
        if (limitRaster && (double)font.Size * fontScale * rasterScale > 16384) throw new GlyphRasterLimitException();
        var face = resolveTypeface?.Invoke(glyph) ?? font.Typeface;
        using var alternate = fontScale == 1 && face == font.Typeface ? null : DeriveFont(font, face);
        using var paint = new SKPaint { Color = SKColors.Black, IsAntialias = true };
        suggestPaint?.Invoke(glyph, paint);
        return GlyphInstanceRenderer.Render(glyph, alternate ?? font, paint, rasterScale, rasterize, limitRaster);
    }

    private SKFont DeriveFont(SKFont font, SKTypeface face)
    {
        float size = font.Size * fontScale;
        if (limitRaster && (!float.IsFinite(size) || size * rasterScale > 16384)) throw new GlyphRasterLimitException();
        return new SKFont(face, size, font.ScaleX, font.SkewX)
        {
            Embolden = font.Embolden, Hinting = font.Hinting, Edging = font.Edging,
            Subpixel = font.Subpixel, LinearMetrics = font.LinearMetrics,
            EmbeddedBitmaps = font.EmbeddedBitmaps, ForceAutoHinting = font.ForceAutoHinting,
            BaselineSnap = font.BaselineSnap
        };
    }

    /// <summary>Releases all cached images. Discard borrowed realizations before using the new policy.</summary>
    public void Invalidate()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        foreach (var instance in cache.Values) instance.Image?.Dispose();
        cache.Clear();
        Revision++;
    }

    public void Dispose()
    {
        if (disposed) return;
        Invalidate();
        disposed = true;
        ownedFont?.Dispose();
    }
}
