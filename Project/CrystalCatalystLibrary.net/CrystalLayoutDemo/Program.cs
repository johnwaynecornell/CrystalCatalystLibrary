using CrystalCatalystLibrary.net;

namespace CrystalLayoutDemo;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        Application.Init(args);
        new LayoutWindow().Run();
    }
}
