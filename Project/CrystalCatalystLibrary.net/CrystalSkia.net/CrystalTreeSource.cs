namespace CrystalSkia.net;

/// <summary>A stable occurrence of a domain value. Equality is reference identity, not value equality.</summary>
public sealed class CrystalTreeNode<T>(T value)
{
    public T Value { get; } = value;
}

/// <summary>Logical hierarchy, independent of layout or realization. All calls and
/// notifications occur on the owning UI thread. Children are requested only for expanded nodes.</summary>
public interface ICrystalTreeSource<T>
{
    IReadOnlyList<CrystalTreeNode<T>> Roots { get; }
    IReadOnlyList<CrystalTreeNode<T>> GetChildren(CrystalTreeNode<T> node);
    bool CanExpand(CrystalTreeNode<T> node);
    bool Contains(CrystalTreeNode<T> node);
    CrystalTreeNode<T>? GetParent(CrystalTreeNode<T> node);
    event Action? HierarchyChanged;
}

/// <summary>Constructible ordered forest. A node has one parent; identical semantic
/// values may occur in different nodes. Detached nodes have no retained descendants.</summary>
public sealed class CrystalTreeSource<T> : ICrystalTreeSource<T>
{
    private sealed class Entry(CrystalTreeNode<T>? parent)
    {
        public CrystalTreeNode<T>? Parent = parent;
        public readonly List<CrystalTreeNode<T>> Children = [];
        public bool Potential;
    }

    private readonly Dictionary<CrystalTreeNode<T>, Entry> entries = [];
    private readonly List<CrystalTreeNode<T>> roots = [];
    private int batchDepth;
    private bool changed;
    public IReadOnlyList<CrystalTreeNode<T>> Roots => roots.AsReadOnly();
    public event Action? HierarchyChanged;
    public bool Contains(CrystalTreeNode<T> node) => entries.ContainsKey(node);
    public CrystalTreeNode<T>? GetParent(CrystalTreeNode<T> node) => Get(node).Parent;
    public IReadOnlyList<CrystalTreeNode<T>> GetChildren(CrystalTreeNode<T> node) => Get(node).Children.AsReadOnly();
    public bool CanExpand(CrystalTreeNode<T> node)
    {
        var entry = Get(node);
        return entry.Potential || entry.Children.Count != 0;
    }

    private Entry Get(CrystalTreeNode<T> node) => entries.TryGetValue(node, out var entry)
        ? entry : throw new ArgumentException("Occurrence is not in this source.", nameof(node));
    private List<CrystalTreeNode<T>> Children(CrystalTreeNode<T>? parent) => parent is null ? roots : Get(parent).Children;

    public CrystalTreeNode<T> AddRoot(T value, bool potential = false) => AddChild(null, value, potential);
    public CrystalTreeNode<T> AddChild(CrystalTreeNode<T>? parent, T value, bool potential = false)
    {
        var node = new CrystalTreeNode<T>(value);
        Insert(parent, Children(parent).Count, node, potential);
        return node;
    }

    public void Insert(CrystalTreeNode<T>? parent, int index, CrystalTreeNode<T> node, bool potential = false)
    {
        ArgumentNullException.ThrowIfNull(node);
        var siblings = Children(parent);
        if (entries.ContainsKey(node)) throw new ArgumentException("Occurrence already belongs to this source.", nameof(node));
        if (index < 0 || index > siblings.Count) throw new ArgumentOutOfRangeException(nameof(index));
        entries.Add(node, new(parent) { Potential = potential });
        siblings.Insert(index, node);
        Notify();
    }

    public void SetPotential(CrystalTreeNode<T> node, bool potential)
    {
        var entry = Get(node);
        if (entry.Potential == potential) return;
        entry.Potential = potential;
        Notify();
    }

    /// <summary>Move a branch, retaining identity. Index is in the final sibling order.</summary>
    public void Move(CrystalTreeNode<T> node, CrystalTreeNode<T>? parent, int index)
    {
        var entry = Get(node);
        var from = Children(entry.Parent);
        var to = Children(parent);
        for (var ancestor = parent; ancestor is not null; ancestor = Get(ancestor).Parent)
            if (ReferenceEquals(ancestor, node)) throw new ArgumentException("A branch cannot contain itself.", nameof(parent));
        int limit = to.Count - (ReferenceEquals(from, to) ? 1 : 0);
        if (index < 0 || index > limit) throw new ArgumentOutOfRangeException(nameof(index));
        if (ReferenceEquals(from, to) && from.IndexOf(node) == index) return;
        from.Remove(node);
        to.Insert(index, node);
        entry.Parent = parent;
        Notify();
    }

    public bool Remove(CrystalTreeNode<T> node)
    {
        if (!entries.TryGetValue(node, out var entry)) return false;
        Children(entry.Parent).Remove(node);
        RemoveBranch(node);
        Notify();
        return true;
    }

    private void RemoveBranch(CrystalTreeNode<T> node)
    {
        var pending = new Stack<CrystalTreeNode<T>>();
        pending.Push(node);
        while (pending.TryPop(out var next))
        {
            foreach (var child in Get(next).Children) pending.Push(child);
            entries.Remove(next);
        }
    }

    /// <summary>Replace ordered children (or roots). Existing direct children retain
    /// their branches; new identities are inserted as leaves. Other attached nodes
    /// and duplicates are rejected before mutation. Use Move to transfer a branch.</summary>
    public void ReplaceChildren(CrystalTreeNode<T>? parent, IEnumerable<CrystalTreeNode<T>> children)
    {
        ArgumentNullException.ThrowIfNull(children);
        var siblings = Children(parent);
        var next = children.ToArray();
        var seen = new HashSet<CrystalTreeNode<T>>();
        foreach (var child in next)
        {
            ArgumentNullException.ThrowIfNull(child);
            if (!seen.Add(child) || (entries.TryGetValue(child, out var e) && !ReferenceEquals(e.Parent, parent)))
                throw new ArgumentException("Expected unique existing siblings or detached occurrences.", nameof(children));
        }
        if (siblings.SequenceEqual(next)) return;
        foreach (var old in siblings)
            if (!seen.Contains(old)) RemoveBranch(old);
        foreach (var child in next)
            if (!entries.ContainsKey(child)) entries.Add(child, new(parent));
        siblings.Clear();
        siblings.AddRange(next);
        Notify();
    }

    /// <summary>Coalesce notifications, not a transaction. Applied changes remain if the callback throws.</summary>
    public void Batch(Action update)
    {
        ArgumentNullException.ThrowIfNull(update);
        batchDepth++;
        try { update(); }
        finally
        {
            if (--batchDepth == 0 && changed) { changed = false; HierarchyChanged?.Invoke(); }
        }
    }

    private void Notify()
    {
        if (batchDepth != 0) changed = true;
        else HierarchyChanged?.Invoke();
    }
}
