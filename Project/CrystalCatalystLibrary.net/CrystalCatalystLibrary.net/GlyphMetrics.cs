namespace CrystalCatalystLibrary.net;

/// <summary>
/// Geometry in logical canvas pixels. AdvanceX is pen movement. Bearings locate the image's
/// top left relative to the pen and baseline, with positive Y downward. Width and Height
/// describe the image rectangle (including raster padding), independent of advance.
/// Ascent and Descent are nonnegative distances above and below the baseline.
/// </summary>
public readonly record struct GlyphMetrics(
    float AdvanceX, float BearingX, float BearingY, float Width, float Height, float Ascent, float Descent);
