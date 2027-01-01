using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using CrystalSkia.net;

namespace CrystalTestExplorer;

internal sealed partial class ExplorerPanel
{
    private sealed record Operation(Task<bool> Worker, CancellationTokenSource Cancellation, bool Discovery);
    private sealed record Completed(CommandResult Result, TestBatch? Batch);
    private readonly ConcurrentQueue<Completed> completed = new();
    private readonly OutputBuffer transcript = new();
    private readonly HashSet<TestKey> scheduled = [];
    private Operation? operation;
    private long transcriptRevision;
    private float? followingOffset;
    private SizeF followingSize;
    private long lastOutputUpdate;
    private int problemCount, passed, failed, skipped, unavailable, notRun;
    private bool interrupted;
    private bool inventoryKnown;

    private void OpenWorkspace()
    {
        if (operation is not null) return;
        try
        {
            var next = Workspace.Discover(workspaceField.Text.Trim(), bash);
            if (workspace != next)
            {
                workspace = next;
                ResetInventory();
            }
            workspaceField.Text = next.Root;
            Refresh();
        }
        catch (Exception error) when (error is IOException or ArgumentException or InvalidOperationException)
        { ShowStatus(error.Message); }
    }

    private void ChangeConfiguration()
    {
        if (operation is not null) return;
        configuration = configuration == "Debug" ? "Release" : "Debug";
        configurationButton.Text!.Text = configuration;
        ResetInventory();
        Refresh();
    }

    private void ResetInventory()
    {
        interactive = false;
        interactiveButton.Text!.Text = "Interactive off";
        model.Reset();
        inventoryKnown = false;
        discoveryIncomplete = false;
        headings.Clear();
        ReplaceInventory([]);
    }

    private void CycleRunner()
    {
        runner = runner switch { null => "native", "native" => "managed", _ => null };
        runnerButton.Text!.Text = runner switch { "native" => "Native", "managed" => "Managed", _ => "Both runners" };
        ApplyFilter();
    }

    private void ToggleInteractive()
    {
        interactive = !interactive;
        interactiveButton.Text!.Text = interactive ? "Interactive on" : "Interactive off";
        UpdateCounts();
        UpdateDetails();
        UpdateCommands();
    }

    private void Refresh()
    {
        if (operation is not null) return;
        if (workspace is null) { OpenWorkspace(); return; }
        Start("Discovering native and managed tests", [null]);
    }

    private void RunScope(string title, IEnumerable<TestDescriptor> scope)
    {
        if (operation is not null || workspace is null) return;
        var snapshot = model.Snapshot(scope, interactive);
        if (snapshot.Length == 0) { ShowStatus("There are no eligible tests in this scope."); return; }
        int count = snapshot.Sum(batch => batch.Tests.Length);
        Start($"{title} · {count} scheduled in {snapshot.Length} repository/runner groups", snapshot);
    }

    private void Start(string title, TestBatch?[] batches)
    {
        if (workspace is not { } active) return;
        string lane = configuration;
        bool allowInteractive = interactive;
        string archive = Path.Combine(Settings.DirectoryPath, "reports", $"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}");
        var token = new CancellationTokenSource();
        bool discovery = batches[0] is null;
        problemCount = passed = failed = skipped = unavailable = notRun = 0;
        interrupted = false;
        scheduled.Clear();
        foreach (var batch in batches.OfType<TestBatch>()) scheduled.UnionWith(batch.Tests);
        transcript.Append($"\n—— {title} ——\n{active.Root} · {lane}\n");
        foreach (var batch in batches.OfType<TestBatch>())
            transcript.Append($"{batch.Repository} / {batch.Runner} · {batch.Tests.Length} selected\n");
        var worker = Task.Run(async () =>
        {
            Directory.CreateDirectory(archive);
            for (int i = 0; i < batches.Length; i++)
            {
                if (token.IsCancellationRequested) return true;
                var batch = batches[i];
                string path = Path.Combine(archive, $"{i + 1:D3}.json");
                var result = await NewAgeCommand.Run(active.Command(lane, batch, allowInteractive),
                    path, transcript, token.Token);
                if (result.Report is { } report)
                    foreach (var block in report.Output) transcript.Append(block);
                if (result.Error is not null) transcript.Append(result.Error + "\n");
                if (File.Exists(path)) transcript.Append($"Report: {path}\n");
                completed.Enqueue(new(result, batch));
                if (result.Interrupted) return true;
            }
            return false;
        });
        operation = new(worker, token, discovery);
        if (discovery && model.Tests.Count == 0) ApplyFilter();
        UpdateCommands();
        ShowStatus(title + (allowInteractive && !discovery ? " · Interactive enabled" : ""));
    }

    private void Cancel()
    {
        if (operation is null || operation.Cancellation.IsCancellationRequested) return;
        if (operation.Worker.IsCompleted) { PollOperation(); return; }
        operation.Cancellation.Cancel();
        UpdateCommands();
        ShowStatus("Cancellation requested. Waiting for the dispatcher.");
    }

    private void PollOperation()
    {
        UpdateTranscript();
        if (operation is not { } active) return;
        DrainCompletions();
        if (!active.Worker.IsCompleted) return;
        // The worker can complete after the previous queue check.
        DrainCompletions();
        interrupted |= active.Worker.IsCompletedSuccessfully && active.Worker.Result;
        if (active.Worker.Exception?.GetBaseException() is { } error)
        {
            transcript.Append(error.Message + "\n");
            problemCount++;
        }
        active.Cancellation.Dispose();
        operation = null;
        notRun += scheduled.Count;
        scheduled.Clear();
        if (active.Discovery && !interrupted && problemCount != 0) discoveryIncomplete = true;
        ApplyFilter();
        ShowStatus(interrupted ? "Interrupted · see diagnostics for termination status. Detached descendants are unverified."
            : active.Discovery ? $"Discovery complete · {model.Tests.Count} tests · {problemCount} infrastructure issues"
            : $"Finished · {passed} passed · {failed} runner failures · {skipped} skipped · {unavailable} unavailable · " +
              $"{notRun} unconfirmed · {problemCount} infrastructure issues");
        transcript.Append(status + "\n");
        UpdateTranscript(force: true);
    }

    private void DrainCompletions()
    {
        while (completed.TryDequeue(out var item))
        {
            var result = item.Result;
            interrupted |= result.Interrupted;
            if (result.Error is not null || (!result.Interrupted && result.Report is null)) problemCount++;
            if (result.Report is not { } report) continue;
            foreach (string problem in report.Problems) transcript.Append(problem + "\n");
            problemCount += report.Problems.Count;
            if (result.ExitCode != 0 && !report.HasRunnerFailure && report.Problems.Count == 0)
            {
                transcript.Append($"Dispatch exited with status {result.ExitCode}.\n");
                problemCount++;
            }
            if (item.Batch is null)
            {
                discoveryIncomplete = result.ExitCode != 0 || report.Problems.Count != 0;
                inventoryKnown |= report.Tests.Count > 0 || !discoveryIncomplete;
                // Retain the previous inventory if the new discovery is incomplete.
                if (!discoveryIncomplete || model.Tests.Count == 0) ReplaceInventory(report.Tests);
            }
            else
            {
                model.Apply(report, result.ReportPath, item.Batch.Tests);
                foreach (var key in item.Batch.Tests)
                {
                    scheduled.Remove(key);
                    switch (report.Results.TryGetValue(key, out var entry) ? entry.Status : null)
                    {
                        case "passed": passed++; break;
                        case "failed": failed++; break;
                        case "skipped": skipped++; break;
                        case "unavailable": unavailable++; break;
                        default: notRun++; break;
                    }
                }
                UpdateDetails();
            }
        }
    }

    private void ToggleFollow()
    {
        follow = !follow;
        followingOffset = null;
        if (follow) transcriptRevision = 0;
        UpdateCommands();
        UpdateTranscript(force: true);
        RedrawRequested?.Invoke();
    }

    private void UpdateTranscript(bool force = false)
    {
        if (follow && followingOffset.HasValue && followingSize != output.Bounds.Size && !output.Bounds.IsEmpty)
        {
            output.ScrollBy(0, float.MaxValue);
            followingOffset = output.ScrollOffset.Y;
            followingSize = output.Bounds.Size;
        }
        if (follow && followingOffset is float previous && output.ScrollOffset.Y + 20 < previous && !output.Bounds.IsEmpty)
        {
            follow = false;
            followingOffset = null;
            UpdateCommands();
            RedrawRequested?.Invoke();
        }
        if (!follow) return;
        long now = Stopwatch.GetTimestamp();
        if (!force && lastOutputUpdate != 0 && Stopwatch.GetElapsedTime(lastOutputUpdate, now).TotalMilliseconds < 100) return;
        var (revision, text) = transcript.Read(transcriptRevision);
        if (text is null) return;
        transcriptRevision = revision;
        lastOutputUpdate = now;
        output.Text = EditorText.Clean(text, multiline: true);
        output.ScrollBy(0, float.MaxValue);
        followingOffset = output.ScrollOffset.Y;
        followingSize = output.Bounds.Size;
        RedrawRequested?.Invoke();
    }

    private void UpdateCommands()
    {
        bool idle = operation is null;
        open.Enabled = browseWorkspace.Enabled = configurationButton.Enabled = idle;
        refresh.Enabled = idle && workspace is not null;
        chooseVisible.Enabled = eligibleCount > 0;
        clearChoices.Enabled = model.ChosenCount > 0;
        clearResults.Enabled = idle && model.Tests.Any(test => model.Result(test.Key) is not null);
        runCurrent.Enabled = idle && inventoryKnown && model.Current is { } key &&
            rows.TryGetValue(key, out var current) && current.Item.CanChoose;
        runChosen.Enabled = idle && inventoryKnown && model.Tests.Any(test =>
            model.IsChosen(test.Key) && test.Eligible(interactive));
        runVisible.Enabled = idle && inventoryKnown && eligibleCount > 0;
        cancel.Enabled = operation is { } active && !active.Cancellation.IsCancellationRequested;
        followButton.Text!.Text = follow ? "Pause output" : "Follow output";
    }

    private void StopOperation()
    {
        if (operation is not { } active) return;
        active.Cancellation.Cancel();
        try { active.Worker.WaitAsync(TimeSpan.FromSeconds(6)).GetAwaiter().GetResult(); }
        catch (Exception error) { Console.Error.WriteLine($"Test Explorer shutdown: {error.Message}"); }
        if (active.Worker.IsCompleted) active.Cancellation.Dispose();
        else _ = active.Worker.ContinueWith(_ => active.Cancellation.Dispose(), TaskScheduler.Default);
    }
}
