using SkiaSharp;

namespace SlideScramble;

public partial class Window
{
    private readonly FooterNotification footerNotification = new();
    private bool audioEnabled = true;
    private bool notificationChirpEnabled;

    private void ShowNotification(string message, NotificationKind kind = NotificationKind.Information)
    {
        if (footerNotification.Post(message, kind, Environment.TickCount64, audioEnabled && notificationChirpEnabled))
            Audio.PlayNotificationChirp();
        wnd.QueueRedraw();
    }

    private void ShowSettingsMenu()
    {
        ShowRulesList("Settings", new[]
        {
            ("Operation Animation", (Action)ShowOperationAnimationMenu),
            ($"Audio: {(audioEnabled ? "On" : "Off")}", (Action)ToggleAudio),
            ($"Notification chirp: {(notificationChirpEnabled ? "On" : "Off")}", (Action)ToggleNotificationChirp),
            ("Back to commands", (Action)ShowCommandMenu)
        });
    }

    private void ToggleAudio()
    {
        audioEnabled = !audioEnabled;
        Audio.SetVolume(audioEnabled ? 1f : 0f);
        ShowNotification(audioEnabled ? "Audio enabled" : "Audio disabled");
        ShowSettingsMenu();
    }

    private void ToggleNotificationChirp()
    {
        notificationChirpEnabled = !notificationChirpEnabled;
        ShowNotification(notificationChirpEnabled
            ? audioEnabled ? "Notification chirp enabled" : "Notification chirp enabled · Audio is off"
            : "Notification chirp disabled");
        ShowSettingsMenu();
    }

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
