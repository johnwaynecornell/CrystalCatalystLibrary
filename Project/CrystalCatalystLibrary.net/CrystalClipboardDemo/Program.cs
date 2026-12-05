using CrystalCatalystLibrary.net;
using CrystalSkia.net;

namespace CrystalClipboardDemo;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        Application.Init(args);
        using var window = new CrystalPanelWindow(services => new ClipboardDemoPanel(services),
            "Crystal Clipboard", 910, 560, new CrystalPanelWindowOptions
            {
                Margins = new(16, 16, 16, 16)
            });
        return window.Run();
    }
}
