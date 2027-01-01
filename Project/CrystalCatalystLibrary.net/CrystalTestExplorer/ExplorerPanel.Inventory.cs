using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using CrystalSkia.net;
using SkiaSharp;

namespace CrystalTestExplorer;

internal sealed partial class ExplorerPanel
{
    private sealed class Row
    {
        public TestDescriptor Descriptor { get; set; }
        public CrystalListSelectableItem Item { get; }

        public Row(ExplorerPanel panel, TestDescriptor descriptor)
        {
            Descriptor = descriptor;
            Item = CrystalListItem.CreateSelectable(LayoutFulfillment.FixedHeight(42),
                () => Descriptor.Eligible(panel.interactive),
                () => new RowPresentation(panel, this),
                presentation => new(presentation.Host.Layout, presentation.Host.OnDraw, presentation.Host, presentation.Host),
                presentation => presentation.Dispose());
        }
    }

    private readonly Dictionary<TestKey, Row> rows = [];
    private readonly Dictionary<ICrystalListSelectable, Row> byItem = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<(string, string), CrystalListItem> headings = [];
    private TestDescriptor[] visible = [];

    private void ReplaceInventory(IReadOnlyList<TestDescriptor> tests)
    {
        model.Replace(tests);
        var retained = tests.Select(test => test.Key).ToHashSet();
        foreach (var key in rows.Keys.Where(key => !retained.Contains(key)).ToArray())
        {
            byItem.Remove(rows[key].Item);
            rows.Remove(key);
        }
        foreach (var test in tests)
        {
            if (rows.TryGetValue(test.Key, out var existing)) { existing.Descriptor = test; continue; }
            var row = new Row(this, test);
            rows.Add(test.Key, row);
            byItem.Add(row.Item, row);
        }
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        filterDirty = false;
        visible = model.Filter(query, runner).ToArray();
        visibleCount = visible.Length;
        UpdateCounts();
        var members = new List<ICrystalListItem>();
        foreach (var group in visible.GroupBy(test => (test.Key.Repository, test.Key.Runner)))
        {
            if (!headings.TryGetValue(group.Key, out var heading))
            {
                RectangleF bounds = default;
                var key = group.Key;
                heading = CrystalListItem.Borrow(LayoutFulfillment.FixedHeight(29),
                    new CrystalPresentation(Fill("Group heading", value => bounds = value), canvas =>
                    {
                        using var paint = new SKPaint { Color = Appearance.Raised };
                        canvas.DrawRect(SKRect.Create(bounds.X, bounds.Y, bounds.Width, bounds.Height), paint);
                        DrawText(canvas, $"{key.Repository}  /  {key.Runner}", bounds.X + 9, bounds.Y + 19,
                            14, Appearance.Foreground, bounds.Right - 5);
                    }));
                headings.Add(key, heading);
            }
            members.Add(heading);
            members.AddRange(group.Select(test => rows[test.Key].Item));
        }
        if (members.Count == 0)
        {
            RectangleF bounds = default;
            members.Add(CrystalListItem.Borrow(LayoutFulfillment.FixedHeight(42),
                new CrystalPresentation(Fill("Empty inventory", value => bounds = value), canvas =>
                    DrawText(canvas, model.Tests.Count > 0 ? "No tests match these filters." :
                            operation is not null ? "Discovering tests…" :
                            discoveryIncomplete ? "Discovery incomplete. See Execution output." :
                            workspace is null ? "Open a configured NewAge workspace." : "No registered tests loaded.",
                        bounds.X + 9, bounds.Y + 24, 14, Appearance.Secondary, bounds.Right - 5))));
        }

        updatingInventory = true;
        try
        {
            source.ReplaceAll(members);
            if (model.Current is { } key && visible.Any(test => test.Key == key)) list.CurrentItem = rows[key].Item;
        }
        finally { updatingInventory = false; }
        UpdateDetails();
        UpdateCommands();
    }

    private void CurrentChanged()
    {
        if (updatingInventory) return;
        model.Current = list.CurrentItem is ICrystalListSelectable item && byItem.TryGetValue(item, out var row)
            ? row.Descriptor.Key : null;
        UpdateDetails();
        UpdateCommands();
    }

    private void UpdateDetails()
    {
        string text = "Select a test row to inspect its registration and latest result.";
        if (model.Current is { } key && rows.TryGetValue(key, out var row))
        {
            var test = row.Descriptor;
            var result = model.Result(key);
            string statusText = result is null ? "No result in this session" :
                result.Status + (result.Seconds is { } seconds ? $" · {seconds:0.###} s" : "");
            string eligibility = test.Eligible(interactive) ? "Eligible" : "Excluded";
            string labelsText = test.Labels.Length == 0 ? "None reported" : string.Join(", ", test.Labels);
            text = $"""
                {test.Name}
                Result: {statusText}
                Selection: {(model.IsChosen(key) ? "Chosen" : "Unchosen")}

                Repository: {key.Repository}
                Runner: {key.Runner} · {test.Configuration}
                Identity: {key.Id}
                Labels: {labelsText}
                Readiness: {test.Readiness} · {eligibility}
                {test.Reason ?? (test.Labels.Contains("interactive") ? "Interactive registration" : "")}
                """;
            if (!visible.Any(entry => entry.Key == key)) text += "\nHidden by the active filter.";
            if (result is not null) text += (result.PriorInventory ? "\nResult predates the latest inventory refresh." : "") +
                $"\n\nBatch report (shared output):\n{result.Report}";
        }
        text = EditorText.Clean(text, multiline: true);
        if (details.Text != text)
        {
            details.Text = text;
            details.ScrollBy(-float.MaxValue, -float.MaxValue);
        }
        RedrawRequested?.Invoke();
    }

    private void UpdateCounts()
    {
        visibleChosen = visible.Count(test => model.IsChosen(test.Key));
        eligibleCount = visible.Count(test => test.Eligible(interactive));
    }

    private void SelectionChanged()
    {
        UpdateCounts();
        if (query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Contains("chosen:", StringComparer.Ordinal))
            filterDirty = true;
        UpdateDetails();
        UpdateCommands();
    }

    private CrystalContextRequest RowContext(Row row, PointF anchor)
    {
        var key = row.Descriptor.Key;
        var owner = workspace;
        var lane = configuration;
        bool Current() => !disposed && workspace == owner && configuration == lane &&
            rows.TryGetValue(key, out var current) && ReferenceEquals(current, row) &&
            source.Items.Contains(row.Item);
        bool Runnable() => Current() && owner is not null && operation is null && inventoryKnown &&
            row.Descriptor.Eligible(interactive);
        bool wasChosen = model.IsChosen(key);
        return CrystalContextMenu.Create(anchor, row.Descriptor.Name,
        [
            new("Run this test suite", () => RunScope("Context test", [row.Descriptor]), Runnable),
            new(wasChosen ? "Remove from chosen" : "Add to chosen",
                () => { if (wasChosen) selection.UnChoose(row.Item); else selection.Choose(row.Item); },
                () => Current() && model.IsChosen(key) == wasChosen && (row.Item.CanChoose || wasChosen)),
            new("Copy test identifier", () => services.WriteClipboard?.Invoke(key.Id),
                () => Current() && services.WriteClipboard is not null) { SeparatorBefore = true },
            new("Copy NewAge CLI invocation", () => services.WriteClipboard?.Invoke(
                    owner!.CliInvocation(lane, new(key.Repository, key.Runner, [key]), interactive)),
                () => Current() && owner is not null && services.WriteClipboard is not null)
        ], details.Font) with { IsCurrent = Current };
    }

    private void DrawItemOverlay(SKCanvas canvas, CrystalListItemVisual visual)
    {
        if (!visual.IsCurrent) return;
        using var paint = new SKPaint { Color = Appearance.Accent, Style = SKPaintStyle.Stroke };
        var bounds = visual.Allocation;
        bounds.Inflate(-.5f, -.5f);
        canvas.DrawRoundRect(bounds, 4, 4, paint);
    }

    private sealed class Selection(ExplorerPanel panel) : ICrystalListSelection
    {
        public event Action? SelectionChanged;
        public IEnumerable<ICrystalListSelectable> Selections =>
            panel.rows.Values.Where(row => panel.model.IsChosen(row.Descriptor.Key)).Select(row => row.Item).ToArray();

        public bool IsChosen(ICrystalListSelectable item) =>
            panel.byItem.TryGetValue(item, out var row) && panel.model.IsChosen(row.Descriptor.Key);

        public void Choose(ICrystalListSelectable item) => Set(item, true);
        public void UnChoose(ICrystalListSelectable item) => Set(item, false);
        public void ToggleChoose(ICrystalListSelectable item) => Set(item, !IsChosen(item));
        private void Set(ICrystalListSelectable item, bool value)
        {
            if (!panel.byItem.TryGetValue(item, out var row)) return;
            bool before = panel.model.IsChosen(row.Descriptor.Key);
            panel.model.Choose(row.Descriptor, panel.interactive, value);
            if (before != IsChosen(item)) Publish();
        }

        public void ChooseVisible(IEnumerable<TestDescriptor> tests)
        {
            int before = panel.model.ChosenCount;
            foreach (var test in tests) panel.model.Choose(test, panel.interactive, true);
            if (before != panel.model.ChosenCount) Publish();
        }

        public void ClearSelection()
        {
            if (panel.model.ChosenCount == 0) return;
            panel.model.ClearChoices();
            Publish();
        }

        private void Publish() { panel.SelectionChanged(); SelectionChanged?.Invoke(); }
    }

    private sealed class RowPresentation : IDisposable
    {
        private readonly ExplorerPanel panel;
        private readonly Row row;
        private readonly CrystalButton choice;
        private readonly LayoutParticipant content, buttonLayout;
        private RectangleF bounds;

        public RowPresentation(ExplorerPanel panel, Row row)
        {
            this.panel = panel;
            this.row = row;
            choice = new() { DrawFrame = DrawChoice, Cursor = new StandardCrystalCursor(CrystalCursor.Hand) };
            choice.Activated += _ => panel.list.ToggleChoose(row.Item);
            content = Fill("Row text", value => bounds = value);
            buttonLayout = Fill("Choice", value => choice.Bounds = value);
            Host = new(new LayoutParticipant(Suggest, Arrange));
            Host.ContextMenuProvider = at => panel.RowContext(row, at ?? new PointF(0, bounds.Bottom));
            Host.Bind(content, DrawRow);
            Host.Bind(buttonLayout, choice.OnDraw, choice, choice);
        }

        public CrystalLayoutHost Host { get; }

        private IEnumerable<LayoutProposition> Suggest(LayoutParticipant owner, (float Width, float Height) size,
            LayoutOrientation orientation)
        {
            var slots = new List<LayoutSlot> { new(content.Suggest(size).First(), (0, 0)) };
            float width = Math.Min(30, size.Width);
            float height = Math.Min(30, size.Height);
            if (width > 0 && height > 0)
                slots.Add(new(buttonLayout.Suggest((width, height)).First(),
                    (0, (size.Height - height) / 2)));
            yield return new(owner, size, "Test row", orientation, slots);
        }

        private void DrawChoice(SKCanvas canvas, CrystalButton button)
        {
            var area = button.Bounds;
            if (area.Width < 14 || area.Height < 14) return;
            float x = area.X + area.Width / 2, y = area.Y + area.Height / 2;
            using var paint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.5f };
            paint.Color = !row.Item.CanChoose ? Appearance.Border :
                button.IsHovered || button.IsPressed ? Appearance.Accent : Appearance.Secondary;
            canvas.DrawCircle(x, y, 6, paint);
            if (panel.selection.IsChosen(row.Item))
            {
                paint.Color = Appearance.Accent;
                paint.Style = SKPaintStyle.Fill;
                canvas.DrawCircle(x, y, 3.5f, paint);
            }
            if (button.IsFocused)
            {
                paint.Style = SKPaintStyle.Stroke;
                paint.Color = Appearance.Accent;
                canvas.DrawRoundRect(SKRect.Create(area.X + 2, area.Y + 2, area.Width - 4, area.Height - 4), 5, 5, paint);
            }
        }

        private void DrawRow(SKCanvas canvas)
        {
            var test = row.Descriptor;
            string state = panel.scheduled.Contains(test.Key) ? "Scheduled" :
                panel.model.Result(test.Key)?.Status ?? (test.Readiness == "ready" ?
                    row.Item.CanChoose ? "Ready" : "Interactive" : "Unavailable");
            var color = state switch
            {
                "passed" => Appearance.Success, "failed" => Appearance.Failure,
                "Scheduled" or "Interactive" => Appearance.Warning, _ => Appearance.Secondary
            };
            panel.DrawText(canvas, test.Name, bounds.X + 34, bounds.Y + 17, 15,
                Appearance.Foreground, bounds.Right - 4);
            panel.DrawText(canvas, state, bounds.X + 34, bounds.Y + 34, 12, color, bounds.Right - 4);
        }

        public void Dispose() { Host.Dispose(); choice.Dispose(); }
    }
}
