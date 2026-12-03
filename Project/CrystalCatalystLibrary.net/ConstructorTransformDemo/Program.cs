using CrystalCatalystLibrary.net;

namespace ConstructorTransformDemo;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        Application.Init(args);
        new ConstructorTransformWindow().Run();
    }
}
