using System.Text.Json;
using System.Text.Json.Nodes;

namespace CrystalTestExplorer;

internal sealed record Settings(int Version = 1, string? Workspace = null, string Configuration = "Debug",
    string Query = "", bool Follow = true, JsonObject? MainSplit = null, JsonObject? OutputSplit = null)
{
    internal static string DirectoryPath { get; } = Path.Combine(DataRoot(), "CrystalTestExplorer");

    private static string DataRoot()
    {
        if (OperatingSystem.IsLinux())
        {
            string? xdg = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
            if (Path.IsPathFullyQualified(xdg ?? "")) return xdg!;
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (Path.IsPathFullyQualified(profile)) return Path.Combine(profile, ".local", "share");
        }
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.DoNotVerify);
        return Path.IsPathFullyQualified(local) ? local : Path.GetTempPath();
    }

    internal static Settings Load()
    {
        try
        {
            var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(Path.Combine(DirectoryPath, "settings.json")));
            if (settings is { Version: 1, Configuration: "Debug" or "Release", Query: not null }) return settings;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { }
        return new(Configuration: Environment.GetEnvironmentVariable("NewAge_Config") == "Release" ? "Release" : "Debug");
    }

    internal void Save()
    {
        Directory.CreateDirectory(DirectoryPath);
        var path = Path.Combine(DirectoryPath, "settings.json");
        var scratch = Path.Combine(DirectoryPath, $".settings-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(scratch, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(scratch, path, overwrite: true);
        }
        finally { if (File.Exists(scratch)) File.Delete(scratch); }
    }
}
