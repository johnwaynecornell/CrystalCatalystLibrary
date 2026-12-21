using System.Collections.ObjectModel;

namespace CrystalSkia.net;

public interface ICrystalTabSource
{
    IReadOnlyList<ICrystalTabItem> Items { get; }
    event Action? CollectionChanged;
}

/// <summary>Reference-unique, UI-thread logical collection. It does not own item resources.</summary>
public sealed class CrystalTabSource : ICrystalTabSource
{
    private readonly List<ICrystalTabItem> items = [];
    private readonly ReadOnlyCollection<ICrystalTabItem> view;
    public CrystalTabSource() => view = items.AsReadOnly();
    public IReadOnlyList<ICrystalTabItem> Items => view;
    public event Action? CollectionChanged;
    public void Add(ICrystalTabItem item) => Insert(items.Count, item);
    public void Insert(int index, ICrystalTabItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(item.HeaderLayout);
        if (items.Any(x => ReferenceEquals(x, item))) throw new ArgumentException("Duplicate tab identity.", nameof(item));
        items.Insert(index, item);
        CollectionChanged?.Invoke();
    }
    public bool Remove(ICrystalTabItem item)
    {
        int index = items.FindIndex(x => ReferenceEquals(x, item));
        if (index < 0) return false;
        items.RemoveAt(index);
        CollectionChanged?.Invoke();
        return true;
    }
    public void Move(int oldIndex, int newIndex)
    {
        var item = items[oldIndex];
        _ = items[newIndex];
        if (oldIndex == newIndex) return;
        items.RemoveAt(oldIndex);
        items.Insert(newIndex, item);
        CollectionChanged?.Invoke();
    }
    public void Clear()
    {
        if (items.Count == 0) return;
        items.Clear();
        CollectionChanged?.Invoke();
    }
}
