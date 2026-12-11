using CrystalCatalystLibrary.net;
using CrystalSkia.net;

namespace CrystalTextEditorDemo;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        Application.Init(args);
        EditorPanel? panel = null;
        using var window = new CrystalPanelWindow(services => panel = new EditorPanel(services),
            "Crystal Text Editor Demo", 780, 480, new CrystalPanelWindowOptions
            {
                Margins = new(16, 16, 16, 16),
                HandleCommand = input => panel?.HandleCommand(input) == true
            });
        return window.Run();
    }
}
