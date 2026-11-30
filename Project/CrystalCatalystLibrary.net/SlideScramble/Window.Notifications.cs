using SkiaSharp;

namespace SlideScramble;

public partial class Window
{
    private readonly FooterNotification footerNotification = new();
    private readonly SlideScrambleSettingsStore settingsStore;
    private SlideScrambleSettings Settings => settingsStore.Current;

    private void ShowNotification(string message, NotificationKind kind = NotificationKind.Information)
    {
        if (footerNotification.Post(message, kind, Environment.TickCount64, Settings.AudioEnabled && Settings.NotificationChirpEnabled))
            Audio.PlayNotificationChirp();
        wnd.QueueRedraw();
    }

    private void ShowSettingsMenu()
    {
        ShowRulesList("Settings", new[]
        {
            ("Operation Animation", (Action)ShowOperationAnimationMenu),
            ($"Audio: {(Settings.AudioEnabled ? "On" : "Off")}", (Action)ToggleAudio),
            ($"Notification chirp: {(Settings.NotificationChirpEnabled ? "On" : "Off")}", (Action)ToggleNotificationChirp),
            ($"ShufflePop: {(Settings.ShufflePopEnabled ? "On" : "Off")}", (Action)ToggleShufflePop),
            ($"Operation Sound: {(Settings.OperationSoundEnabled ? "On" : "Off")}", (Action)ToggleOperationSound),
            ($"Scramble Sound: {(Settings.ScrambleSoundEnabled ? "On" : "Off")}", (Action)ToggleScrambleSound),
            ("Back to commands", (Action)ShowCommandMenu),
            ("Reset Settings…", (Action)ShowResetSettingsDialog)
        });
    }

    private void ToggleAudio()
    {
        bool enabled = !Settings.AudioEnabled;
        UpdateSettings(Settings with { AudioEnabled = enabled }, enabled ? "Audio enabled" : "Audio disabled");
        ShowSettingsMenu();
    }

    private void ToggleNotificationChirp()
    {
        bool enabled = !Settings.NotificationChirpEnabled;
        UpdateSettings(Settings with { NotificationChirpEnabled = enabled }, enabled
            ? Settings.AudioEnabled ? "Notification chirp enabled" : "Notification chirp enabled · Audio is off"
            : "Notification chirp disabled");
        ShowSettingsMenu();
    }

    private void ToggleShufflePop()
    {
        UpdateSettings(Settings with { ShufflePopEnabled = !Settings.ShufflePopEnabled });
        ShowSettingsMenu();
    }

    private void ToggleOperationSound()
    {
        bool enabled = !Settings.OperationSoundEnabled;
        UpdateSettings(Settings with { OperationSoundEnabled = enabled }, enabled
            ? Settings.AudioEnabled ? "Operation Sound enabled" : "Operation Sound enabled · Audio is off"
            : "Operation Sound disabled");
        ShowSettingsMenu();
    }

    private void ToggleScrambleSound()
    {
        bool enabled = !Settings.ScrambleSoundEnabled;
        UpdateSettings(Settings with { ScrambleSoundEnabled = enabled }, enabled
            ? Settings.AudioEnabled ? "Scramble Sound enabled" : "Scramble Sound enabled · Audio is off"
            : "Scramble Sound disabled");
        ShowSettingsMenu();
    }

    private void UpdateSettings(SlideScrambleSettings settings, string? message = null, bool reset = false)
    {
        bool audioChanged = Settings.AudioEnabled != settings.AudioEnabled;
        bool saved = settingsStore.Update(settings, forceSave: reset);
        if (audioChanged) Audio.SetVolume(settings.AudioEnabled ? 1f : 0f);
        if (!saved)
            ShowNotification("Settings applied for this run · Could not save settings.json", NotificationKind.Warning);
        else if (message != null)
            ShowNotification(message, reset ? NotificationKind.Confirmation : NotificationKind.Information);
    }

    private void ShowResetSettingsDialog()
    {
        ShowConfirmationDialog("Reset Settings?", "Restore all application preferences to their defaults.",
            "Your board and session will be kept.", "The defaults will be saved immediately.", () =>
            {
                popupHost.Accept();
                UpdateSettings(new SlideScrambleSettings(), "Settings reset to defaults", reset: true);
            });
    }

    private void PlayCommittedOperationSound(bool isScramble = false) =>
        Settings.PlayCommittedOperation(Audio.PlayShufflePop, isScramble);

    internal static string FitStatusText(string text, SKFont font, float width)
    {
        if (width <= 0) return "";
        if (font.MeasureText(text) <= width) return text;
        const string ellipsis = "…";
        float remaining = width - font.MeasureText(ellipsis);
        if (remaining <= 0) return "";
        int prefix = font.BreakText(text, remaining);
        return text[..prefix] + ellipsis;
    }
}
