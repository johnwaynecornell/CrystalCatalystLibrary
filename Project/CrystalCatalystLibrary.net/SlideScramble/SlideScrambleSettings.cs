using System.Text.Json;
using System.Text.Json.Serialization;

namespace SlideScramble;

internal sealed record SlideScrambleSettings
{
    internal const int CurrentVersion = 1;

    public int Version { get; init; } = CurrentVersion;
    public bool AudioEnabled { get; init; } = true;
    public bool NotificationChirpEnabled { get; init; }
    public bool OperationSoundEnabled { get; init; }
    public bool ScrambleSoundEnabled { get; init; }
    public bool ShufflePopEnabled { get; init; }
    public OperationAnimationStyle? OperationAnimation { get; init; }
    public bool ShowAnimatedLens { get; init; } = true;

    internal void PlayCommittedOperation(Action playSound, bool isScramble = false)
    {
        if (AudioEnabled && (isScramble ? ScrambleSoundEnabled : OperationSoundEnabled)) playSound();
    }
}

internal sealed class SlideScrambleSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter<OperationAnimationStyle>(JsonNamingPolicy.CamelCase,
            allowIntegerValues: false) }
    };

    private readonly string path;
    private SlideScrambleSettings? savedSettings;

    public SlideScrambleSettings Current { get; private set; }

    public SlideScrambleSettingsStore(string path)
    {
        this.path = Path.GetFullPath(path);
        Current = Load();
    }

    internal static string DefaultPath()
    {
        string directory = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);
        if (OperatingSystem.IsLinux())
        {
            string? configHome = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            directory = Path.IsPathFullyQualified(configHome ?? "")
                ? configHome!
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
        }

        return Path.Combine(directory, "SlideScramble", "settings.json");
    }

    private SlideScrambleSettings Load()
    {
        try
        {
            var loaded = JsonSerializer.Deserialize<SlideScrambleSettings>(File.ReadAllText(path), JsonOptions);
            if (loaded?.Version == SlideScrambleSettings.CurrentVersion)
            {
                savedSettings = loaded;
                return loaded;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // A missing, unreadable, or malformed file leaves the app usable with defaults.
        }

        return new SlideScrambleSettings();
    }

    // The in-memory value takes effect even if the directory cannot be written.
    // Keeping the last persisted value lets a subsequent change retry a failed write.
    public bool Update(SlideScrambleSettings settings, bool forceSave = false)
    {
        Current = settings;
        if (!forceSave && savedSettings == settings) return true;

        string directory = Path.GetDirectoryName(path)!;
        string temporaryPath = Path.Combine(directory, $".settings-{Guid.NewGuid():N}.tmp");
        try
        {
            Directory.CreateDirectory(directory);
            using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write))
            {
                JsonSerializer.Serialize(stream, settings, JsonOptions);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporaryPath, path, overwrite: true);
            savedSettings = settings;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try
            {
                File.Delete(temporaryPath);
            }
            catch (Exception cleanupError) when (cleanupError is IOException or UnauthorizedAccessException)
            {
                // Preserve the original settings file and report the write failure.
            }
            return false;
        }
    }
}
