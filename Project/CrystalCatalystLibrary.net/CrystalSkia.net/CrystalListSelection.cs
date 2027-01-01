namespace CrystalSkia.net;

public interface ICrystalListSelectable : ICrystalListItem
{
    bool CanChoose { get; }
}

public interface ICrystalListSelection
{
    IEnumerable<ICrystalListSelectable> Selections { get; }
    bool IsChosen(ICrystalListSelectable item);
    void Choose(ICrystalListSelectable item);
    void UnChoose(ICrystalListSelectable item);
    void ToggleChoose(ICrystalListSelectable item);
    void ClearSelection();
    event Action? SelectionChanged;
}

/// <summary>A reference-based policy whose chosen identities may outlive the current source.</summary>
public sealed class CrystalListSelection(bool multiple = false) : ICrystalListSelection
{
    private readonly HashSet<ICrystalListSelectable> chosen = new(ReferenceEqualityComparer.Instance);
    public bool Multiple { get; } = multiple;
    public IEnumerable<ICrystalListSelectable> Selections => chosen.ToArray();
    public event Action? SelectionChanged;
    public bool IsChosen(ICrystalListSelectable item) => chosen.Contains(item);

    public void Choose(ICrystalListSelectable item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!item.CanChoose || chosen.Contains(item)) return;
        if (!Multiple) chosen.Clear();
        chosen.Add(item);
        SelectionChanged?.Invoke();
    }

    public void UnChoose(ICrystalListSelectable item)
    {
        if (chosen.Remove(item)) SelectionChanged?.Invoke();
    }

    public void ToggleChoose(ICrystalListSelectable item)
    {
        if (IsChosen(item)) UnChoose(item); else Choose(item);
    }

    /// <summary>Replace the chosen identities in one notification. In single mode retain the first eligible item.</summary>
    public void ReplaceSelection(IEnumerable<ICrystalListSelectable> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var next = new HashSet<ICrystalListSelectable>(ReferenceEqualityComparer.Instance);
        foreach (var item in items)
        {
            if (!item.CanChoose) continue;
            next.Add(item);
            if (!Multiple) break;
        }
        if (chosen.SetEquals(next)) return;
        chosen.Clear();
        chosen.UnionWith(next);
        SelectionChanged?.Invoke();
    }

    public void ClearSelection()
    {
        if (chosen.Count == 0) return;
        chosen.Clear();
        SelectionChanged?.Invoke();
    }
}
