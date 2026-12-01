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

    internal SKFontMetrics GetFontMetrics()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        return primaryFont().Metrics;
    }

    /// <summary>The returned instance and its image are valid until invalidation or disposal.</summary>
    public GlyphInstance Get(string glyph)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentException.ThrowIfNullOrEmpty(glyph);
        if (cache.TryGetValue(glyph, out var instance)) return instance;

        var font = primaryFont();
        var face = resolveTypeface?.Invoke(glyph);
        using var alternate = face == null || face == font.Typeface ? null :
            new SKFont(face, font.Size, font.ScaleX, font.SkewX)
            {
                Embolden = font.Embolden, Hinting = font.Hinting, Edging = font.Edging,
                Subpixel = font.Subpixel, LinearMetrics = font.LinearMetrics,
                EmbeddedBitmaps = font.EmbeddedBitmaps, ForceAutoHinting = font.ForceAutoHinting,
                BaselineSnap = font.BaselineSnap
            };
        using var paint = new SKPaint { Color = SKColors.Black, IsAntialias = true };
        suggestPaint?.Invoke(glyph, paint);
        instance = GlyphInstanceRenderer.Render(glyph, alternate ?? font, paint, rasterScale);
        cache.Add(glyph, instance);
        return instance;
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
    }
}
