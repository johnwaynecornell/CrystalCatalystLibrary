namespace SlideScramble;

internal enum NotificationKind
{
    Information,
    Confirmation,
    Warning,
    Error
}

// The renderer only reads this state. Posting owns lifetime, priority and sound eligibility.
internal sealed class FooterNotification
{
    private string? text;
    private NotificationKind kind;
    private long expiresAt;
    private long nextChirpAt = long.MinValue;

    public string? VisibleText(long now) => now < expiresAt ? text : null;

    public bool Post(string message, NotificationKind incoming, long now, bool chirpEnabled)
    {
        if (VisibleText(now) is { } visible)
        {
            if (Priority(incoming) < Priority(kind) || (message == visible && incoming == kind))
                return false;
        }

        text = message;
        kind = incoming;
        expiresAt = now + (incoming switch
        {
            NotificationKind.Warning => 3500,
            NotificationKind.Error => 5000,
            _ => 2500
        });

        if (!chirpEnabled || incoming != NotificationKind.Confirmation || now < nextChirpAt)
            return false;

        nextChirpAt = now + 750;
        return true;
    }

    private static int Priority(NotificationKind kind) => kind switch
    {
        NotificationKind.Error => 2,
        NotificationKind.Warning => 1,
        _ => 0
    };
}
