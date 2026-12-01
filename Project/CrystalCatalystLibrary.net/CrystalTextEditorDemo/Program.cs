using CrystalCatalystLibrary.net;

namespace CrystalTextEditorDemo;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        Application.Init(args);
        new EditorWindow().Run();
    }
}
