using System.Drawing;
using System.Text.Json.Nodes;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using CrystalSkia.net;
using JWCEssentials.net.FileSystems;
using SkiaSharp;

namespace CrystalTestExplorer;

internal sealed partial class ExplorerPanel : ICrystalPanel
{
    private readonly Settings settings = Settings.Load();
    private readonly Inventory model = new();
    private readonly CrystalListSource source = new();
    private readonly CrystalList list;
    private readonly CrystalToolBar tools = new();
    private readonly List<CrystalButton> buttons = [];
    private readonly List<CrystalText> labels = [];
    private readonly List<CrystalImage> icons = [];
    private readonly AnsiSkiaRenderer renderer = new() { FontSize = 15 };
    private readonly CrystalTextEditor workspaceField, search, details, output;
    private readonly CrystalSplitter main, inspector;
    private readonly CrystalButton browseWorkspace, open, refresh, configurationButton, runnerButton, interactiveButton;
    private readonly CrystalButton runCurrent, runChosen, runVisible, cancel, followButton;
    private readonly CrystalButton chooseVisible, clearChoices, clearResults;
    private readonly LayoutParticipant header, footer, workspaceLayout, searchLayout;
    private readonly SKTypeface? interfaceTypeface = SKTypeface.FromFamilyName(Appearance.UiFamily);
    private readonly string? bash;
    private readonly CrystalPanelServices services;
    private bool pasting;
    private readonly Selection selection;
    private Workspace? workspace;
    private CrystalFilePicker? workspacePicker;
    private bool dismissWorkspacePicker;
    private string? chosenWorkspace;
    private string configuration, query, status = "Choose a NewAge workspace to begin.";
    private string? runner;
    private bool interactive, follow, updatingInventory, filterDirty, disposed, initialRefresh;
    private bool discoveryIncomplete, previousSearchCaret, previousWorkspaceCaret;
    private int visibleChosen, visibleCount, eligibleCount;
    private RectangleF headerBounds, footerBounds, workspaceBounds, searchBounds;

    public ExplorerPanel(CrystalPanelServices services, string? explicitWorkspace, string? bash)
    {
        this.bash = bash;
        this.services = services;
        configuration = settings.Configuration;
        query = settings.Query;
        follow = settings.Follow;

        workspaceField = Editor(services, false, false);
        search = Editor(services, false, false);
        search.Text = query;
        details = Editor(services, true, true);
        output = Editor(services, true, true);
        details.WordWrap = true;
        workspaceLayout = Fill("Workspace path", value => { workspaceBounds = value; workspaceField.Bounds = InsetLabel(value); });
        searchLayout = Fill("Search tests", value => { searchBounds = value; search.Bounds = InsetLabel(value); });
        header = Fill("Identity", value => headerBounds = value);
        footer = Fill("Status", value => footerBounds = value);

        selection = new Selection(this);
        list = new(source)
        {
            Selection = selection, Style = Appearance.List,
            Strategy = new LinearCollectionLayout(LayoutOrientation.Vertical, spacing: 1, unfulfilledExtent: 28)
        };
        list.CurrentItemChanged += CurrentChanged;
        list.DrawItemOverlay = DrawItemOverlay;
        list.ContextProvider = (item, at) => item is ICrystalListSelectable selectable &&
            byItem.TryGetValue(selectable, out var row)
            ? new(RowContext(row, at ?? new PointF(list.ItemBounds(item).Left, list.ItemBounds(item).Bottom))) : default;

        var detailPane = EditorPane("Test details", details);
        var outputPane = EditorPane("Execution output", output);
        inspector = new(detailPane, outputPane, LayoutOrientation.Vertical, .36f) { Style = Appearance.Split };
        main = new(new CrystalSplitter.Pane(list.Layout, list), new CrystalSplitter.Pane(inspector.Layout, inspector),
            ratio: .46f) { Style = Appearance.Split };
        RestoreSplit(main, settings.MainSplit);
        RestoreSplit(inspector, settings.OutputSplit);

        open = Command("Open workspace", OpenWorkspace);
        browseWorkspace = Command("Browse workspace", BrowseWorkspace);
        refresh = Command("Refresh", Refresh);
        configurationButton = Command(configuration, ChangeConfiguration);
        runnerButton = Command("Both runners", CycleRunner);
        interactiveButton = Command("Interactive off", ToggleInteractive);
        runCurrent = Command("Run current", () => RunScope("Current test", model.Tests.Where(test => test.Key == model.Current)));
        runChosen = Command("Run chosen", () => RunScope("Chosen tests", model.Tests.Where(test => model.IsChosen(test.Key))));
        runVisible = Command("Run visible", () => RunScope("Eligible visible tests", visible));
        cancel = Command("Cancel", Cancel);
        chooseVisible = Command("Choose visible", () => selection.ChooseVisible(visible));
        clearChoices = Command("Clear choices", selection.ClearSelection);
        clearResults = Command("Clear results", () => { model.ClearResults(); filterDirty = true; UpdateDetails(); });
        followButton = Command("Follow output", ToggleFollow);

        Host = new(new LayoutParticipant(Suggest, Arrange));
        Host.ContextFallbackProvider = (target, position) => target is CrystalTextEditor editor
            ? CrystalContextMenu.Text(editor, position, editor.Font) : null;
        Host.Bind(header, DrawHeader);
        Host.Bind(workspaceLayout, DrawWorkspace, workspaceField, workspaceField);
        Host.Bind(tools.Host);
        Host.Bind(searchLayout, DrawSearch, search, search);
        Host.Bind(main);
        Host.Bind(footer, DrawFooter);

        try
        {
            try { workspace = Workspace.Discover(explicitWorkspace, bash); }
            catch (InvalidOperationException) when (explicitWorkspace is null && settings.Workspace is not null)
            { workspace = Workspace.Discover(settings.Workspace, bash); }
            workspaceField.Text = workspace.Root;
            initialRefresh = true;
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException or IOException)
        {
            workspaceField.Text = explicitWorkspace ?? settings.Workspace ?? "";
            status = error.Message;
        }
        ApplyFilter();
        UpdateDetails();
    }

    public CrystalLayoutHost Host { get; }
    event Action? ICrystalInvalidation.LayoutChanged { add { } remove { } }
    public event Action? RedrawRequested;
    public void ShowStatus(string message) { status = message; RedrawRequested?.Invoke(); }

    private void BrowseWorkspace()
    {
        if (disposed || operation is not null || workspacePicker is not null) return;
        // Interpret the draft lexically; the picker discovers it on a worker.
        string initial = workspace?.Root ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        try
        {
            if (!string.IsNullOrWhiteSpace(workspaceField.Text))
                initial = Path.GetFullPath(workspaceField.Text, initial);
        }
        catch (Exception error) when (error is ArgumentException or IOException or NotSupportedException) { }
        var picker = new CrystalFilePicker(renderer, initial,
            new(FilePickerMode.Open) { EligibleEntries = FileEntryKind.Directory },
            copyText: services.WriteClipboard, readText: services.ReadClipboard);
        workspacePicker = picker;
        picker.SelectionAccepted += path => { chosenWorkspace = path; dismissWorkspacePicker = true; };
        picker.Cancelled += () => dismissWorkspacePicker = true;
        Host.Bind(picker.Layout, picker);
        Host.InvalidateLayout();
    }

    private void CloseWorkspacePicker()
    {
        if (workspacePicker is not { } picker) return;
        workspacePicker = null;
        Host.Unbind(picker.Layout);
        picker.Dispose();
        Host.InvalidateLayout();
    }

    private CrystalTextEditor Editor(CrystalPanelServices services, bool multiline, bool readOnly)
    {
        var editor = new CrystalTextEditor(RectangleF.Empty, renderer)
        {
            MultiLine = multiline, IsReadOnly = readOnly, Padding = new SizeF(6, 4),
            BackgroundColor = Appearance.ToColor(Appearance.Surface),
            TextColor = Appearance.ToColor(Appearance.Foreground),
            AccentColor = Appearance.ToColor(Appearance.Accent),
            SelectionColor = Appearance.ToColor(Appearance.Raised),
            WriteClipboardText = services.WriteClipboard
        };
        editor.ClipboardTextAvailable = () => CrystalContextMenu.HasPlainText(services.DiscoverClipboardFormats());
        if (!readOnly && services.ReadClipboard is { } read)
            editor.RequestClipboardText = () =>
            {
                if (pasting) return;
                pasting = true;
                var before = Snapshot();
                try
                {
                    if (read() is { } text && !disposed && editor.IsFocused && before == Snapshot())
                        editor.Paste(EditorText.Clean(text, multiline: false));
                }
                finally { pasting = false; }
                (long, string, int, int, int) Snapshot() =>
                    (editor.FocusVersion, editor.Text, editor.Caret, editor.SelectionStart, editor.SelectionLength);
            };
        return editor;
    }

    private CrystalSplitter.Pane EditorPane(string title, CrystalTextEditor editor)
    {
        RectangleF bounds = default;
        var layout = Fill(title, value =>
        {
            bounds = value;
            float label = Math.Min(30, value.Height);
            editor.Bounds = new RectangleF(value.X, value.Y + label, value.Width, value.Height - label);
        });
        return new(new LayoutChild(layout), canvas =>
        {
            PaintRegion(canvas, bounds, title);
            editor.OnDraw(canvas);
        }, editor, editor);
    }

    private CrystalButton Command(string title, Action action)
    {
        var label = new CrystalText(title, renderer)
        {
            SizeRange = new(new SizeF(0, 13), new SizeF(180, 16))
        };
        var icon = Appearance.CommandIcon(title);
        if (icon is not null) icons.Add(icon);
        var button = new CrystalButton(label, icon)
        {
            Style = title == "Run chosen" ? Appearance.Primary : Appearance.Button,
            Cursor = new StandardCrystalCursor(CrystalCursor.Hand),
            PermittedPresentations = ButtonPresentation.Text | ButtonPresentation.ImageAndText
        };
        button.Activated += _ => action();
        labels.Add(label);
        buttons.Add(button);
        tools.Add(button);
        return button;
    }

    private static LayoutParticipant Fill(string name, Action<RectangleF> arrange) =>
        new((owner, offer, _) => [new(owner, offer, name)],
            (plan, at) => arrange(new(at.X, at.Y, plan.Size.Width, plan.Size.Height)));

    private IEnumerable<LayoutProposition> Suggest(LayoutParticipant owner, (float Width, float Height) size,
        LayoutOrientation orientation)
    {
        if (workspacePicker is { } picker)
        {
            yield return new(owner, size, "Select workspace", orientation, [new(picker.Layout.Suggest(size).First(), (0, 0))]);
            yield break;
        }
        var slots = new List<LayoutSlot>();
        float top = 0;
        float footerHeight = Math.Min(54, size.Height / 5);
        float bodyLimit = size.Height - footerHeight;
        Add(header, Math.Min(50, bodyLimit / 4));
        Add(workspaceLayout, Math.Min(34, bodyLimit / 5));
        if (tools.Layout.Suggest((size.Width, Math.Min(170, Math.Max(0, bodyLimit - top) * .55f)),
                LayoutOrientation.Horizontal).FirstOrDefault() is { } toolbar)
        {
            slots.Add(new(toolbar, (0, top)));
            top += toolbar.Size.Height;
        }
        Add(searchLayout, Math.Min(37, Math.Max(0, bodyLimit - top) / 3));
        Add(main.Layout, Math.Max(0, bodyLimit - top));
        Add(footer, footerHeight);
        yield return new(owner, size, "Test Explorer", orientation, slots);

        void Add(ILayoutParticipant layout, float height)
        {
            if (height > 0 && layout.Suggest((size.Width, height)).FirstOrDefault() is { } plan)
                slots.Add(new(plan, (0, top)));
            top += height;
        }
    }

    private static void Arrange(LayoutProposition plan, (float X, float Y) at)
    {
        foreach (var slot in plan.Children)
            new LayoutPlacement(slot.Proposition, (at.X + slot.Offset.X, at.Y + slot.Offset.Y)).Arrange();
    }

    private static RectangleF InsetLabel(RectangleF area)
    {
        float labelWidth = Math.Min(95, area.Width / 3);
        return new(area.X + labelWidth, area.Y + 2, area.Width - labelWidth, Math.Max(0, area.Height - 5));
    }

    private static void RestoreSplit(CrystalSplitter splitter, JsonObject? state)
    {
        if (state is null) return;
        try { splitter.RestoreState(state); }
        catch (ArgumentException) { }
    }

    private void DrawHeader(SKCanvas canvas)
    {
        var area = headerBounds;
        Appearance.DrawEmblem(canvas, area.Left + 5, area.Top + 11);
        DrawText(canvas, "Crystal Test Explorer", area.Left + 37, area.Top + 27, 23, Appearance.Foreground, area.Right);
        DrawText(canvas, $"{configuration}  /  {workspace?.Root ?? "No active workspace"}", area.Left + 38, area.Top + 45, 11, Appearance.Secondary, area.Right);
    }

    private void DrawWorkspace(SKCanvas canvas)
    {
        DrawText(canvas, "Workspace", workspaceBounds.X, workspaceBounds.Y + 21, 14, Appearance.Secondary,
            workspaceField.Bounds.Left - 4);
        workspaceField.OnDraw(canvas);
    }

    private void DrawSearch(SKCanvas canvas)
    {
        DrawText(canvas, "Filter tests", searchBounds.X, searchBounds.Y + 21, 14, Appearance.Secondary,
            search.Bounds.Left - 4);
        search.OnDraw(canvas);
    }

    private void DrawFooter(SKCanvas canvas)
    {
        var area = footerBounds;
        string counts = $"{model.Tests.Count} discovered  ·  {visibleCount} visible  ·  {eligibleCount} eligible here  ·  " +
            $"{model.ChosenCount} chosen ({model.ChosenCount - visibleChosen} hidden)";
        DrawText(canvas, counts, area.Left + 2, area.Top + 18, 14, Appearance.Accent, area.Right);
        DrawText(canvas, status, area.Left + 2, area.Top + 39, 13, Appearance.Secondary, area.Right);
    }

    private void PaintRegion(SKCanvas canvas, RectangleF area, string title)
    {
        using var paint = new SKPaint { Color = Appearance.Surface };
        canvas.DrawRect(SKRect.Create(area.X, area.Y, area.Width, Math.Min(30, area.Height)), paint);
        DrawText(canvas, title, area.X + 10, area.Y + 20, 15, Appearance.Foreground, area.Right - 6);
    }

    private void DrawText(SKCanvas canvas, string value, float x, float baseline, float size, SKColor color, float right)
    {
        if (right <= x) return;
        using var font = new SKFont(interfaceTypeface ?? renderer.GetTypeface(renderer.FontFamily), size);
        if (!font.ContainsGlyphs("Aa")) font.Typeface = renderer.GetTypeface(renderer.FontFamily);
        using var paint = new SKPaint { IsAntialias = true, Color = color };
        using var restore = new SKAutoCanvasRestore(canvas, true);
        canvas.ClipRect(new SKRect(x, baseline - size * 1.4f, right, baseline + size * .5f));
        canvas.DrawText(value, x, baseline, font, paint);
    }

    public bool Handle(CrystalPanelKey key)
    {
        if (workspacePicker is not null) return false;
        if (!key.OtherModifiers && !key.Control && key.Key == KeyCode.F5) { Refresh(); return true; }
        if (!key.OtherModifiers && key.Control && (int)key.Key is 'f' or 'F' or 6) return Host.FocusChild(search);
        if (!key.OtherModifiers && key.Control && key.Key == KeyCode.Enter)
        { RunScope("Chosen tests", model.Tests.Where(test => model.IsChosen(test.Key))); return true; }
        if (!key.OtherModifiers && key.Control && key.Key is KeyCode.Up or KeyCode.Down &&
            !search.IsFocused && !workspaceField.IsFocused && !details.IsFocused && !output.IsFocused)
        {
            int current = Array.FindIndex(visible, test => test.Key == model.Current);
            int next = current < 0 ? (key.Key == KeyCode.Down ? 0 : visible.Length - 1) :
                current + (key.Key == KeyCode.Down ? 1 : -1);
            if ((uint)next < (uint)visible.Length)
            {
                var item = rows[visible[next].Key].Item;
                list.CurrentItem = item;
                list.Reveal(item);
            }
            return true;
        }
        if (!key.OtherModifiers && !key.Control && key.Key == KeyCode.Enter && workspaceField.IsFocused)
        { OpenWorkspace(); return true; }
        if (!key.OtherModifiers && !key.Control && key.Key == KeyCode.Escape && operation is not null) { Cancel(); return true; }
        if (!key.OtherModifiers && !key.Control && EditorText.PrintableKey((int)key.Key, OperatingSystem.IsWindows()) is { } text)
        {
            // CrystalPanelWindow exposes native key callbacks, without a composed text event.
            if (search.IsFocused) { search.TextInput(text); return true; }
            if (workspaceField.IsFocused) { workspaceField.TextInput(text); return true; }
        }
        return false;

    }

    public void AfterIdle()
    {
        if (disposed) return;
        if (dismissWorkspacePicker)
        {
            dismissWorkspacePicker = false;
            CloseWorkspacePicker();
            if (chosenWorkspace is { } path)
            {
                chosenWorkspace = null;
                workspaceField.Text = path;
                OpenWorkspace();
            }
        }
        if (workspacePicker is not null) return;
        if (initialRefresh) { initialRefresh = false; Refresh(); }
        if (search.Text != query) { query = search.Text; filterDirty = true; }
        if (filterDirty) ApplyFilter();
        PollOperation();
        if (search.CaretVisible != previousSearchCaret || workspaceField.CaretVisible != previousWorkspaceCaret)
        {
            previousSearchCaret = search.CaretVisible;
            previousWorkspaceCaret = workspaceField.CaretVisible;
            RedrawRequested?.Invoke();
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        try { new Settings(Workspace: workspace?.Root, Configuration: configuration, Query: query,
            Follow: follow, MainSplit: main.CaptureState(), OutputSplit: inspector.CaptureState()).Save(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { Console.Error.WriteLine($"Unable to save Test Explorer settings: {error.Message}"); }
        StopOperation();
        list.CurrentItemChanged -= CurrentChanged;
        CloseWorkspacePicker();
        Host.Dispose();
        main.Dispose();
        inspector.Dispose();
        list.Dispose();
        tools.Dispose();
        foreach (var button in buttons) button.Dispose();
        foreach (var label in labels) label.Dispose();
        foreach (var icon in icons) icon.Dispose();
        output.Dispose(); details.Dispose(); search.Dispose(); workspaceField.Dispose();
        interfaceTypeface?.Dispose();
    }
}
