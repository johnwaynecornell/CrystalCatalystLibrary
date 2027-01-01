using System.Diagnostics;
using System.Text;

namespace CrystalTestExplorer;

internal sealed record Workspace(string Root, string Bash)
{
    public static Workspace Discover(string? explicitRoot, string? explicitBash)
    {
        string? candidate = explicitRoot ?? Environment.GetEnvironmentVariable("NewAge");
        if (candidate is null)
            for (DirectoryInfo? dir = new(Environment.CurrentDirectory); dir is not null; dir = dir.Parent)
                if (IsWorkspace(dir.FullName)) { candidate = dir.FullName; break; }

        if (string.IsNullOrWhiteSpace(candidate) || !IsWorkspace(candidate))
            throw new InvalidOperationException("Enter a configured NewAge workspace or supply its root. Run the NewAge configure step if the workspace commands are missing.");
        return new(Path.GetFullPath(candidate), explicitBash ?? FindBash());
    }

    private static bool IsWorkspace(string root) =>
        File.Exists(Path.Combine(root, "in_this_context.sh")) &&
        File.Exists(Path.Combine(root, "bin", "newage_test_invoke.sh")) &&
        File.Exists(Path.Combine(root, "NewAgeRepo.lst"));

    private static string FindBash()
    {
        if (!OperatingSystem.IsWindows()) return "bash";
        string gitBash = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Git", "bin", "bash.exe");
        if (File.Exists(gitBash)) return gitBash;
        throw new InvalidOperationException("Supply --bash with the path to Git Bash's bash.exe.");
    }

    // Copy a shell command using the same dispatcher arguments as execution.
    // Run from the accepted workspace root in Bash (Git Bash on Windows).
    public string CliInvocation(string configuration, TestBatch batch, bool interactive) =>
        "NewAge=\"$PWD\" bash bin/newage_test_invoke.sh " + string.Join(" ", Command(configuration, batch, interactive)
            .ArgumentList.Skip(3).Select(Quote));

    private static string Quote(string value) => "'" + value.Replace("'", "'\"'\"'") + "'";

    public ProcessStartInfo Command(string configuration, TestBatch? batch, bool interactive)
    {
        var start = new ProcessStartInfo(Bash)
        {
            WorkingDirectory = Root, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        // The context wrapper writes a banner to stdout. The runner prepares its own lane
        // on stderr, leaving stdout exclusively for the report.
        string[] arguments = ["-c", "export NewAge=\"$PWD\"; exec bash bin/newage_test_invoke.sh \"$@\"",
            "crystal-test-explorer", batch?.Runner ?? "coordinated", batch?.Repository ?? "all",
            configuration, "--json"];
        foreach (var arg in arguments) start.ArgumentList.Add(arg);
        if (batch is null) start.ArgumentList.Add("--list");
        else
        {
            if (interactive) start.ArgumentList.Add("--include-interactive");
            foreach (var test in batch.Tests)
            {
                start.ArgumentList.Add("--select");
                start.ArgumentList.Add(test.Id);
            }
        }
        return start;
    }
}

internal sealed class OutputBuffer
{
    internal const int Limit = 96 * 1024;
    private readonly StringBuilder buffer = new();
    private long revision;
    private bool clipped;

    public void Append(string text)
    {
        lock (buffer)
        {
            if (text.Length > Limit) { text = text[^Limit..]; buffer.Clear(); clipped = true; }
            buffer.Append(text);
            if (buffer.Length > Limit) { buffer.Remove(0, buffer.Length - Limit); clipped = true; }
            revision++;
        }
    }

    public (long Revision, string? Text) Read(long previous)
    {
        lock (buffer)
            return revision == previous ? (revision, null) :
                (revision, (clipped ? "[Earlier display output omitted]\n" : "") + buffer);
    }
}

internal sealed record CommandResult(int ExitCode, string ReportPath, Report? Report, string? Error, bool Interrupted);

internal static class NewAgeCommand
{
    public static async Task<CommandResult> Run(ProcessStartInfo command, string reportPath, OutputBuffer output,
        CancellationToken cancellation)
    {
        await using var reportFile = new FileStream(reportPath, FileMode.CreateNew, FileAccess.ReadWrite,
            FileShare.Read, 8192, FileOptions.Asynchronous);
        using var process = new Process { StartInfo = command };
        try
        {
            if (cancellation.IsCancellationRequested)
                return new(-1, reportPath, null, null, true);
            if (!process.Start()) throw new InvalidOperationException("NewAge did not start.");
            // With no console, Windows can leave inherited stdin invalid for the runner's child processes.
            // Give the dispatcher a valid handle and signal EOF because Explorer supplies no input.
            if (command.RedirectStandardInput) process.StandardInput.Close();
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return new(-1, reportPath, null, error.Message, false);
        }

        using var draining = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        Task stdout = process.StandardOutput.BaseStream.CopyToAsync(reportFile, draining.Token);
        Task stderr = Drain(process.StandardError, output, draining.Token);
        var pending = new List<Task> { stdout, stderr, process.WaitForExitAsync(draining.Token) };
        try
        {
            while (pending.Count != 0)
            {
                Task finished = await Task.WhenAny(pending);
                await finished;
                pending.Remove(finished);
            }
        }
        catch (Exception failure) when (failure is OperationCanceledException or IOException)
        {
            draining.Cancel();
            bool cancelled = cancellation.IsCancellationRequested;
            string? error = cancelled ? null : failure.Message;
            try
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            }
            catch (Exception termination) when (termination is InvalidOperationException or
                System.ComponentModel.Win32Exception or TimeoutException or AggregateException)
            {
                error = string.Join(" · ", new[] { error, termination.Message }.OfType<string>());
            }
            try { await Task.WhenAll(pending); }
            catch (Exception readError) when (readError is IOException or OperationCanceledException) { }
            return new(-1, reportPath, null, error, cancelled);
        }

        bool interrupted = process.ExitCode == 130;
        try
        {
            if (reportFile.Length > 64 * 1024 * 1024)
                throw new FormatException("Report exceeds the 64 MiB inspection limit. The original file was retained.");
            reportFile.Position = 0;
            return new(process.ExitCode, reportPath, Report.Read(reportFile), null, interrupted);
        }
        catch (Exception error) when (error is System.Text.Json.JsonException or FormatException or
            InvalidOperationException or KeyNotFoundException or OverflowException)
        {
            return new(process.ExitCode, reportPath, null, $"Invalid NewAge report: {error.Message}", interrupted);
        }
    }

    private static async Task Drain(StreamReader stream, OutputBuffer output, CancellationToken cancellation)
    {
        char[] chars = new char[4096];
        while (true)
        {
            int count = await stream.ReadAsync(chars.AsMemory(), cancellation);
            if (count == 0) return;
            output.Append(new string(chars, 0, count));
        }
    }
}
