using CrystalCatalystLibrary.net;

namespace ConstructorTransformDemo;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        Application.Init(args);
        return ConstructorTransformWindow.Run(args.Contains("--gl", StringComparer.OrdinalIgnoreCase));
    }
}
