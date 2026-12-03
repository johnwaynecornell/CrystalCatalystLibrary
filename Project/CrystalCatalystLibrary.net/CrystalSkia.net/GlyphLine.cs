using System.Globalization;
using SkiaSharp;

namespace CrystalSkia.net;

/// <summary>Positions and UTF-16 mappings for one unwrapped line of grapheme clusters.</summary>
public sealed class GlyphLine
{
    private readonly GlyphContext context;
    private readonly int revision;
    private readonly bool nativeSize;
    private readonly int[] offsets;
    private readonly float[] positions;

    private readonly GlyphInstance[] glyphs;

    public GlyphLine(string text, GlyphContext context)
        : this(Realize(text, context, true), context)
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
        new(Realize(text, context, false), context);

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

    private GlyphLine(GlyphInstance[] glyphs, GlyphContext context)
    {
        this.glyphs = glyphs;
        this.context = context;
        revision = context.Revision;
        nativeSize = context.RasterScale == 1;
        offsets = new int[glyphs.Length + 1];
        positions = new float[offsets.Length];
        var metrics = context.GetFontMetrics();
        Ascent = Math.Max(0, -metrics.Ascent);
        Descent = Math.Max(0, metrics.Descent);
        for (int i = 0; i < glyphs.Length; i++)
        {
            var glyph = glyphs[i];
            offsets[i + 1] = offsets[i] + glyph.Glyph.Length;
            var geometry = glyph.Metrics;
            positions[i + 1] = positions[i] + geometry.AdvanceX;
            if (geometry.Width > 0 && geometry.Height > 0)
            {
                Left = Math.Min(Left, positions[i] + geometry.BearingX);
                Right = Math.Max(Right, positions[i] + geometry.BearingX + geometry.Width);
            }
            Ascent = Math.Max(Ascent, geometry.Ascent);
            Descent = Math.Max(Descent, geometry.Descent);
        }
        Right = Math.Max(Right, Width);
        Glyphs = Array.AsReadOnly(glyphs);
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
                var metrics = glyph.Metrics;
                float next = advance + metrics.AdvanceX;
                if (glyph.Image != null)
                {
                    left = Math.Min(left, advance + metrics.BearingX);
                    right = Math.Max(right, advance + metrics.BearingX + metrics.Width);
                }
                if (end > start && Math.Max(next, right) - left > width)
                {
                    if (wordBreak > start) end = wordBreak;
                    break;
                }
                advance = next;
                end++;
                if (string.IsNullOrWhiteSpace(glyph.Glyph)) wordBreak = end;
            }

            yield return new GlyphLine(glyphs.AsSpan(start, end - start).ToArray(), context);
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
