using CrystalCatalystLibrary.net;
using CrystalSkia.net;

namespace CrystalUIShowcase;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        Application.Init(args);
        using var window = new CrystalPanelWindow(services => new ShowcasePanel(services),
            "Crystal UI Showcase", 1120, 760);
        return window.Run();
    }
}
