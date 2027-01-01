using System.Diagnostics;
using System.Text;
using Xunit;

namespace CrystalTestExplorer.Tests;

public sealed class ExplorerTests
{
    private const string Example = """
        {"version":1,"runs":[
          {"repository":"Repo A","runner":"native","exitCode":0,"report":{"version":1,"errors":[],
            "tests":[{"id":"native:.:check","name":"check","configuration":"Debug","readiness":"ready","labels":[]}],
            "results":[{"id":"native:.:check","status":"passed","durationSeconds":0.125}],
            "executions":[{"stdout":"suite log","stderr":"diagnostic"}]}},
          {"repository":"Repo B","runner":"native","exitCode":1,"report":{"version":1,"errors":["CTest unavailable"],
            "tests":[],"results":[],"executions":[]}}
        ]}
        """;

    [Fact]
    public void ReportKeepsCompositeIdentityAndDistinguishesInfrastructureErrors()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(Example));
        var report = Report.Read(stream);
        var test = Assert.Single(report.Tests);
        Assert.Equal(new TestKey("Repo A", "native", "native:.:check"), test.Key);
        Assert.Equal(("passed", .125), report.Results[test.Key]);
        Assert.Contains("CTest unavailable", Assert.Single(report.Problems));
        Assert.Contains(report.Output, entry => entry.Contains("batch stderr\ndiagnostic", StringComparison.Ordinal));
    }

    [Fact]
    public void DispatchErrorsOnlyAndInvalidReportsAreHandledSeparately()
    {
        using var fixture = new MemoryStream("""{"version":1,"runs":[{"repository":"Repo","runner":"managed","exitCode":1,"report":{"errors":["Runner produced no JSON report."]}}]}"""u8.ToArray());
        var report = Report.Read(fixture);
        Assert.Empty(report.Tests);
        Assert.Empty(report.Results);
        Assert.Single(report.Problems);
        using var invalid = new MemoryStream("""{"version":2,"runs":[]}"""u8.ToArray());
        Assert.Throws<FormatException>(() => Report.Read(invalid));
    }

    [Fact]
    public void RefreshRetainsChoicesAndCurrentByIdentityThenSeparatesWorkspaceState()
    {
        var model = new Inventory();
        var first = Test("Repo A", "native", "native:.:check");
        var other = Test("Repo B", "managed", "managed:check");
        model.Replace([first, other]);
        model.Choose(first, false, true);
        model.Current = first.Key;
        var renamed = first with { Name = "Renamed" };
        model.Replace([other, renamed]);
        Assert.Equal(first.Key, model.Current);
        Assert.True(model.IsChosen(renamed.Key));
        Assert.Single(model.Filter("Renamed Repo native", "native"));
        Assert.Single(model.Filter("chosen:", null));
        Assert.Empty(model.Filter("Renamed", "managed"));
        Assert.Equal(1, model.ChosenCount - model.Filter("Repo B", null).Count(test => model.IsChosen(test.Key)));
        model.Reset();
        Assert.Empty(model.Tests);
        Assert.Equal(0, model.ChosenCount);
        Assert.Null(model.Current);
    }

    [Fact]
    public void SnapshotFiltersEligibilityAndPreservesRepeatedIdsAcrossScopes()
    {
        var model = new Inventory();
        var a = Test("Repo A", "managed", "managed:check");
        var b = Test("Repo B", "managed", "managed:check");
        var interactive = Test("Repo A", "native", "native:.:desktop") with { Labels = ["interactive"] };
        var missing = a with { Key = new("Repo A", "managed", "managed:missing"), Readiness = "unavailable" };
        model.Replace([a, b, interactive, missing]);
        model.Choose(interactive, false, true);
        model.Choose(missing, true, true);
        Assert.Equal(0, model.ChosenCount);
        var plan = model.Snapshot(model.Tests, false);
        Assert.Equal(new[] { a.Key, b.Key }, plan.SelectMany(batch => batch.Tests));
        Assert.Equal(3, model.Snapshot(model.Tests, true).Length);
        model.Replace([]);
        Assert.Equal(2, plan.Length);
    }

    [Fact]
    public void ResultAssociationMarksPreviousInventoryAndDropsRemovedIdentities()
    {
        var model = new Inventory();
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(Example));
        var report = Report.Read(stream);
        var test = Assert.Single(report.Tests);
        model.Replace([test]);
        model.Apply(report, "run.json", [test.Key]);
        Assert.False(model.Result(test.Key)!.PriorInventory);
        model.Replace([test]);
        Assert.True(model.Result(test.Key)!.PriorInventory);
        model.Replace([]);
        Assert.Null(model.Result(test.Key));
    }

    [Fact]
    public void WorkspacePassesPathsRepositoriesAndSelectionsAsSeparateArguments()
    {
        var workspace = new Workspace(Path.GetFullPath("workspace with spaces"), "isolated bash");
        var key = new TestKey("Repo B", "native", "native:.:test with spaces");
        var info = workspace.Command("Release", new(key.Repository, key.Runner, [key]), interactive: false);
        Assert.Equal(workspace.Root, info.WorkingDirectory);
        Assert.Equal("isolated bash", info.FileName);
        Assert.True(info.RedirectStandardInput);
        Assert.True(info.RedirectStandardOutput);
        Assert.True(info.RedirectStandardError);
        Assert.Equal(new[] { "native", "Repo B", "Release", "--json", "--select", key.Id }, info.ArgumentList.Skip(3));
        Assert.Contains("--list", workspace.Command("Debug", null, false).ArgumentList);
        Assert.Equal("NewAge=\"$PWD\" bash bin/newage_test_invoke.sh 'native' 'Repo B' 'Release' '--json' '--select' 'native:.:test with spaces'",
            workspace.CliInvocation("Release", new(key.Repository, key.Runner, [key]), false));
        var quoted = key with { Id = "native:.:it's a test" };
        Assert.EndsWith("""'native:.:it'"'"'s a test'""",
            workspace.CliInvocation("Release", new(key.Repository, key.Runner, [quoted]), true));
    }

    [Fact]
    public async Task DispatcherChildReceivesEndOfInputWithoutAConsole()
    {
        string bash = OperatingSystem.IsWindows() ?
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Git", "bin", "bash.exe") :
            "/bin/bash";
        if (!File.Exists(bash)) return;

        using var directory = new Scratch();
        string bin = Directory.CreateDirectory(Path.Combine(directory.Path, "bin")).FullName;
        await File.WriteAllTextAsync(Path.Combine(bin, "newage_test_invoke.sh"), """
            exec bash -c 'true <&0 || exit 9; if IFS= read -r input; then exit 8; fi; cat "report fixture.json"'
            """);
        await File.WriteAllTextAsync(Path.Combine(directory.Path, "report fixture.json"), Example);

        var command = new Workspace(directory.Path, bash).Command("Debug", null, false);
        // Solution-level test runs can start several test hosts concurrently.
        // Allow Git Bash and its child processes time to start on a loaded Windows VM.
        TimeSpan limit = TimeSpan.FromSeconds(60);
        using var timeout = new CancellationTokenSource(limit);
        var output = new OutputBuffer();
        var result = await NewAgeCommand.Run(command, directory.Report, output, timeout.Token);
        string details = $"ExitCode={result.ExitCode}; Interrupted={result.Interrupted}; " +
            $"Report={(result.Report is null ? "missing" : "present")}; Error={result.Error ?? "(none)"}; " +
            $"stderr: {output.Read(0).Text ?? "(empty)"}";
        Assert.False(result.Interrupted && timeout.IsCancellationRequested,
            $"Dispatcher timed out after {limit.TotalSeconds} seconds. {details}");
        Assert.True(result is { ExitCode: 0, Report: not null, Error: null, Interrupted: false },
            $"Dispatcher failed to receive EOF and return a valid report. {details}");
    }

    [Fact]
    public async Task StartupErrorIsReportedWithoutInventingResults()
    {
        using var directory = new Scratch();
        var command = new ProcessStartInfo(Path.Combine(directory.Path, "missing-program")) { UseShellExecute = false };
        var result = await NewAgeCommand.Run(command, directory.Report, new(), CancellationToken.None);
        Assert.NotNull(result.Error);
        Assert.Null(result.Report);
        Assert.False(result.Interrupted);
    }

    [Fact]
    public async Task FixturePreservesNonzeroReportAndDrainsVerboseDiagnosticStream()
    {
        if (OperatingSystem.IsWindows()) return;
        using var directory = new Scratch();
        await File.WriteAllTextAsync(Path.Combine(directory.Path, "report fixture.json"), Example);
        var command = Shell(directory, """
            head -c 120000 /dev/zero | tr '\000' x >&2
            printf '\nlast diagnostic\n' >&2
            cat 'report fixture.json'
            exit 7
            """);
        var output = new OutputBuffer();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var result = await NewAgeCommand.Run(command, directory.Report, output, timeout.Token);
        Assert.Equal(7, result.ExitCode);
        Assert.NotNull(result.Report);
        Assert.Equal(Example, await File.ReadAllTextAsync(directory.Report));
        string text = output.Read(0).Text!;
        Assert.StartsWith("[Earlier display output omitted]", text);
        Assert.EndsWith("last diagnostic\n", text);
    }

    [Fact]
    public async Task CancellationInterruptsRunningDispatcherWithoutInventingResults()
    {
        if (OperatingSystem.IsWindows()) return;
        using var directory = new Scratch();
        var output = new OutputBuffer();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var task = NewAgeCommand.Run(Shell(directory, "echo started >&2; sleep 30 & wait"), directory.Report,
            output, cancellation.Token);
        while (output.Read(0).Text is null && !task.IsCompleted) await Task.Delay(20, cancellation.Token);
        Assert.Contains("started", output.Read(0).Text);
        await cancellation.CancelAsync();
        var result = await task.WaitAsync(TimeSpan.FromSeconds(8));
        Assert.True(result.Interrupted);
        Assert.Null(result.Report);
        Assert.Null(result.Error);
    }

    [Fact]
    public void PrintableKeysAndPastedDiagnosticsUseEditorSafeText()
    {
        Assert.Equal("A", EditorText.PrintableKey('A', windows: false));
        Assert.Equal("Ω", EditorText.PrintableKey(0x010003A9, windows: false));
        Assert.Equal("Ω", EditorText.PrintableKey('Ω', windows: true));
        Assert.Null(EditorText.PrintableKey(0xFF0D, windows: false));
        Assert.Null(EditorText.PrintableKey(0x1b, windows: true));
        Assert.Equal("first second last", EditorText.Clean("first\r\nsecond\u2028last", multiline: false));
        Assert.Equal("first\nsecond\nlast", EditorText.Clean("first\r\nsecond\u2029last\0", multiline: true));
    }

    private static TestDescriptor Test(string repository, string runner, string id) =>
        new(new(repository, runner, id), id, "Debug", "ready", null, []);

    private static ProcessStartInfo Shell(Scratch directory, string script)
    {
        var info = new ProcessStartInfo("/bin/bash")
        {
            WorkingDirectory = directory.Path, RedirectStandardOutput = true, RedirectStandardError = true
        };
        info.ArgumentList.Add("-c");
        info.ArgumentList.Add(script);
        return info;
    }

    private sealed class Scratch : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("Explorer fixture ").FullName;
        public string Report => System.IO.Path.Combine(Path, "raw report.json");
        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
