using System.Text.Json;

namespace CrystalTestExplorer;

internal readonly record struct TestKey(string Repository, string Runner, string Id);
internal sealed record TestDescriptor(TestKey Key, string Name, string Configuration, string Readiness,
    string? Reason, string[] Labels)
{
    public bool Eligible(bool interactive) =>
        Readiness == "ready" && (interactive || !Labels.Contains("interactive", StringComparer.Ordinal));
}

internal sealed record TestResult(string Status, double? Seconds, string Report, bool PriorInventory = false);
internal sealed record TestBatch(string Repository, string Runner, TestKey[] Tests);

internal sealed class Inventory
{
    public IReadOnlyList<TestDescriptor> Tests { get; private set; } = [];
    private readonly HashSet<TestKey> chosen = [];
    private readonly Dictionary<TestKey, TestResult> results = [];
    public TestKey? Current { get; set; }
    public int ChosenCount => chosen.Count;
    public bool IsChosen(TestKey key) => chosen.Contains(key);
    public TestResult? Result(TestKey key) => results.GetValueOrDefault(key);
    public void ClearResults() => results.Clear();
    public void ClearChoices() => chosen.Clear();

    public void Replace(IReadOnlyList<TestDescriptor> next)
    {
        var keys = next.Select(test => test.Key).ToHashSet();
        chosen.IntersectWith(keys);
        foreach (var key in results.Keys.ToArray())
        {
            if (keys.Contains(key)) results[key] = results[key] with { PriorInventory = true };
            else results.Remove(key);
        }
        if (Current is { } current && !keys.Contains(current)) Current = null;
        Tests = next;
    }

    public void Reset()
    {
        Replace([]);
        ClearChoices();
        ClearResults();
    }

    public IEnumerable<TestDescriptor> Filter(string query, string? runner)
    {
        var terms = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return Tests.Where(test => (runner is null || test.Key.Runner == runner) &&
            terms.All(term => Matches(test, term)));
    }

    private bool Matches(TestDescriptor test, string term) =>
        term == "chosen:" ? IsChosen(test.Key) :
        term == "ready:" ? test.Readiness == "ready" :
        new[] { test.Name, test.Key.Repository, test.Key.Runner, test.Key.Id, Result(test.Key)?.Status ?? "" }
            .Concat(test.Labels).Any(value => value.Contains(term, StringComparison.OrdinalIgnoreCase));

    public void Choose(TestDescriptor test, bool interactive, bool value)
    {
        if (!value) chosen.Remove(test.Key);
        else if (test.Eligible(interactive)) chosen.Add(test.Key);
    }

    public TestBatch[] Snapshot(IEnumerable<TestDescriptor> scope, bool interactive) =>
        scope.Where(test => test.Eligible(interactive)).GroupBy(test => (test.Key.Repository, test.Key.Runner))
            .Select(group => new TestBatch(group.Key.Repository, group.Key.Runner,
                group.Select(test => test.Key).Distinct().ToArray())).ToArray();

    public void Apply(Report report, string path, IReadOnlyCollection<TestKey> requested)
    {
        var keys = requested.ToHashSet();
        foreach (var pair in report.Results)
            if (keys.Contains(pair.Key) || pair.Value.Status != "not-run")
                results[pair.Key] = new(pair.Value.Status, pair.Value.Seconds, path);
    }
}

internal sealed class Report
{
    public List<TestDescriptor> Tests { get; } = [];
    public Dictionary<TestKey, (string Status, double? Seconds)> Results { get; } = [];
    public List<string> Problems { get; } = [];
    public List<string> Output { get; } = [];
    public bool HasRunnerFailure { get; private set; }

    public static Report Read(Stream stream)
    {
        using var json = JsonDocument.Parse(stream);
        var result = new Report();
        var identities = new HashSet<TestKey>();
        var scopes = new HashSet<(string, string)>();
        foreach (var run in V1(json.RootElement).GetProperty("runs").EnumerateArray())
        {
            string repository = Required(run, "repository"), runner = Required(run, "runner");
            if (runner is not ("native" or "managed") || !scopes.Add((repository, runner)))
                throw new FormatException("Invalid or duplicate repository runner scope.");
            int exit = run.GetProperty("exitCode").GetInt32();
            var report = run.GetProperty("report");
            result.HasRunnerFailure |= exit != 0;
            int errorsBefore = result.Problems.Count;
            foreach (var error in report.GetProperty("errors").EnumerateArray())
                result.Problems.Add($"{repository} / {runner}: {error.GetString()}");
            // The dispatcher returns an errors-only object when a runner yields invalid JSON.
            if (!report.TryGetProperty("version", out _) && result.Problems.Count > errorsBefore) continue;
            foreach (var test in V1(report).GetProperty("tests").EnumerateArray())
            {
                var key = new TestKey(repository, runner, Required(test, "id"));
                if (!identities.Add(key)) throw new FormatException($"Duplicate test identity: {key}.");
                result.Tests.Add(new(key, Optional(test, "name") ?? key.Id, Required(test, "configuration"),
                    Required(test, "readiness"), Optional(test, "reason"),
                    test.GetProperty("labels").EnumerateArray().Select(label => label.GetString() ??
                        throw new FormatException("Expected a label.")).ToArray()));
            }
            foreach (var entry in report.GetProperty("results").EnumerateArray())
            {
                var key = new TestKey(repository, runner, Required(entry, "id"));
                if (!identities.Contains(key) || !result.Results.TryAdd(key, (Required(entry, "status"),
                        entry.TryGetProperty("durationSeconds", out var duration) ? duration.GetDouble() : null)))
                    throw new FormatException($"Unexpected result identity: {key}.");
            }
            foreach (var batch in report.GetProperty("executions").EnumerateArray())
            {
                foreach (string channel in new[] { "stdout", "stderr" })
                    if (!string.IsNullOrEmpty(Optional(batch, channel)))
                        result.Output.Add($"{repository} / {runner} · batch {channel}\n{Optional(batch, channel)}\n");
            }
            if (exit != 0 && !result.Results.Any(pair => pair.Key.Repository == repository &&
                pair.Key.Runner == runner && pair.Value.Status == "failed") &&
                !report.GetProperty("errors").EnumerateArray().Any())
                result.Problems.Add($"{repository} / {runner} exited with status {exit}.");
        }
        return result;
    }

    private static JsonElement V1(JsonElement value) =>
        value.GetProperty("version").GetInt32() == 1 ? value : throw new FormatException("Expected NewAge report version 1.");

    private static string Required(JsonElement value, string name) =>
        value.GetProperty(name).GetString() is { Length: > 0 } text ? text :
            throw new FormatException($"Missing {name}.");

    private static string? Optional(JsonElement value, string name) =>
        value.TryGetProperty(name, out var item) ? item.GetString() : null;
}
