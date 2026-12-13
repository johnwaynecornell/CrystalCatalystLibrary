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

    public void ClearSelection()
    {
        if (chosen.Count == 0) return;
        chosen.Clear();
        SelectionChanged?.Invoke();
    }
}
