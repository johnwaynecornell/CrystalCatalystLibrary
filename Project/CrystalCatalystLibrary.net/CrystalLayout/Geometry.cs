global using LayoutPoint = (float X, float Y);
global using LayoutSize = (float Width, float Height);

namespace CrystalLayout;

internal static class Geometry
{
    internal static void ValidateSize(LayoutSize size, string parameter)
    {
        if (!Dimension(size.Width) || !Dimension(size.Height))
            throw new ArgumentOutOfRangeException(parameter, "Dimensions must be finite and nonnegative.");
    }

    internal static void ValidatePoint(LayoutPoint point, string parameter)
    {
        if (!float.IsFinite(point.X) || !float.IsFinite(point.Y))
            throw new ArgumentOutOfRangeException(parameter, "Coordinates must be finite.");
    }

    internal static void ValidateOrientation(LayoutOrientation orientation)
    {
        if (!Enum.IsDefined(orientation)) throw new ArgumentOutOfRangeException(nameof(orientation));
    }

    internal static bool Fits(LayoutSize size, LayoutSize available) =>
        size.Width <= available.Width && size.Height <= available.Height;

    internal static bool Dimension(float value) => float.IsFinite(value) && value >= 0;
}
