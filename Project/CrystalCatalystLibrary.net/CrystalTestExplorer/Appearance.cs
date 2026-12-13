using System.Drawing;
using CrystalSkia.net;
using SkiaSharp;

namespace CrystalTestExplorer;

internal static class Appearance
{
    internal static readonly SKColor Background = SKColor.Parse("#151D26");
    internal static readonly SKColor Surface = SKColor.Parse("#1D2833");
    internal static readonly SKColor Raised = SKColor.Parse("#273744");
    internal static readonly SKColor Foreground = SKColor.Parse("#E3EBF1");
    internal static readonly SKColor Secondary = SKColor.Parse("#A2B4C2");
    internal static readonly SKColor Border = SKColor.Parse("#3B4C59");
    internal static readonly SKColor Accent = SKColor.Parse("#58C8C1");
    internal static readonly SKColor Success = SKColor.Parse("#78C99B");
    internal static readonly SKColor Warning = SKColor.Parse("#E3B66B");
    internal static readonly SKColor Failure = SKColor.Parse("#E4868B");

    internal static string UiFamily => OperatingSystem.IsWindows() ? "Segoe UI" : "DejaVu Sans";

    internal static CrystalButtonStyle Button { get; } = new()
    {
        Background = Raised, HoverBackground = SKColor.Parse("#344C59"), PressedBackground = Surface,
        DisabledBackground = Surface, Border = Border, FocusBorder = Accent,
        Font = new() { Family = UiFamily, Foreground = Foreground, SuggestedFontSize = 14 },
        Padding = new SizeF(10, 5), CornerRadius = 5
    };

    internal static CrystalSplitterStyle Split { get; } = new()
    {
        Background = Background, Divider = Border, HoverDivider = Secondary, ActiveDivider = Accent,
        DividerExtent = 8
    };

    internal static CrystalListStyle List { get; } = new()
    {
        Background = Surface, Border = Border, Hover = Raised, Current = Accent,
        Chosen = SKColors.Transparent, Unfulfilled = Warning, Padding = new SizeF(4, 4)
    };

    internal static CrystalButtonStyle Primary { get; } = Button with
    {
        Background = SKColor.Parse("#285657"), HoverBackground = SKColor.Parse("#34716E")
    };

    internal static void DrawEmblem(SKCanvas canvas, float x, float y)
    {
        using var paint = new SKPaint { Color = Accent, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2 };
        using var path = new SKPath();
        path.MoveTo(x + 11, y); path.LineTo(x + 22, y + 10);
        path.LineTo(x + 11, y + 24); path.LineTo(x, y + 10); path.Close();
        path.MoveTo(x + 5, y + 11); path.LineTo(x + 10, y + 15); path.LineTo(x + 17, y + 7);
        canvas.DrawPath(path, paint);
    }

    internal static CrystalImage? CommandIcon(string title)
    {
        if (title is not ("Refresh" or "Run current" or "Run chosen" or "Run visible" or "Cancel")) return null;
        using var surface = SKSurface.Create(new SKImageInfo(14, 14));
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        using var paint = new SKPaint { Color = Foreground, IsAntialias = true, StrokeWidth = 1.4f };
        if (title == "Cancel") canvas.DrawRoundRect(SKRect.Create(3, 3, 8, 8), 1, 1, paint);
        else if (title == "Refresh")
        {
            paint.Style = SKPaintStyle.Stroke;
            canvas.DrawArc(SKRect.Create(2.5f, 2.5f, 9, 9), 35, 290, false, paint);
            canvas.DrawLine(11, 1.5f, 11, 5, paint);
            canvas.DrawLine(7.5f, 5, 11, 5, paint);
        }
        else
        {
            using var triangle = new SKPath();
            triangle.MoveTo(4, 2); triangle.LineTo(12, 7); triangle.LineTo(4, 12); triangle.Close();
            canvas.DrawPath(triangle, paint);
        }
        return new CrystalImage(surface.Snapshot(), ownsImage: true)
        {
            SizeRange = new(new SizeF(12, 12), new SizeF(14, 14))
        };
    }

    internal static Color ToColor(SKColor color) => Color.FromArgb(color.Alpha, color.Red, color.Green, color.Blue);
}
