using CrystalCatalystLibrary.net;

namespace CrystalLayoutDemo;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--collection") return CollectionExample.Run(args[1..]);
        Application.Init(args);
        new LayoutWindow().Run();
        return 0;
    }
}
