using CrystalCatalystLibrary.net;
using CrystalSkia.net;

namespace CrystalUIShowcase;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        Application.Init(args);
        ShowcasePanel? panel = null;
        using var window = new CrystalPanelWindow(services => panel = new ShowcasePanel(services),
            "Crystal UI Showcase", 1120, 760, new CrystalPanelWindowOptions
            {
                HandleCommand = key => panel?.Handle(key) == true
            });
        return window.Run();
    }
}
