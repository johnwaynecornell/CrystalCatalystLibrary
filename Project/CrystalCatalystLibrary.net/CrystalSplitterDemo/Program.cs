using CrystalCatalystLibrary.net;
using CrystalSkia.net;

namespace CrystalSplitterDemo;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        Application.Init(args);
        SplitterPanel? panel = null;
        using var window = new CrystalPanelWindow(services => panel = new SplitterPanel(services),
            "Crystal Splitter Lab", 1000, 650, new CrystalPanelWindowOptions
            {
                Margins = new(16, 16, 16, 16),
                HandleCommand = input => panel?.HandleCommand(input) == true
            });
        return window.Run();
    }
}
