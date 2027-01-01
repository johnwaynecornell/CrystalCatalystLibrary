using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using SkiaSharp;

namespace CrystalSkia.net;

public readonly record struct CrystalTreeOccurrence<T>(CrystalTreeNode<T> Node, int Depth, bool CanExpand, bool IsExpanded);

/// <summary>Navigation and viewport realization of a logical forest, using CrystalList.
/// The source and content factory are borrowed; realized content follows its own Acquire/Release contract.</summary>
public sealed partial class CrystalTree<T> : ICrystalSkia, ICrystalInteractionTarget, ICrystalCursor,
    ICrystalInvalidation, ICrystalContextTarget, ICrystalCollectionFocusScope, IDisposable
{
    private readonly ICrystalTreeSource<T> source;
    private readonly Func<CrystalTreeNode<T>, ICrystalListItem> createItem;
    private readonly CrystalListSource projection = new();
    private readonly CrystalList list;
    private readonly LayoutParticipant layout;
    private float? withdrawnOffset, withdrawnCrossOffset;
    private readonly Dictionary<CrystalTreeNode<T>, Row> rows = [];
    private readonly HashSet<CrystalTreeNode<T>> expanded = [];
    private Row[] visible = [];
    private bool rebuilding, dirty, disposed, disclosureGesture, focused;
    private float indent = 20;
    private CrystalTreeNode<T>? notifiedCurrent;

    public CrystalTree(ICrystalTreeSource<T> source, Func<CrystalTreeNode<T>, ICrystalListItem> createItem)
    {
        this.source = source ?? throw new ArgumentNullException(nameof(source));
        this.createItem = createItem ?? throw new ArgumentNullException(nameof(createItem));
        list = new(projection) { Selection = new CrystalListSelection() };
        layout = new((owner, offer, _) => disposed ? [] : [new(owner, offer, "Crystal tree")],
            (plan, at) => Bounds = new(at.X, at.Y, plan.Size.Width, plan.Size.Height));
        list.DrawItemDecoration = DrawStructure;
        list.CurrentItemChanged += OnCurrentChanged;
        source.HierarchyChanged += Rebuild;
        try { Rebuild(); }
        catch { Dispose(); throw; }
    }

    public ICrystalTreeSource<T> Source => source;
    public ILayoutParticipant Layout => layout;
    public RectangleF Bounds
    {
        get => list.Bounds;
        set
        {
            list.Bounds = value;
            if (value.Width > 0 && value.Height > 0 && withdrawnOffset is float offset)
            {
                withdrawnOffset = null;
                list.ScrollTo(offset);
                if (withdrawnCrossOffset is float across) list.ScrollCrossTo(across);
                withdrawnCrossOffset = null;
            }
        }
    }

    /// <summary>Release viewport presentations when a composer hides this tree.
    /// Keep the logical projection, expansion, choice, current and scroll preference.
    /// The next nonempty allocation resumes realization.</summary>
    public void WithdrawPresentation()
    {
        Check();
        withdrawnOffset ??= list.ScrollOffset;
        withdrawnCrossOffset ??= list.CrossScrollOffset;
        SetFocus(false);
        Bounds = RectangleF.Empty;
    }
    public RectangleF Viewport => list.Viewport;
    public float ScrollOffset => list.ScrollOffset;
    public float MinimumCrossExtent { get => list.MinimumCrossExtent; set => list.MinimumCrossExtent = value; }
    public float CrossScrollOffset => list.CrossScrollOffset;
    public float CrossContentExtent => list.CrossContentExtent;
    public void ScrollCrossTo(float offset) => list.ScrollCrossTo(offset);
    public int RealizedCount => list.RealizedCount;
    public int ProjectedCount => visible.Length;
    public bool AcceptsInput => list.AcceptsInput;
    public CrystalListStyle Style { get => list.Style; set => list.Style = value; }
    public CrystalScrollBarStyle ScrollBarStyle { get => list.ScrollBarStyle; set => list.ScrollBarStyle = value; }
    public ICrystalListSelection? Selection
    {
        get => list.Selection;
        set
        {
            if (ReferenceEquals(list.Selection, value)) return;
            if (list.Selection is { } old)
                foreach (var row in rows.Values) old.UnChoose(row);
            list.Selection = value;
        }
    }
    public Func<CrystalTreeNode<T>, bool>? CanChoose
    {
        get;
        set { field = value; InvalidateVisual(); }
    }
    public IEnumerable<CrystalTreeNode<T>> ChosenNodes =>
        list.Selection?.Selections.OfType<Row>().Where(r => ReferenceEquals(r.Tree, this)).Select(r => r.Node).ToArray() ?? [];
    public IReadOnlyList<CrystalTreeOccurrence<T>> ProjectedOccurrences =>
        Array.AsReadOnly(visible.Select(row => row.Occurrence).ToArray());

    public event Action? LayoutChanged { add => list.LayoutChanged += value; remove => list.LayoutChanged -= value; }
    public event Action? RedrawRequested { add => list.RedrawRequested += value; remove => list.RedrawRequested -= value; }
    public event Action? CursorChanged { add => list.CursorChanged += value; remove => list.CursorChanged -= value; }
    public event Action? CurrentItemChanged;
    public event Action? ProjectionChanged;
    public event Action<CrystalTreeNode<T>, bool>? ExpansionChanged;
    /// <summary>On-demand discovery opportunity after expansion is established. Publish source
    /// mutations on the UI thread; later discovery never changes expansion by itself.</summary>
    public event Action<CrystalTreeNode<T>>? ExpansionRequested;
    public event Action<CrystalTreeNode<T>>? Activated;

    public CrystalTreeNode<T>? CurrentItem
    {
        get => (list.CurrentItem as Row)?.Node;
        set
        {
            Check();
            if (value is null) list.CurrentItem = null;
            else if (rows.TryGetValue(value, out var row) && row.Projected) list.CurrentItem = row;
            else throw new ArgumentException("Occurrence is not projected. Reveal its ancestor path first.", nameof(value));
        }
    }

    public bool IsExpanded(CrystalTreeNode<T> node) => expanded.Contains(node);
    public bool SetExpanded(CrystalTreeNode<T> node, bool value)
    {
        Check();
        if (!source.Contains(node)) return false;
        if (value && !source.CanExpand(node)) return false;
        if (!(value ? expanded.Add(node) : expanded.Remove(node))) return false;
        try { Rebuild(); }
        catch
        {
            if (value) expanded.Remove(node); else expanded.Add(node);
            throw;
        }
        ExpansionChanged?.Invoke(node, value);
        if (value && source.Contains(node) && expanded.Contains(node)) ExpansionRequested?.Invoke(node);
        return true;
    }
    public bool ToggleExpanded(CrystalTreeNode<T> node) => SetExpanded(node, !IsExpanded(node));

    public bool Reveal(CrystalTreeNode<T> node) =>
        rows.TryGetValue(node, out var row) && row.Projected && list.Reveal(row);

    /// <summary>Reveal an already-known occurrence using its parent links, without
    /// searching undiscovered subtrees. Does not activate or choose the occurrence.</summary>
    public bool RevealPath(CrystalTreeNode<T> node)
    {
        Check();
        if (!source.Contains(node)) return false;
        var ancestors = new Stack<CrystalTreeNode<T>>();
        var seen = new HashSet<CrystalTreeNode<T>> { node };
        for (var next = source.GetParent(node); next is not null; next = source.GetParent(next))
        {
            if (!source.Contains(next) || !seen.Add(next))
                throw new InvalidOperationException("Invalid hierarchical parent chain.");
            ancestors.Push(next);
        }
        var opened = new List<CrystalTreeNode<T>>();
        while (ancestors.TryPop(out var parent))
        {
            if (!source.CanExpand(parent)) return false;
            opened.Add(parent);
        }
        opened.RemoveAll(parent => !expanded.Add(parent));
        if (opened.Count > 0)
        {
            try { Rebuild(); }
            catch
            {
                // Match SetExpanded: restore the expansion preferences introduced
                // by this operation, leaving previously expanded ancestors alone.
                expanded.ExceptWith(opened);
                throw;
            }
            foreach (var parent in opened)
            {
                if (!source.Contains(parent) || !expanded.Contains(parent)) continue;
                ExpansionChanged?.Invoke(parent, true);
                ExpansionRequested?.Invoke(parent);
            }
        }
        return Reveal(node);
    }

    public bool NavigateTo(CrystalTreeNode<T> node)
    {
        if (!rows.TryGetValue(node, out var row) || !row.Projected) return false;
        CurrentItem = node;
        Reveal(node);
        return true;
    }

    public bool NavigateParent() => CurrentItem is { } node &&
        rows.TryGetValue(node, out var row) && row.Parent is { } parent && NavigateTo(parent.Node);

    public bool NavigateChild() => CurrentItem is { } node && rows.TryGetValue(node, out var row) &&
        row.Index + 1 < visible.Length && ReferenceEquals(visible[row.Index + 1].Parent, row) &&
        NavigateTo(visible[row.Index + 1].Node);

    public bool ToggleChoose(CrystalTreeNode<T> node)
    {
        if (!rows.TryGetValue(node, out var row) || !row.Projected) return false;
        list.ToggleChoose(row);
        return true;
    }

    public void ScrollTo(float offset) => list.ScrollTo(offset);
    public void ScrollBy(float offset) => list.ScrollBy(offset);
    public CrystalTreeNode<T>? NodeAt(PointF position) => (list.ItemAt(position) as Row)?.Node;
    /// <summary>Full row allocation in tree-local coordinates (may be outside the viewport).</summary>
    public RectangleF RowBounds(CrystalTreeNode<T> node) =>
        rows.TryGetValue(node, out var row) && row.Projected ? list.ItemBounds(row) : RectangleF.Empty;
    public void InvalidateVisual() => list.InvalidateVisual();

    private void Check() => ObjectDisposedException.ThrowIf(disposed, this);

    private void OnCurrentChanged()
    {
        if (rebuilding || disposed || ReferenceEquals(notifiedCurrent, CurrentItem)) return;
        notifiedCurrent = CurrentItem;
        CurrentItemChanged?.Invoke();
    }

    private void Rebuild()
    {
        if (disposed) return;
        dirty = true;
        if (rebuilding) return;
        rebuilding = true;
        try
        {
            int passes = 0;
            while (dirty)
            {
                if (++passes > 32) throw new InvalidOperationException("Hierarchy callbacks repeatedly changed the source.");
                dirty = false;
                RebuildOnce();
            }
        }
        finally { rebuilding = false; }
        OnCurrentChanged();
        ProjectionChanged?.Invoke();
    }

    private void RebuildOnce()
    {
        var formerCurrent = list.CurrentItem as Row;
        var formerAncestors = new List<Row>();
        for (var row = formerCurrent; row is not null; row = row.Parent) formerAncestors.Add(row);
        // Discover only the expanded projection. Validate the entire candidate before
        // publishing it; custom sources must return a forest with consistent parent links.
        var data = new List<(CrystalTreeNode<T> Node, int Parent, int Depth, bool More, bool Branch)>();
        var pending = new Stack<(CrystalTreeNode<T> Node, int Parent, int Depth, bool More)>();
        var seen = new HashSet<CrystalTreeNode<T>>();
        Push(source.Roots, -1, 0);
        while (pending.TryPop(out var item))
        {
            if (item.Node is null || !source.Contains(item.Node) || !seen.Add(item.Node) ||
                !ReferenceEquals(source.GetParent(item.Node), item.Parent < 0 ? null : data[item.Parent].Node))
                throw new InvalidOperationException("The visible hierarchy contains a cycle, repeated occurrence, or inconsistent parent.");
            bool branch = source.CanExpand(item.Node);
            int index = data.Count;
            data.Add((item.Node, item.Parent, item.Depth, item.More, branch));
            if (branch && expanded.Contains(item.Node))
                Push(source.GetChildren(item.Node), index, checked(item.Depth + 1));
        }

        // The factory supplies logical descriptors, not acquired graphical objects.
        // Build missing adapters before modifying the committed row metadata.
        foreach (var entry in data)
            if (!rows.ContainsKey(entry.Node))
                rows.Add(entry.Node, new(this, entry.Node, createItem(entry.Node)));
        var previous = visible;
        foreach (var row in previous) row.Projected = false;
        var next = new Row[data.Count];
        for (int i = 0; i < data.Count; i++)
        {
            var entry = data[i];
            var row = rows[entry.Node];
            row.Update(i, entry.Depth, entry.Parent < 0 ? null : next[entry.Parent], entry.More, entry.Branch);
            next[i] = row;
        }
        visible = next;
        if (!previous.SequenceEqual(next)) projection.ReplaceAll(next);
        else
        {
            // A branch may move without changing the flattened membership or order.
            list.InvalidateArrangement();
        }
        if (formerCurrent is not null && !formerCurrent.Projected)
        {
            Row? fallback = null;
            // A move can hide a branch under a different collapsed parent.
            // Prefer the new ancestry if it still belongs to the source.
            if (source.Contains(formerCurrent.Node))
            {
                var ancestry = new HashSet<CrystalTreeNode<T>> { formerCurrent.Node };
                for (var parent = source.GetParent(formerCurrent.Node); parent is not null; parent = source.GetParent(parent))
                {
                    if (!source.Contains(parent) || !ancestry.Add(parent))
                        throw new InvalidOperationException("Invalid hierarchical parent chain.");
                    if (rows.TryGetValue(parent, out var candidate) && candidate.Projected)
                    { fallback = candidate; break; }
                }
            }
            list.CurrentItem = fallback ?? formerAncestors.FirstOrDefault(row => row.Projected);
        }
        foreach (var node in expanded.Where(node => !source.Contains(node) || !source.CanExpand(node)).ToArray()) expanded.Remove(node);
        foreach (var row in rows.Values.Where(row => !source.Contains(row.Node)).ToArray())
        {
            list.Selection?.UnChoose(row);
            row.Dispose();
            rows.Remove(row.Node);
        }

        void Push(IReadOnlyList<CrystalTreeNode<T>> children, int parent, int depth)
        {
            for (int i = children.Count - 1; i >= 0; i--)
                pending.Push((children[i], parent, depth, i < children.Count - 1));
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        layout.Invalidate();
        source.HierarchyChanged -= Rebuild;
        list.CurrentItemChanged -= OnCurrentChanged;
        try { list.Dispose(); }
        finally
        {
            foreach (var row in rows.Values)
            {
                list.Selection?.UnChoose(row);
                row.Dispose();
            }
            rows.Clear();
            expanded.Clear();
            visible = [];
            projection.Clear();
        }
    }
}
