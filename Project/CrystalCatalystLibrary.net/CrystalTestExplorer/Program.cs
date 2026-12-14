using CrystalCatalystLibrary.net;
using CrystalSkia.net;
using SkiaSharp;

namespace CrystalTestExplorer;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        string? workspace = null, bash = null;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--workspace" when i + 1 < args.Length: workspace = args[++i]; break;
                case "--bash" when i + 1 < args.Length: bash = args[++i]; break;
                case "--help" or "-h":
                    Console.WriteLine("CrystalTestExplorer [--workspace PATH] [--bash PATH]");
                    return 0;
                default:
                    Console.Error.WriteLine($"Unknown or incomplete option: {args[i]}. See --help.");
                    return 2;
            }
        }

        Application.Init([]);
        ExplorerPanel? panel = null;
        using var window = new CrystalPanelWindow(services => panel = new ExplorerPanel(services, workspace, bash),
            "Crystal Test Explorer", 1220, 810, new CrystalPanelWindowOptions
            {
                Background = Appearance.Background,
                Margins = new(14, 10, 14, 10),
                HandleCommand = key => panel?.Handle(key) == true
            });
        using var icon = new SKBitmap(new SKImageInfo(32, 32, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(icon))
        {
            canvas.Clear(Appearance.Background);
            Appearance.DrawEmblem(canvas, 5, 4);
            canvas.Flush();
        }
        window.Window.SetIcon("bgra:int8", icon.GetPixels(), (IntPtr)icon.ByteCount, icon.Width, icon.Height);
        return window.Run();
    }
}
