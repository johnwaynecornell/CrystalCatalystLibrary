using CrystalCatalystLibrary.net;
using CrystalLayout;
using CrystalSkia.net;

namespace CrystalToolBarDemo;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        Application.Init(args);
        using var window = new CrystalPanelWindow(_ => new ToolBarDemoPanel(),
            "Crystal Toolbar", 810, 430, new CrystalPanelWindowOptions
            {
                Margins = new(16, 16, 16, 16),
                SelectProposition = plans => plans.FirstOrDefault(plan => plan.Orientation == LayoutOrientation.Vertical)
            });
        return window.Run();
    }
}
