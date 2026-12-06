using CrystalCatalystLibrary.net;
using CrystalSkia.net;

namespace CrystalCursorDemo;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        Application.Init(args);
        using var window = new CrystalPanelWindow(_ => new CursorDemoPanel(),
            "Crystal Cursor Demo", 740, 380, new CrystalPanelWindowOptions { Margins = new(18, 18, 18, 18) });
        return window.Run();
    }
}
