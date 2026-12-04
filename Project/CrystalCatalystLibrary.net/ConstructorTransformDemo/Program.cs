using CrystalCatalystLibrary.net;
using CrystalSkia.net;

namespace ConstructorTransformDemo;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var defaults = new CrystalPanelWindowOptions();
        TimeSpan debounce;
        TimeSpan timeout;
        try
        {
            debounce = ReadMilliseconds(args, "--resize-debounce-ms", defaults.ResizeDebounce);
            timeout = ReadMilliseconds(args, "--resize-debounce-timeout-ms", defaults.ResizeDebounceTimeout);
        }
        catch (ArgumentException error)
        {
            Console.Error.WriteLine(error.Message);
            return 2;
        }

        Application.Init(args);
        return ConstructorTransformWindow.Run(args.Contains("--gl", StringComparer.OrdinalIgnoreCase),
            debounce, timeout);
    }

    private static TimeSpan ReadMilliseconds(string[] args, string option, TimeSpan defaultValue)
    {
        string prefix = option + "=";
        var argument = args.LastOrDefault(arg => arg == option || arg.StartsWith(prefix, StringComparison.Ordinal));
        if (argument is null) return defaultValue;

        if (argument.Length > prefix.Length && int.TryParse(argument.AsSpan(prefix.Length), out int ms) && ms >= 0)
            return TimeSpan.FromMilliseconds(ms);
        throw new ArgumentException($"Use {option}=<nonnegative milliseconds>.");
    }
}
