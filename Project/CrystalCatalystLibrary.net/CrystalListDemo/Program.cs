using CrystalCatalystLibrary.net;
using CrystalSkia.net;

namespace CrystalListDemo;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        Application.Init(args);
        using var window = new CrystalPanelWindow(services => new ListPanel(services), "Crystal List Lab", 960, 640);
        return window.Run();
    }
}
