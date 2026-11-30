using System.Drawing;
using System.Text.Json;
using CrystalCatalystLibrary.net;
using CrystalSkia.net;
using Xunit;

namespace SlideScramble.Tests;

public sealed class SlideScrambleSettingsTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("slidescramble-settings-").FullName;
    private string SettingsPath => Path.Combine(directory, "settings.json");

    [Fact]
    public void UpdateSavesAllPreferencesAndReplacesTheFile()
    {
        var store = new SlideScrambleSettingsStore(SettingsPath);
        var settings = new SlideScrambleSettings
        {
            AudioEnabled = false,
            NotificationChirpEnabled = true,
            OperationSoundEnabled = true,
            ScrambleSoundEnabled = true,
            ShufflePopEnabled = true,
            OperationAnimation = OperationAnimationStyle.Primitive,
            ShowAnimatedLens = false
        };

        Assert.True(store.Update(settings));
        Assert.Equal(settings, new SlideScrambleSettingsStore(SettingsPath).Current);

        var updated = settings with { OperationAnimation = OperationAnimationStyle.Instant };
        Assert.True(store.Update(updated));
        Assert.Equal(updated, new SlideScrambleSettingsStore(SettingsPath).Current);
        Assert.Equal(new[] { SettingsPath }, Directory.GetFiles(directory));
        using var json = JsonDocument.Parse(File.ReadAllText(SettingsPath));
        Assert.Equal(1, json.RootElement.GetProperty("version").GetInt32());
        Assert.Equal("instant", json.RootElement.GetProperty("operationAnimation").GetString());
        Assert.Equal(8, json.RootElement.EnumerateObject().Count());
    }

    [Fact]
    public void MissingSettingsUseDefaultsWithoutWriting()
    {
        Assert.Equal(new SlideScrambleSettings(), new SlideScrambleSettingsStore(SettingsPath).Current);
        Assert.False(File.Exists(SettingsPath));
    }

    [Fact]
    public void PartialSettingsUseDefaultsWithoutRewriting()
    {
        const string json = """{"shufflePopEnabled":true,"operationAnimation":"logical","extra":123}""";
        File.WriteAllText(SettingsPath, json);
        var store = new SlideScrambleSettingsStore(SettingsPath);
        var expected = new SlideScrambleSettings
        {
            ShufflePopEnabled = true,
            OperationAnimation = OperationAnimationStyle.Logical
        };
        Assert.Equal(expected, store.Current);
        Assert.True(store.Update(expected));
        Assert.Equal(json, File.ReadAllText(SettingsPath));
    }

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("""{"operationAnimation":"unknown"}""")]
    [InlineData("""{"audioEnabled":"maybe"}""")]
    public void MalformedSettingsRecoverOnNextUpdate(string json)
    {
        File.WriteAllText(SettingsPath, json);
        var store = new SlideScrambleSettingsStore(SettingsPath);
        Assert.Equal(new SlideScrambleSettings(), store.Current);
        Assert.Equal(json, File.ReadAllText(SettingsPath));

        var updated = store.Current with { NotificationChirpEnabled = true };
        Assert.True(store.Update(updated));
        Assert.Equal(updated, new SlideScrambleSettingsStore(SettingsPath).Current);
    }

    [Fact]
    public void FailedReplacementKeepsPreferencesActiveAndCanBeRetried()
    {
        Directory.CreateDirectory(SettingsPath);
        var store = new SlideScrambleSettingsStore(SettingsPath);
        var updated = store.Current with { AudioEnabled = false };

        Assert.False(store.Update(updated));
        Assert.Equal(updated, store.Current);
        Assert.True(Directory.Exists(SettingsPath));
        Assert.Empty(Directory.GetFiles(directory));

        Directory.Delete(SettingsPath);
        Assert.True(store.Update(updated));
        Assert.Equal(updated, new SlideScrambleSettingsStore(SettingsPath).Current);
    }

    [Fact]
    public void ResetWritesDefaultsEvenWhenTheyAreAlreadyActive()
    {
        var store = new SlideScrambleSettingsStore(SettingsPath);
        Assert.True(store.Update(new SlideScrambleSettings(), forceSave: true));
        Assert.True(File.Exists(SettingsPath));
        Assert.Equal(new SlideScrambleSettings(), new SlideScrambleSettingsStore(SettingsPath).Current);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResetConfirmationPreservesBoardRulesAndPlayback(bool accepted)
    {
        var store = new SlideScrambleSettingsStore(SettingsPath);
        var defaults = new SlideScrambleSettings();
        var customized = defaults with { ShufflePopEnabled = true, OperationSoundEnabled = true, ScrambleSoundEnabled = true };
        Assert.True(store.Update(customized));
        string beforeSettings = File.ReadAllText(SettingsPath);

        var rules = PuzzleRuleSet.CreateClassic();
        var grid = new Grid(2, 2);
        var recording = new SessionRecording(new[,] { { 0, 1 }, { 2, 3 } },
            new[] { RecordedOperation.CreateSlide(new RecordedMove(RecordedMoveAxis.Row, 0, 1)) }, rules);
        var controller = new SessionRecordingController(grid);
        controller.LoadPlayback(recording);
        controller.CommitPlaybackOperationStep(controller.GetPlaybackOperationStep(forward: true)!);
        var beforeCells = OperationBoardSnapshot.FromGrid(grid).Cells;
        var beforeRecording = controller.Playback!.ToJson();
        var activeRules = controller.RuleSet;

        var host = new CrystalPopupHost();
        var dialog = new Window.ConfirmationDialog(host, () =>
        {
            host.Accept();
            Assert.True(store.Update(defaults, forceSave: true));
        }, (_, _, _, _) => { });
        host.Show(dialog, new RectangleF(0, 0, 800, 600));
        Assert.Equal(customized, store.Current);
        host.KeyDown(accepted ? KeyCode.Enter : KeyCode.Escape, shift: false, control: false);

        Assert.Equal(accepted ? PopupResultType.Accepted : PopupResultType.Cancelled, host.Result!.Type);
        var expected = accepted ? defaults : customized;
        Assert.Equal(expected, store.Current);
        Assert.Equal(expected, new SlideScrambleSettingsStore(SettingsPath).Current);
        if (!accepted) Assert.Equal(beforeSettings, File.ReadAllText(SettingsPath));
        Assert.Equal(beforeCells, OperationBoardSnapshot.FromGrid(grid).Cells);
        Assert.Equal(activeRules.Name, controller.RuleSet.Name);
        Assert.Equal(activeRules.ScrambleAllowed, controller.RuleSet.ScrambleAllowed);
        Assert.Equal(activeRules.SolveAllowed, controller.RuleSet.SolveAllowed);
        Assert.Equal(activeRules.UIEnabled, controller.RuleSet.UIEnabled);
        Assert.Equal(1, controller.Position);
        Assert.Equal(beforeRecording, controller.Playback!.ToJson());
    }

    [Theory]
    [InlineData(true, true, false, 1)]
    [InlineData(true, true, true, 1)]
    [InlineData(true, false, true, 0)]
    [InlineData(false, true, true, 0)]
    public void OperationPopRespectsOnlyItsOwnToggleAndMasterAudio(
        bool audioEnabled, bool operationSoundEnabled, bool shufflePopEnabled, int expectedCount)
    {
        var settings = new SlideScrambleSettings
        {
            AudioEnabled = audioEnabled,
            OperationSoundEnabled = operationSoundEnabled,
            ShufflePopEnabled = shufflePopEnabled,
            NotificationChirpEnabled = !operationSoundEnabled
        };
        int calls = 0;
        settings.PlayCommittedOperation(() => calls++);
        Assert.Equal(expectedCount, calls);
    }

    [Fact]
    public void ExistingOperationSoundPreferenceDoesNotEnableScrambleSound()
    {
        File.WriteAllText(SettingsPath, """{"version":1,"operationSoundEnabled":true}""");
        var settings = new SlideScrambleSettingsStore(SettingsPath).Current;
        Assert.True(settings.OperationSoundEnabled);
        Assert.False(settings.ScrambleSoundEnabled);
    }

    [Theory]
    [InlineData(true, true, false, 1, 0)]
    [InlineData(true, false, true, 0, 1)]
    [InlineData(true, true, true, 1, 1)]
    [InlineData(false, true, true, 0, 0)]
    public void ScrambleAndOperationSoundsUseIndependentToggles(
        bool audioEnabled, bool operationSoundEnabled, bool scrambleSoundEnabled,
        int expectedOperationCalls, int expectedScrambleCalls)
    {
        var settings = new SlideScrambleSettings
        {
            AudioEnabled = audioEnabled,
            OperationSoundEnabled = operationSoundEnabled,
            ScrambleSoundEnabled = scrambleSoundEnabled
        };
        int operationCalls = 0;
        int scrambleCalls = 0;
        settings.PlayCommittedOperation(() => operationCalls++);
        settings.PlayCommittedOperation(() => scrambleCalls++, isScramble: true);
        Assert.Equal(expectedOperationCalls, operationCalls);
        Assert.Equal(expectedScrambleCalls, scrambleCalls);
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}
