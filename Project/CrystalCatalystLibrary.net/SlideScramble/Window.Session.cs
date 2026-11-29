using CrystalCatalystLibrary.net;
using CrystalOpenAL;
using CrystalOpenGL;
using CrystalSkia.net;
using Silk.NET.OpenGL;
using SkiaSharp;

namespace SlideScramble;

// The Session panel's contextual text is scoped to the controller that produced it.
internal readonly record struct SessionPanelStatus(SessionRecordingController Controller, string Text)
{
    public string? For(SessionRecordingController current) =>
        ReferenceEquals(Controller, current) ? Text : null;
}

public partial class Window
{
    private SessionPanelStatus sessionStatus;

    private string SessionStatusText => activeOperationAnimation is { } active
        ? $"{active.Timeline.Plan.OperationId} · {active.Timeline.Style} animation · Esc cancels"
        : sessionStatus.For(sessions) ?? "";

    private void SetSessionStatus(string text) => sessionStatus = new(sessions, text);

    private void DrawMedia(SKCanvas canvas, SlideScrambleLayout.MediaPanel layout)
    {
        var bounds = layout.Bounds;
        var panel = new SKRoundRect(new SKRect(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom), 8, 8);
        canvas.DrawRoundRect(panel, hudBarPaint);
        canvas.DrawRoundRect(panel, hudChipBorderPaint);
        canvas.DrawText("Session  [R] close", bounds.Left + 12, bounds.Top + 23, hudBoldFont, hudTextPaint);
        for (int i = 0; i < mediaLabels.Length; i++)
        {
            var button = layout.Button(i);
            var rect = new SKRect(button.Left, button.Top, button.Right, button.Bottom);
            canvas.DrawRoundRect(new SKRoundRect(rect, 4, 4), hudChipPaint);
            string label = i == 0 && sessions.Mode == RecordingControllerMode.Recording ? "Stop Rec" :
                i == 6 && sessions.IsAutoplaying ? "Pause" : mediaLabels[i];
            canvas.DrawText(label, rect.MidX - footerFont.MeasureText(label) / 2, rect.Top + 17, footerFont,
                hudTextPaint);
        }

        canvas.Save();
        canvas.ClipRect(new SKRect(bounds.Left + 8, bounds.Bottom - 44, bounds.Right - 8, bounds.Bottom));
        DrawStatus(FormatOperationPosition(sessions.Mode, sessions.CompletedOperationCount,
            sessions.OperationCount, sessions.CurrentOperationIndex), bounds.Bottom - 32);
        DrawStatus($"{sessions.Mode}  {FormatPrimitivePosition(sessions.Position, sessions.MoveCount)}",
            bounds.Bottom - 18);
        DrawStatus(SessionStatusText, bounds.Bottom - 4);
        canvas.Restore();
        if ((ICrystal)filenameEditor is ICrystalSkia drawable) drawable.OnDraw(canvas);

        void DrawStatus(string text, float y)
        {
            text = FitStatusText(text, footerFont, bounds.Width - 24);
            canvas.DrawText(text, bounds.Left + 12, y, footerFont, hudMutedPaint);
        }
    }

    internal static string FormatOperationPosition(RecordingControllerMode mode, int completedOperations,
        int operationCount, int? currentOperationIndex)
    {
        if (mode == RecordingControllerMode.Recording) return $"Operations recorded: {operationCount}";
        string position = $"Operations: {completedOperations}/{operationCount} complete";
        return currentOperationIndex.HasValue ? $"{position} · #{currentOperationIndex.Value} active" : position;
    }

    private string SessionPath()
    {
        string name = filenameEditor.Text.Trim();
        if (name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) name = name[..^5];
        if (name.Length == 0 || name.Length > 100 || name == "." || name == ".." ||
            name.Any(c => char.IsControl(c) || "<>:\"/\\|?*".Contains(c)) || name.EndsWith('.'))
            throw new ArgumentException("Enter a valid filename without a path.");
        return Path.Combine(AppContext.BaseDirectory, "sessions", name + ".json");
    }

    private void ReverseSession()
    {
        if (ShowGridSetup)
        {
            showMedia = true;
            ShowNotification("Close grid setup before reversing", NotificationKind.Warning);
            return;
        }

        if (sessions.Mode == RecordingControllerMode.Recording)
        {
            showMedia = true;
            ShowNotification("Stop recording before reversing", NotificationKind.Warning);
            return;
        }

        if (drag != null || Animations.Count != 0 || State.Mode == GameMode.Scrambling)
        {
            showMedia = true;
            ShowNotification("Finish the current move first", NotificationKind.Warning);
            return;
        }

        var source = savedSession ?? sessions.Playback;
        if (source == null)
        {
            showMedia = true;
            ShowNotification("No session to reverse", NotificationKind.Warning);
            return;
        }

        var reversed = source.Reverse();
        int? reversedGoal = reversed.GetVerifiedGoalMoveCost();
        var grid = CreateRecordingGrid(reversed, out var controller);
        DismissLens();
        MyGrid = grid;
        sessions = controller;
        activeRules = reversed.RuleSet;
        savedSession = reversed;
        goal = reversedGoal;
        State.Reset();
        animationLockHoriz = null;
        animationTileOffset = 0;
        moveHighlight = null;
        UpdateTileView();
        ShowNotification("Time slides both ways! Recording reversed", NotificationKind.Confirmation);
        wnd.QueueRedraw();
    }

    private void MediaAction(int index)
    {
        if (GetSessionControlRejection(index, sessions.Mode) is { } rejection)
        {
            ShowNotification(rejection, NotificationKind.Warning);
            return;
        }

        if (activeOperationAnimation != null || drag != null || Animations.Count != 0 ||
            State.Mode == GameMode.Scrambling)
        {
            ShowNotification("Finish the current move first", NotificationKind.Warning);
            return;
        }

        if (index != 2 && index != 8) State.TakeBackSolved(wnd.uptimeSeconds());

        try
        {
            if (index == 8 && (ShowGridSetup || popupHost.IsVisible))
                throw new InvalidOperationException("Close setup and selectors before continuing.");
            switch (index)
            {
                case 0:
                    if (sessions.Mode == RecordingControllerMode.Recording)
                    {
                        savedSession = sessions.StopRecording();
                        SetSessionStatus("Recording stopped");
                    }
                    else
                    {
                        sessions.StartRecording();
                        SetSessionStatus("");
                    }

                    break;
                case 1:
                    if (sessions.Mode == RecordingControllerMode.Recording)
                        throw new InvalidOperationException("Stop recording before saving.");
                    var toSave = savedSession ??
                                 sessions.Playback ?? throw new InvalidOperationException("No session to save.");
                    string savePath = SessionPath();
                    Directory.CreateDirectory(Path.GetDirectoryName(savePath)!);
                    File.WriteAllText(savePath, toSave.ToJson());
                    ShowNotification("Session saved", NotificationKind.Confirmation);
                    break;
                case 2:
                    if (sessions.Mode == RecordingControllerMode.Recording)
                        throw new InvalidOperationException("Stop recording before loading.");
                    ShowSessionSelectionPopup();
                    break;
                case 3:
                    ResumePlaybackIfStopped();
                    sessions.ResetPlayback();
                    moveHighlight = null;
                    break;
                case 4:
                    ResumePlaybackIfStopped();
                    QueuePlaybackAnimation(false);
                    break;
                case 5:
                    ResumePlaybackIfStopped();
                    sessions.SetAutoplay(false);
                    QueuePlaybackAnimation(true);
                    break;
                case 6:
                    ResumePlaybackIfStopped();
                    sessions.SetAutoplay(!sessions.IsAutoplaying);
                    lastPlaybackTick = wnd.uptimeSeconds();
                    break;
                case 7:
                    sessions.StopPlayback();
                    SetSessionStatus("");
                    moveHighlight = null;
                    break;
                case 8:
                    ShowContinueRecordingDialog();
                    break;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or InvalidOperationException or System.Text.Json.JsonException
                                       or NotSupportedException)
        {
            ShowNotification(ex.Message, NotificationKind.Error);
        }
    }

    internal static string? GetSessionControlRejection(int index, RecordingControllerMode mode) =>
        (index, mode) switch
        {
            (0, RecordingControllerMode.Playback) => "Stop playback or use Continue before recording",
            (7, RecordingControllerMode.Recording) => "Use Stop Rec to finish recording",
            (7, RecordingControllerMode.Idle) => "No playback to stop",
            _ => null
        };

    private void ConfirmContinueRecording(SessionRecordingController expectedController, int expectedPosition)
    {
        // The dialog blocks other interactions, but verify its captured context
        // before making the one-way change to the working recording.
        if (!ReferenceEquals(sessions, expectedController) ||
            sessions.Mode != RecordingControllerMode.Playback ||
            sessions.Position != expectedPosition ||
            !sessions.IsOperationBoundary(expectedPosition) ||
            drag != null || Animations.Count != 0 || State.Mode == GameMode.Scrambling)
        {
            ShowNotification("Recording position changed; reopen Continue.", NotificationKind.Warning);
            popupHost.Cancel();
            return;
        }

        popupHost.Accept();
        int prefixCost = sessions.Playback!.Operations.Take(sessions.Playback.GetOperationCountAtBoundary(expectedPosition))
            .Sum(operation => operation.MoveCost ?? 0);
        int prefixCount = sessions.ContinueRecordingFromHere();
        savedSession = null; // Never save an obsolete, unmodified recording.
        goal = null;
        State.BeginContinuedRun(prefixCost, wnd.uptimeSeconds());
        moveHighlight = null;
        SetSessionStatus(FormatContinueRecordingStatus(prefixCount));
        wnd.QueueRedraw();
    }

    private void ResumePlaybackIfStopped()
    {
        if (sessions.Mode != RecordingControllerMode.Idle) return;
        if (sessions.Playback == null && savedSession != null)
        {
            var grid = CreateRecordingGrid(savedSession, out var controller);
            DismissLens();
            MyGrid = grid;
            sessions = controller;
            activeRules = savedSession.RuleSet;
            UpdateTileView();
            goal = savedSession.GetVerifiedGoalMoveCost();
            return;
        }
        sessions.ResumePlayback();
        DismissLens();
        goal = sessions.Playback!.GetVerifiedGoalMoveCost();
    }

    private void QueuePlaybackAnimation(bool forward)
    {
        if (sessions.Mode != RecordingControllerMode.Playback)
            throw new InvalidOperationException("Not in playback.");
        if (!forward) sessions.SetAutoplay(false);
        var step = sessions.GetPlaybackOperationStep(forward);
        if (step == null)
        {
            if (forward) sessions.SetAutoplay(false);
            return;
        }

        BeginPlaybackOperationAnimation(step);
    }
}