using System.Globalization;
using SkiaSharp;

namespace CrystalSkia.net;

/// <summary>Positions and UTF-16 mappings for one row of grapheme clusters.</summary>
public sealed class GlyphLine
{
    private readonly GlyphContext context;
    private readonly int revision;
    private readonly bool nativeSize;
    private readonly int[] offsets;
    private readonly float[] positions;
    private readonly double tabInterval;
    internal const int DefaultTabSize = 4;

    private readonly GlyphInstance[] glyphs;

    public GlyphLine(string text, GlyphContext context)
        : this(text, context, DefaultTabSize)
    {
    }

    /// <summary>Realizes a row whose tab stops are spaced by the given number of space advances.</summary>
    public GlyphLine(string text, GlyphContext context, int tabSize)
        : this(GetTabInterval(text, context, tabSize, true), Realize(text, context, true), context)
    {
    }

    /// <summary>Measures line bounds including bearings and descenders without rasterizing glyphs.</summary>
    public static (float Width, float Height) MeasureSize(string text, GlyphContext context)
    {
        context.Synchronize();
        var line = Measure(text, context);
        return (line.Right - line.Left, line.Ascent + line.Descent);
    }

    internal static GlyphLine Measure(string text, GlyphContext context) =>
        new(GetTabInterval(text, context, DefaultTabSize, false), Realize(text, context, false), context);

    private static GlyphInstance[] Realize(string text, GlyphContext context, bool rasterize)
    {
        var offsets = StringInfo.ParseCombiningCharacters(text).Append(text.Length).ToArray();
        var glyphs = new GlyphInstance[offsets.Length - 1];
        for (int i = 0; i < glyphs.Length; i++)
        {
            var glyph = text[offsets[i]..offsets[i + 1]];
            glyphs[i] = rasterize ? context.Get(glyph) : context.Measure(glyph);
        }
        return glyphs;
    }

    private static double GetTabInterval(string text, GlyphContext context, int tabSize, bool rasterize)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tabSize);
        if (!text.Contains('\t')) return 0;
        float space = (rasterize ? context.Get(" ") : context.Measure(" ")).Metrics.AdvanceX;
        if (!float.IsFinite(space) || space <= 0) space = 1;
        return (double)space * tabSize;
    }

    private GlyphLine(double tabInterval, GlyphInstance[] glyphs, GlyphContext context)
    {
        this.tabInterval = tabInterval;
        this.glyphs = glyphs;
        this.context = context;
        revision = context.Revision;
        nativeSize = context.RasterScale == 1;
        offsets = new int[glyphs.Length + 1];
        positions = new float[offsets.Length];
        var metrics = context.GetFontMetrics();
        Ascent = Math.Max(0, -metrics.Ascent);
        Descent = Math.Max(0, metrics.Descent);
        float left = 0, right = 0;
        for (int i = 0; i < glyphs.Length; i++)
        {
            var glyph = glyphs[i];
            offsets[i + 1] = offsets[i] + glyph.Glyph.Length;
            var geometry = glyph.Metrics;
            positions[i + 1] = NextPosition(glyph, positions[i]);
            IncludeInk(geometry, positions[i], ref left, ref right);
            Ascent = Math.Max(Ascent, geometry.Ascent);
            Descent = Math.Max(Descent, geometry.Descent);
        }
        Left = left;
        Right = Math.Max(right, Width);
        Glyphs = Array.AsReadOnly(glyphs);
    }

    private float NextPosition(GlyphInstance glyph, float x)
    {
        if (glyph.Glyph != "\t") return x + glyph.Metrics.AdvanceX;

        double stop = x / tabInterval;
        // Treat a position within one float step of a stop as already on it.
        double nearest = Math.Round(stop);
        double tolerance = Math.Min((double)MathF.BitIncrement(x) - x, tabInterval / 1024);
        if (Math.Abs(x - nearest * tabInterval) <= tolerance) stop = nearest;
        return (float)Math.Min(float.MaxValue, (Math.Floor(stop) + 1) * tabInterval);
    }

    private static void IncludeInk(CrystalCatalystLibrary.net.GlyphMetrics metrics, float x,
        ref float left, ref float right)
    {
        if (metrics.Width <= 0 || metrics.Height <= 0) return;
        left = Math.Min(left, x + metrics.BearingX);
        right = Math.Max(right, x + metrics.BearingX + metrics.Width);
    }

    internal IEnumerable<GlyphLine> Wrap(float width)
    {
        if (Right - Left <= width || glyphs.Length <= 1)
        {
            yield return this;
            yield break;
        }

        for (int start = 0; start < glyphs.Length;)
        {
            float advance = 0, left = 0, right = 0;
            int end = start;
            int wordBreak = start;
            while (end < glyphs.Length)
            {
                var glyph = glyphs[end];
                float next = NextPosition(glyph, advance);
                IncludeInk(glyph.Metrics, advance, ref left, ref right);
                if (end > start && Math.Max(next, right) - left > width)
                {
                    if (wordBreak > start) end = wordBreak;
                    break;
                }
                advance = next;
                end++;
                if (string.IsNullOrWhiteSpace(glyph.Glyph)) wordBreak = end;
            }

            yield return new GlyphLine(tabInterval, glyphs.AsSpan(start, end - start).ToArray(), context);
            start = end;
        }
    }

    /// <summary>Borrowed realizations, valid until the context is invalidated or disposed.</summary>
    public IReadOnlyList<GlyphInstance> Glyphs { get; }
    public float Width => positions[^1];
    public float Left { get; }
    public float Right { get; }
    public float Ascent { get; }
    public float Descent { get; }
    public int SourceLength => offsets[^1];
    public float GetCaretX(int index) => positions[index];
    public int GetSourceOffset(int index) => offsets[index];

    /// <summary>Returns the first insertion index at or after a UTF-16 source offset.</summary>
    public int GetInsertionIndex(int sourceOffset)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sourceOffset);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(sourceOffset, SourceLength);
        int index = Array.BinarySearch(offsets, sourceOffset);
        return index >= 0 ? index : ~index;
    }

    /// <summary>Finds the nearest insertion. Ties, including coincident positions, go right.</summary>
    public int HitTest(float x)
    {
        int low = 0;
        int high = Glyphs.Count;
        while (low < high)
        {
            int middle = low + (high - low) / 2;
            float midpoint = positions[middle] + (positions[middle + 1] - positions[middle]) / 2;
            if (x < midpoint) high = middle;
            else low = middle + 1;
        }
        return low;
    }

    public void Draw(SKCanvas canvas, float x, float baseline)
    {
        context.Synchronize();
        if (revision != context.Revision)
            throw new InvalidOperationException("Rebuild the line after its glyph context changes.");
        for (int i = 0; i < Glyphs.Count; i++)
        {
            var glyph = Glyphs[i];
            if (glyph.Image is not { } image) continue;
            var metrics = glyph.Metrics;
            float left = x + positions[i] + metrics.BearingX;
            float top = baseline + metrics.BearingY;
            if (nativeSize)
                canvas.DrawImage(image, left, top);
            else
                canvas.DrawImage(image, new SKRect(left, top, left + metrics.Width, top + metrics.Height));
        }
    }
}
