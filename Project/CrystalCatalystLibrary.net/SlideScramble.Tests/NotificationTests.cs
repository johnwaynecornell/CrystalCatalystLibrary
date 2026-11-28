using CrystalOpenAL;
using SkiaSharp;
using Xunit;

namespace SlideScramble.Tests;

public class NotificationTests
{
    [Fact]
    public void ReplacementUsesItsOwnLifetimeAndReadsDoNotRefreshIt()
    {
        var footer = new FooterNotification();
        Assert.Null(footer.VisibleText(100));
        footer.Post("Board loaded", NotificationKind.Confirmation, 100, false);
        footer.Post("Audio enabled", NotificationKind.Information, 2000, false);
        Assert.Equal("Audio enabled", footer.VisibleText(2599));
        Assert.Equal("Audio enabled", footer.VisibleText(4499));
        Assert.Null(footer.VisibleText(4500));
    }

    [Fact]
    public void DuplicateConfirmationDoesNotChirpOrRefresh()
    {
        var footer = new FooterNotification();
        Assert.True(footer.Post("Board copied", NotificationKind.Confirmation, 0, true));
        Assert.False(footer.Post("Board copied", NotificationKind.Confirmation, 1000, true));
        Assert.Null(footer.VisibleText(2500));
        Assert.True(footer.Post("Board copied", NotificationKind.Confirmation, 2500, true));
    }

    [Fact]
    public void WarningAndErrorProtectTheirTimeOnScreen()
    {
        var footer = new FooterNotification();
        Assert.False(footer.Post("Slide disabled", NotificationKind.Warning, 0, true));
        Assert.False(footer.Post("Board copied", NotificationKind.Confirmation, 1, true));
        Assert.Equal("Slide disabled", footer.VisibleText(1));
        Assert.False(footer.Post("Save failed", NotificationKind.Error, 2, true));
        Assert.False(footer.Post("Slide disabled", NotificationKind.Warning, 3, true));
        Assert.Equal("Save failed", footer.VisibleText(5001));
        Assert.True(footer.Post("Board copied", NotificationKind.Confirmation, 5002, true));
    }

    [Fact]
    public void OnlyEnabledConfirmationsCanChirpAndCooldownDoesNotHideText()
    {
        var footer = new FooterNotification();
        Assert.False(footer.Post("Animation set to Logical", NotificationKind.Information, 0, true));
        Assert.False(footer.Post("Board copied", NotificationKind.Confirmation, 1, false));
        Assert.True(footer.Post("Lens copied", NotificationKind.Confirmation, 2, true));
        for (int now = 3; now < 752; now++)
            Assert.Equal("Lens copied", footer.VisibleText(now));

        Assert.False(footer.Post("Session saved", NotificationKind.Confirmation, 751, true));
        Assert.Equal("Session saved", footer.VisibleText(751));
        Assert.True(footer.Post("Moves loaded", NotificationKind.Confirmation, 752, true));
    }

    [Fact]
    public void FooterUpdatesAndExpirationLeaveSessionStatusIndependent()
    {
        var controller = new SessionRecordingController(new Grid(4, 4));
        var status = new SessionPanelStatus(controller, "Recording stopped");
        var footer = new FooterNotification();

        footer.Post("Board copied", NotificationKind.Confirmation, 0, true);
        Assert.Equal("Recording stopped", status.For(controller));
        footer.Post("Slide disabled", NotificationKind.Warning, 100, true);
        Assert.Equal("Recording stopped", status.For(controller));
        Assert.Null(footer.VisibleText(3600));
        Assert.Equal("Recording stopped", status.For(controller));
        Assert.Null(status.For(new SessionRecordingController(new Grid(4, 4))));
    }

    [Fact]
    public void NarrowFooterAbbreviatesWithoutReducingFontSize()
    {
        using var fallback = Window.CreateFontFallback();
        const string message = "Could not copy the Portable Lens";
        using var font = new SKFont(fallback.FindTypeface(message + "…") ?? SKTypeface.Default, 12);
        float width = font.MeasureText("Could not copy…");
        string fitted = Window.FitStatusText(message, font, width);
        Assert.StartsWith("Could", fitted);
        Assert.EndsWith("…", fitted);
        Assert.True(font.MeasureText(fitted) <= width);
        Assert.Equal(message, Window.FitStatusText(message, font, 1000));
        Assert.Empty(Window.FitStatusText(message, font, 1));
    }

    [Theory]
    [InlineData(0, RecordingControllerMode.Playback, "Stop playback or use Continue before recording")]
    [InlineData(7, RecordingControllerMode.Recording, "Use Stop Rec to finish recording")]
    [InlineData(7, RecordingControllerMode.Idle, "No playback to stop")]
    [InlineData(0, RecordingControllerMode.Recording, null)]
    [InlineData(0, RecordingControllerMode.Idle, null)]
    [InlineData(7, RecordingControllerMode.Playback, null)]
    public void RecordAndStopExplainUnavailableActions(int index, RecordingControllerMode mode, string? message)
    {
        Assert.Equal(message, Window.GetSessionControlRejection(index, mode));
    }

    [Fact]
    public void ChirpIsShortAndSoftWithSilentEndpoints()
    {
        short[] pcm = SoundSynthesizer.GenerateNotificationChirp();
        Assert.InRange((double)pcm.Length / SoundSynthesizer.DefaultSampleRate, 0.074, 0.076);
        Assert.Equal(0, pcm[0]);
        Assert.Equal(0, pcm[^1]);
        Assert.InRange(pcm.Max(sample => Math.Abs((int)sample)), 3000, 3300);
    }

    [Fact]
    public void ChirpPlaybackIsSafeWithOrWithoutADeviceAndAfterDisposal()
    {
        using var engine = new AudioEngine();
        engine.PlayNotificationChirp();
        engine.Dispose();
        Assert.False(engine.IsAvailable);
        engine.PlayNotificationChirp();
    }
}
