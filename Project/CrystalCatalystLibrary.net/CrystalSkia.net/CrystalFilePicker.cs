using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using JWCEssentials.net.FileSystems;
using SkiaSharp;

namespace CrystalSkia.net;

/// <summary>Embedded file selection, not a file operation. Owns its navigation, controls and
/// discovery requests; borrows the renderer and filesystem. All presentation updates occur in Poll.</summary>
public sealed class CrystalFilePicker : ICrystalSkia, ICrystalInteractionTarget, ICrystalInvalidation,
    ICrystalLayoutScope, ICrystalContextTarget, ICrystalCursor, IDisposable
{
    private readonly IFileSystem fs;
    private readonly FileSystemNavigation navigation;
    private readonly CrystalTreeSource<FileSystemEntry> forest = new();
    private readonly CrystalListSource contentsSource = new();
    private Dictionary<ICrystalListItem, FileSystemEntry> entries = new();
    private DirectorySnapshot? publishedDirectory;
    private FileSystemEntry? notifiedEntry;
    private bool publishingContents;
    private sealed record Discovery(IReadOnlyList<FileSystemEntry>? Entries, string? Error = null);
    private readonly Dictionary<CrystalTreeNode<FileSystemEntry>, Task<Discovery>> discoveries = new();
    private readonly Dictionary<CrystalTreeNode<FileSystemEntry>, IReadOnlyList<FileSystemEntry>> discovered = new();
    private readonly HashSet<string> acceptedAncestors;
    private readonly CancellationTokenSource lifetime = new();
    private readonly Task<IReadOnlyList<string>> roots;
    private readonly List<IDisposable> owned = [];
    private readonly CrystalLayoutHost host;
    private readonly CrystalTextEditor location, filename;
    private readonly CrystalText status, treeLabel, hiddenLabel, acceptLabel, locationLabel, nameLabel;
    private readonly CrystalButton[] toolbar;
    private readonly CrystalButton accept, cancel;
    private readonly ILayoutParticipant locationLayout, nameLayout;
    private readonly SKFont font;
    private Task<NavigationResult>? pending;
    private Task<FileSelectionResult>? selection;
    private bool rootPublished, synchronizing, disposed, showTree = true, showHidden, syncPath;
    private FileSelectionOptions options;
    private long selectionGeneration, pendingSelectionGeneration;
    private float measuredIndent;

    public CrystalFilePicker(AnsiSkiaRenderer renderer, string initialDirectory, FileSelectionOptions options,
        IFileSystem? fileSystem = null, Action<string>? copyText = null, Func<string?>? readText = null)
    {
        fs = fileSystem ?? new FileSystem();
        acceptedAncestors = new(fs.PathComparer);
        this.options = options;
        navigation = new(fs, initialDirectory);
        CopyText = copyText;
        font = renderer.GetFont(renderer.GetTypeface(renderer.FontFamily), 15, false, false);
        Tree = new(forest, node => MakeRow(node.Value));
        Contents = new(contentsSource) { ActivateOnDoubleClick = true };
        Splitter = new(new CrystalSplitter.Pane(Tree.Layout, Tree), new CrystalSplitter.Pane(Contents.Layout, Contents), ratio: .32f);
        Tree.ProjectionChanged += UpdateTreeWidth;
        Tree.ExpansionRequested += Discover;
        Tree.ExpansionChanged += (_, expanded) => { if (!synchronizing && !expanded) syncPath = false; };
        Tree.CurrentItemChanged += () =>
        {
            if (!synchronizing && Tree.CurrentItem is { } node) Navigate(node.Value.Path);
        };
        Tree.ContextProvider = (node, at) => EntryContext(node.Value, at ?? VisibleAnchor(Tree.RowBounds(node), Tree.Viewport));
        Contents.Activated += Activate;
        Contents.ContextProvider = (item, at) => entries.TryGetValue(item, out var entry)
            ? EntryContext(entry, at ?? VisibleAnchor(Contents.ItemBounds(item), Contents.Viewport)) : default;
        host = new(new LayoutParticipant(Suggest, Arrange)) { Background = new(21, 28, 38) };
        host.Bind(Splitter);
        host.Bind(Contents);
        location = Editor(initialDirectory);
        filename = Editor("");
        Contents.CurrentItemChanged += () =>
        {
            if (!publishingContents) NotifyCurrentEntry(populateFilename: true);
        };
        locationLayout = BindEditor(location);
        nameLayout = BindEditor(filename);
        location.CommitRequested += () => Navigate(location.Text);
        filename.CommitRequested += Accept;
        filename.Changed += () => { if (!synchronizing) ++selectionGeneration; };
        locationLabel = Label("Location"); nameLabel = Label("Filename");
        host.Bind(locationLabel); host.Bind(nameLabel);
        status = Label("Discovering directory…");
        host.Bind(status);
        treeLabel = Label("Hide tree");
        hiddenLabel = Label("Hidden: off");
        acceptLabel = Label(options.Mode.ToString());
        toolbar = [
            Button(Label("Back"), () => Begin(navigation.BackAsync())),
            Button(Label("Forward"), () => Begin(navigation.ForwardAsync())),
            Button(Label("Up"), () => { if (publishedDirectory is { } c && fs.GetParent(c.Path) is { } p) Navigate(p); }),
            Button(Label("Refresh"), () => Begin(navigation.RefreshAsync())),
            Button(Label("Go"), () => Navigate(location.Text)),
            Button(Label("Home"), () => { if (!string.IsNullOrEmpty(fs.HomeDirectory)) Navigate(fs.HomeDirectory); }),
            Button(treeLabel, () => ShowTree = !ShowTree),
            Button(hiddenLabel, () => ShowHidden = !ShowHidden)
        ];
        accept = Button(acceptLabel, Accept);
        cancel = Button(Label("Cancel"), () => { ++selectionGeneration; Cancelled?.Invoke(); });
        roots = Task.Run(fs.GetRoots);
        _ = roots.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously);
        Begin(navigation.NavigateAsync(initialDirectory));

        CrystalText Label(string text) { var label = new CrystalText(text, renderer); owned.Add(label); return label; }
        CrystalButton Button(CrystalText label, Action action)
        {
            var button = new CrystalButton(label); owned.Add(button);
            button.Activated += _ => action(); host.Bind(button); return button;
        }
        CrystalTextEditor Editor(string text)
        {
            var editor = new CrystalTextEditor(RectangleF.Empty, renderer) { Text = text, WriteClipboardText = copyText };
            if (readText is not null) editor.RequestClipboardText = () => { if (readText() is { } value && editor.IsFocused) editor.Paste(value); };
            owned.Add(editor); return editor;
        }
        ILayoutParticipant BindEditor(CrystalTextEditor editor)
        {
            var presentation = CrystalPresentation.ForEditor(editor);
            host.Bind(presentation.Layout, editor.OnDraw, editor, editor); return presentation.Layout;
        }
    }

    public CrystalTree<FileSystemEntry> Tree { get; }
    public CrystalList Contents { get; }
    public CrystalSplitter Splitter { get; }
    public FileSystemNavigation Navigation => navigation;
    public Action<string>? CopyText { get; set; }
    /// <summary>Override or decline contextual fulfillment on logical entries.</summary>
    public Func<FileSystemEntry, PointF, CrystalContextResolution>? EntryContextProvider { get; set; }
    public Func<FileSystemEntry, ICrystalListItem>? CreateEntryPresentation { get; set; }
    /// <summary>The current logical contents occurrence (including the parent row), independent of realization.
    /// This is not the filename draft, tree selection, or an accepted file operation.</summary>
    public FileSystemEntry? CurrentEntry => !disposed && Contents.CurrentItem is { } item && entries.TryGetValue(item, out var entry) ? entry : null;
    /// <summary>Raised on the owning UI thread after semantic selection and contents publication are coherent.</summary>
    public event Action? CurrentEntryChanged;
    public event Action<string>? SelectionAccepted;
    public event Action? Cancelled;
    public string Filename { get => filename.Text; set => filename.Text = value; }
    public string Status => status.Text;
    private string FilterDescription() => options.Extensions is { Count: > 0 } list ? string.Join(", ", list) : "All files";
    public bool IsBusy => pending is not null || selection is not null;
    public ICrystal? FocusedLeaf => host.FocusedLeaf;
    public bool FocusFilename() => host.FocusChild(filename);
    public bool MoveFocus(bool backwards, bool wrap = true) => host.MoveFocus(backwards, wrap);
    public CrystalContextFallback? ContextFallbackProvider { get => host.ContextFallbackProvider; set => host.ContextFallbackProvider = value; }
    public FileSelectionOptions Options
    {
        get => options;
        set { options = value; ++selectionGeneration; acceptLabel.Text = value.Mode.ToString(); PublishContents(); if (publishedDirectory is { } c) status.Text = $"{c.Entries.Count} entries · {FilterDescription()}"; }
    }
    public bool ShowTree
    {
        get => showTree;
        set
        {
            if (showTree == value) return;
            showTree = value;
            if (!value) { Tree.WithdrawPresentation(); Splitter.Bounds = RectangleF.Empty; }
            treeLabel.Text = value ? "Hide tree" : "Show tree";
            host.InvalidateLayout();
        }
    }
    public bool ShowHidden
    {
        get => showHidden;
        set
        {
            if (showHidden == value) return;
            showHidden = value;
            hiddenLabel.Text = value ? "Hidden: on" : "Hidden: off";
            bool old = synchronizing; synchronizing = true;
            try { RefilterTree(); }
            finally { synchronizing = old; }
            PublishContents();
        }
    }
    public void Navigate(string path) => Begin(navigation.NavigateAsync(path));
    private void Begin(Task<NavigationResult> request)
    {
        ++selectionGeneration;
        pending = request;
        status.Text = "Discovering directory…";
    }
    public void Accept()
    {
        if (disposed || pending is not null || publishedDirectory is not { } current) return;
        string input = filename.Text;
        if (input.Length == 0 && CurrentEntry is { } entry) input = entry.Path;
        var policy = options;
        pendingSelectionGeneration = ++selectionGeneration;
        selection = Task.Run(() => FileSelection.Validate(fs, current.Path, input, policy));
        status.Text = "Checking selection…";
    }
    private void Activate(ICrystalListItem item)
    {
        if (!entries.TryGetValue(item, out var entry)) return;
        if (entry.IsDirectory) Navigate(entry.Path);
        else { filename.Text = entry.Name; if (options.Mode == FilePickerMode.Open) Accept(); }
    }
    private static PointF VisibleAnchor(RectangleF row, RectangleF viewport) =>
        new(Math.Clamp(row.Left, viewport.Left, viewport.Right),
            Math.Clamp(row.Bottom, viewport.Top, viewport.Bottom));

    private CrystalContextResolution EntryContext(FileSystemEntry entry, PointF at)
    {
        if (EntryContextProvider is { } provider) return provider(entry, at);
        return StandardEntryContext(entry, at);
    }
    public CrystalContextResolution StandardEntryContext(FileSystemEntry entry, PointF at) => new(CrystalContextMenu.Create(at, entry.Name,
        [
            new(entry.IsDirectory ? "Open directory" : "Select file", () =>
            { if (entry.IsDirectory) Navigate(entry.Path); else { filename.Text = entry.Path; Accept(); } }),
            new("Copy path", () => CopyText?.Invoke(entry.Path), () => CopyText is not null),
            new("Copy name", () => CopyText?.Invoke(entry.Name), () => CopyText is not null),
            new("Refresh", () => Begin(navigation.RefreshAsync()))
        ], font));

    private void Discover(CrystalTreeNode<FileSystemEntry> node)
    {
        if (node.Value.IsLink || discovered.ContainsKey(node) || discoveries.ContainsKey(node)) return;
        var token = lifetime.Token;
        discoveries[node] = Task.Run(() =>
        {
            try { return new Discovery(fs.ReadDirectory(node.Value.Path, token)); }
            catch (Exception error) { return new Discovery(null, error.Message); }
        });
    }
    private void ReplaceDirectories(CrystalTreeNode<FileSystemEntry> node, IReadOnlyList<FileSystemEntry> values)
    {
        if (node.Value.IsLink) return;
        var directories = values.Where(e => e.IsDirectory).ToArray();
        discovered[node] = directories;
        PublishDirectories(node, directories);
    }
    private void PublishDirectories(CrystalTreeNode<FileSystemEntry> node, IReadOnlyList<FileSystemEntry> values)
    {
        var previous = forest.GetChildren(node).ToDictionary(n => n.Value.Path, fs.PathComparer);
        var children = values.Where(e => showHidden || !e.IsHidden || acceptedAncestors.Contains(e.Path))
            .OrderBy(e => e.Name, fs.PathComparer)
            .Select(e => previous.TryGetValue(e.Path, out var existing) && existing.Value == e ? existing : new CrystalTreeNode<FileSystemEntry>(e)).ToArray();
        forest.Batch(() =>
        {
            forest.ReplaceChildren(node, children);
            foreach (var child in children)
                if (!discovered.ContainsKey(child)) forest.SetPotential(child, !child.Value.IsLink);
            forest.SetPotential(node, false);
        });
    }
    private void PruneDiscoveryCache()
    {
        foreach (var node in discovered.Keys.Where(n => !forest.Contains(n)).ToArray()) discovered.Remove(node);
        foreach (var node in discoveries.Keys.Where(n => !forest.Contains(n)).ToArray()) discoveries.Remove(node);
    }
    private void RefilterTree()
    {
        // Filter cached immediate discoveries without re-enumerating the filesystem.
        // Removed branches withdraw their presentations and can be rediscovered later.
        forest.Batch(() =>
        {
            foreach (var pair in discovered.ToArray())
                if (forest.Contains(pair.Key)) PublishDirectories(pair.Key, pair.Value);
        });
        PruneDiscoveryCache();
    }
    private void SetAcceptedAncestors(string path)
    {
        acceptedAncestors.Clear();
        for (string? p = path; p is not null && acceptedAncestors.Count < 1024 && acceptedAncestors.Add(p); p = fs.GetParent(p)) { }
    }
    private void SynchronizeTree(bool reveal)
    {
        if (!syncPath || publishedDirectory is not { } current || !rootPublished) return;
        var path = new Stack<string>();
        for (string? p = current.Path; p is not null; p = fs.GetParent(p))
        {
            path.Push(p);
            if (path.Count > 1024) return;
        }
        if (path.Count == 0) return;
        string root = path.Pop();
        var node = forest.Roots.FirstOrDefault(n => fs.PathComparer.Equals(n.Value.Path, root));
        if (node is null) node = forest.AddRoot(new(root, root, true, false, false), true);
        while (path.Count != 0 && !node.Value.IsLink)
        {
            if (!discovered.ContainsKey(node)) { Tree.SetExpanded(node, true); Discover(node); return; }
            string next = path.Pop();
            var child = forest.GetChildren(node).FirstOrDefault(n => fs.PathComparer.Equals(n.Value.Path, next));
            if (child is null) { syncPath = false; return; }
            Tree.SetExpanded(node, true);
            node = child;
        }
        syncPath = false;
        if (Tree.ProjectedOccurrences.Any(o => ReferenceEquals(o.Node, node)))
        {
            Tree.CurrentItem = node;
            if (reveal && showTree) Tree.Reveal(node);
        }
        if (fs.PathComparer.Equals(node.Value.Path, current.Path) && !node.Value.IsLink)
        {
            // Accepted contents are authoritative for this directory. Ignore older discovery.
            discoveries.Remove(node);
            ReplaceDirectories(node, current.Entries);
        }
    }
    private void NotifyCurrentEntry(bool populateFilename)
    {
        var entry = CurrentEntry;
        if (entry == notifiedEntry) return;
        notifiedEntry = entry;
        ++selectionGeneration;
        if (populateFilename && entry is not null)
        {
            if (!entry.IsDirectory) filename.Text = entry.Name;
            else if (options.Mode == FilePickerMode.Open) filename.Text = "";
        }
        CurrentEntryChanged?.Invoke();
    }

    private void PublishContents(bool changedDirectory = false)
    {
        if (publishedDirectory is not { } current) return;
        var rows = new List<ICrystalListItem>();
        var previous = changedDirectory
            ? new Dictionary<string, ICrystalListItem>(fs.PathComparer)
            : entries.ToDictionary(p => p.Value.Path, p => p.Key, fs.PathComparer);
        var next = new Dictionary<ICrystalListItem, FileSystemEntry>();
        if (fs.GetParent(current.Path) is { } parent) Add(new(parent, "..", true, false, false));
        foreach (var entry in current.Entries.Where(e => (showHidden || !e.IsHidden) && (e.IsDirectory || options.Matches(e.Path)))
                     .OrderByDescending(e => e.IsDirectory).ThenBy(e => e.Name, fs.PathComparer)) Add(entry);

        // Replace the entire mapping before CrystalList publishes its new logical current item.
        // Coalesce the semantic notification until both source and selection have settled.
        publishingContents = true;
        try
        {
            entries = next;
            contentsSource.ReplaceAll(rows);
            if (CreateEntryPresentation is null)
                Contents.MinimumCrossExtent = next.Values.Select(RowWidth).DefaultIfEmpty(0).Max();
            if (changedDirectory) Contents.ScrollCrossTo(0);
        }
        finally { publishingContents = false; }
        NotifyCurrentEntry(populateFilename: false);

        void Add(FileSystemEntry entry)
        {
            var row = previous.TryGetValue(entry.Path, out var existing) && entries[existing] == entry
                ? existing : MakeRow(entry);
            next.Add(row, entry); rows.Add(row);
        }
    }
    // Measure logical names, not acquired presentations. Account for the
    // icon/text gutter and the right-side glyph overhang.
    private float RowWidth(FileSystemEntry entry)
    {
        float advance = font.MeasureText(entry.Name, out var ink);
        return 25 + Math.Max(advance, ink.Right);
    }

    private void UpdateTreeWidth()
    {
        measuredIndent = Tree.Indent;
        if (CreateEntryPresentation is not null) return;
        Tree.MinimumCrossExtent = Tree.ProjectedOccurrences
            .Select(row => RowWidth(row.Node.Value) + (row.Depth + 1) * Tree.Indent)
            .DefaultIfEmpty(0).Max();
    }

    private sealed class FileRow(FileSystemEntry entry, SKFont font) : CrystalListItem(LayoutFulfillment.FixedHeight(26),
        () =>
        {
            RectangleF bounds = default;
            return new(LayoutFulfillment.FixedHeight(26, (p, at) => bounds = new(at.X, at.Y, p.Size.Width, p.Size.Height)), canvas =>
            {
                using var paint = new SKPaint { IsAntialias = true, Color = entry.IsDirectory ? new SKColor(119, 213, 222) : new SKColor(208, 215, 225) };
                if (entry.IsDirectory)
                {
                    canvas.DrawRect(bounds.Left + 3, bounds.Top + 8, 13, 10, paint);
                    canvas.DrawRect(bounds.Left + 3, bounds.Top + 5, 6, 4, paint);
                }
                else canvas.DrawRect(bounds.Left + 5, bounds.Top + 5, 9, 14, paint);
                canvas.DrawText(entry.Name, bounds.Left + 21, bounds.Top + 18, font, paint);
            });
        }, _ => { })
    { }
    private ICrystalListItem MakeRow(FileSystemEntry entry) => CreateEntryPresentation?.Invoke(entry) ?? new FileRow(entry, font);

    /// <summary>Publish completed requests on the owning UI thread. OnIdle calls this automatically.</summary>
    public void Poll()
    {
        if (disposed) return;
        if (measuredIndent != Tree.Indent) UpdateTreeWidth();
        synchronizing = true;
        try
        {
            bool sync = false;
            if (!rootPublished && roots.IsCompleted)
            {
                rootPublished = true;
                if (roots.IsCompletedSuccessfully)
                    forest.Batch(() => { foreach (var r in roots.Result) forest.AddRoot(new(r, r, true, false, false), true); });
                else status.Text = roots.Exception?.GetBaseException().Message ?? "Root discovery failed.";
                sync = true;
            }
            if (pending is { IsCompleted: true } task)
            {
                pending = null;
                var result = task.GetAwaiter().GetResult();
                if (result.Status == NavigationStatus.Accepted && result.Snapshot is { } current)
                {
                    syncPath = true;
                    bool changedDirectory = publishedDirectory is { } previous && !fs.PathComparer.Equals(previous.Path, current.Path);
                    publishedDirectory = current;
                    if (changedDirectory || acceptedAncestors.Count == 0)
                    {
                        SetAcceptedAncestors(current.Path);
                        if (!showHidden) RefilterTree();
                    }
                    location.Text = current.Path;
                    if (changedDirectory && options.Mode == FilePickerMode.Open) filename.Text = "";
                    status.Text = $"{current.Entries.Count} entries · {FilterDescription()}";
                    PublishContents(changedDirectory);
                    sync = true;
                }
                else if (result.Status == NavigationStatus.Failed) status.Text = result.Error ?? "Navigation failed.";
            }
            foreach (var pair in discoveries.ToArray())
            {
                if (!pair.Value.IsCompleted) continue;
                discoveries.Remove(pair.Key);
                if (!forest.Contains(pair.Key)) continue;
                var result = pair.Value.Result;
                if (result.Entries is { } children) { ReplaceDirectories(pair.Key, children); sync = true; }
                else { status.Text = result.Error ?? "Directory discovery cancelled."; syncPath = false; }
            }
            PruneDiscoveryCache();
            if (sync) SynchronizeTree(true);
            if (selection is { IsCompleted: true } checkedSelection)
            {
                selection = null;
                var result = checkedSelection.GetAwaiter().GetResult();
                if (pendingSelectionGeneration == selectionGeneration)
                {
                    if (result.Status == FileSelectionStatus.Directory) Navigate(result.Path!);
                    else if (result.Status == FileSelectionStatus.Accepted) { status.Text = "Selection accepted."; SelectionAccepted?.Invoke(result.Path!); }
                    else status.Text = result.Error ?? "Selection rejected.";
                }
            }
        }
        finally { synchronizing = false; }
    }
    private IEnumerable<LayoutProposition> Suggest(LayoutParticipant owner, (float Width, float Height) size, LayoutOrientation orientation)
    {
        var slots = new List<LayoutSlot>();
        float w = size.Width, h = size.Height;
        int columns = w >= 700 ? 8 : 4;
        float row = Math.Min(30, h / 8), top = row * ((toolbar.Length + columns - 1) / columns);
        for (int i = 0; i < toolbar.Length; i++) Place(toolbar[i].Layout, i % columns * w / columns, i / columns * row, w / columns, row);
        float labelWidth = w >= 400 ? 80 : Math.Min(70, w * .23f);
        Place(locationLabel.Layout, 0, top, labelWidth, row);
        Place(locationLayout, labelWidth, top, w - labelWidth, row);
        Place(showTree ? Splitter.Layout : Contents.Layout, 0, top + row, w, Math.Max(0, h - top - 3 * row));
        Place(nameLabel.Layout, 0, h - 2 * row, labelWidth, row);
        Place(nameLayout, labelWidth, h - 2 * row, w * .60f - labelWidth, row);
        Place(cancel.Layout, w * .60f, h - 2 * row, w * .20f, row);
        Place(accept.Layout, w * .80f, h - 2 * row, w * .20f, row);
        Place(status.Layout, 0, h - row, w, row);
        return [new(owner, size, "File picker", orientation, slots)];
        void Place(ILayoutParticipant child, float x, float y, float width, float height)
        {
            if (width > 0 && height > 0 && child.Suggest((width, height)).FirstOrDefault() is { } p) slots.Add(new(p, (x, y)));
        }
    }
    private static void Arrange(LayoutProposition plan, (float X, float Y) at)
    {
        foreach (var slot in plan.Children) slot.Proposition.Participant.Arrange(slot.Proposition, (at.X + slot.Offset.X, at.Y + slot.Offset.Y));
    }
    CrystalLayoutHost ICrystalLayoutScope.InteractionScope => host;
    public ILayoutParticipant Layout => host.Layout;
    public RectangleF Bounds
    {
        get => host.Bounds;
        set
        {
            if (value.Width <= 0 || value.Height <= 0) { Tree.WithdrawPresentation(); Splitter.Bounds = RectangleF.Empty; host.Bounds = RectangleF.Empty; Contents.Bounds = RectangleF.Empty; return; }
            if (host.Layout.Suggest((value.Width, value.Height)).FirstOrDefault() is { } p)
                host.Layout.Arrange(p, (value.X, value.Y));
        }
    }
    public bool AcceptsInput => host.AcceptsInput;
    public event Action? CursorChanged { add => host.CursorChanged += value; remove => host.CursorChanged -= value; }
    public ICrystalCursor? ResolveCursor() => host.ResolveCursor();
    public CrystalCursorKind CursorKind => host.CursorKind;
    public CrystalCursor GetStandardCursor() => host.GetStandardCursor();
    public (PixData pix, int hot_x, int hot_y) GetCustomCursor() => host.GetCustomCursor();
    public event Action? LayoutChanged { add => host.LayoutChanged += value; remove => host.LayoutChanged -= value; }
    public event Action? RedrawRequested { add => host.RedrawRequested += value; remove => host.RedrawRequested -= value; }
    public void OnDraw(SKCanvas canvas) => host.OnDraw(canvas);
    public void SetFocus(bool value) => host.SetFocus(value);
    public void UpdatePointerOver(PointF? position) => host.UpdatePointerOver(position);
    public void CancelPointerCapture() => host.CancelPointerCapture();
    public void PointerDown(PointF position, CrystalMouseButton button) => host.PointerDown(position, button);
    public void PointerMove(PointF position) => host.PointerMove(position);
    public void PointerUp(PointF position, CrystalMouseButton button) => host.PointerUp(position, button);
    public bool HandleTab(bool shift) => host.HandleTab(shift);
    public void KeyDown(KeyCode key, bool shift, bool control)
    {
        if (!control && key == KeyCode.Escape) { ++selectionGeneration; Cancelled?.Invoke(); return; }
        if (!control && (key is KeyCode.Enter or KeyCode.KP_Enter))
        {
            if (ReferenceEquals(host.FocusedLeaf, location)) { Navigate(location.Text); return; }
            if (ReferenceEquals(host.FocusedLeaf, filename)) { Accept(); return; }
        }
        host.KeyDown(key, shift, control);
    }
    public void KeyUp(KeyCode key) => host.KeyUp(key);
    public void TextInput(string text) => host.TextInput(text);
    public void OnIdle(double timeSeconds) { Poll(); if (!disposed) host.OnIdle(timeSeconds); }
    public CrystalContextRequest? GetContextRequest(PointF? position) => host.GetContextRequest(position);
    public CrystalContextResolution ResolveContext(PointF? position, CrystalContextFallback? fallback) => host.ResolveContext(position, fallback);
    public void Dispose()
    {
        if (disposed) return;
        disposed = true; navigation.Dispose(); lifetime.Cancel(); lifetime.Dispose();
        host.Dispose(); Splitter.Dispose(); Tree.Dispose(); Contents.Dispose();
        foreach (var resource in owned.AsEnumerable().Reverse()) resource.Dispose();
    }
}
