using CrystalCatalystLibrary.net;

namespace CrystalButtonDemo;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        Application.Init(args);
        new ButtonWindow().Run();
    }
}
