using CrystalCatalystLibrary.net;
using CrystalLayout;
using SkiaSharp;

namespace CrystalSkia.net;

/// <summary>Composes borrowed elements in a host using an application-selected layout strategy.</summary>
public sealed class CrystalToolBar : IDisposable
{
    private readonly List<Entry> entries = [];
    private ILayoutStrategy strategy;
    private CrystalButtonStyle style = CrystalButtonStyle.Default;
    private bool disposed;

    public CrystalToolBar(ILayoutStrategy? strategy = null)
    {
        this.strategy = strategy ?? new FlowLayout(6, 6);
        Host = new CrystalLayoutHost(CreateGroup());
    }

    public CrystalLayoutHost Host { get; }
    public ILayoutParticipant Layout => Host.Layout;
    public int Count => entries.Count;
    public ILayoutParticipant this[int index] => entries[index].Layout;

    public ILayoutStrategy Strategy
    {
        get => strategy;
        set
        {
            ThrowIfDisposed();
            ArgumentNullException.ThrowIfNull(value);
            if (ReferenceEquals(strategy, value)) return;
            strategy = value;
            Rebuild();
        }
    }

    /// <summary>Appearance for buttons explicitly enrolled in shared styling.</summary>
    public CrystalButtonStyle Style
    {
        get => style;
        set
        {
            ThrowIfDisposed();
            ArgumentNullException.ThrowIfNull(value);
            if (style == value) return;
            value.Validate();
            style = value;
            foreach (var entry in entries.ToArray())
                if (entry.SharedButton is { } button) button.Style = style;
        }
    }

    public void Add(CrystalButton button, bool useSharedStyle = false) => Insert(Count, button, useSharedStyle);
    public void Add(CrystalLayoutHost host) => Insert(Count, host);
    public void Add(CrystalText text) => Insert(Count, text);
    public void Add(CrystalImage image) => Insert(Count, image);
    public void Add(ILayoutParticipant layout, Action<SKCanvas>? draw = null, ICrystal? target = null) =>
        Insert(Count, layout, draw, target);

    public void Add(ILayoutParticipant layout, Action<SKCanvas>? draw, ICrystal? target,
        ICrystalInvalidation? invalidationSource) => Insert(Count, layout, draw, target, invalidationSource);

    public void Insert(int index, CrystalButton button, bool useSharedStyle = false)
    {
        ArgumentNullException.ThrowIfNull(button);
        InsertCore(index, button.Layout, () =>
        {
            if (useSharedStyle) button.Style = style;
            Host.Bind(button);
        }, useSharedStyle ? button : null);
    }

    public void Insert(int index, CrystalLayoutHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        InsertCore(index, host.Layout, () => Host.Bind(host));
    }

    public void Insert(int index, CrystalText text)
    {
        ArgumentNullException.ThrowIfNull(text);
        InsertCore(index, text.Layout, () => Host.Bind(text));
    }

    public void Insert(int index, CrystalImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        InsertCore(index, image.Layout, () => Host.Bind(image));
    }

    public void Insert(int index, ILayoutParticipant layout, Action<SKCanvas>? draw = null, ICrystal? target = null) =>
        Insert(index, layout, draw, target, null);

    public void Insert(int index, ILayoutParticipant layout, Action<SKCanvas>? draw, ICrystal? target,
        ICrystalInvalidation? invalidationSource) =>
        InsertCore(index, layout, () => Host.Bind(layout, draw, target, invalidationSource));

    /// <summary>Adds a square passive gap, with the same extent in either orientation.</summary>
    public ILayoutParticipant AddSpace(float extent)
    {
        if (!float.IsFinite(extent) || extent < 0) throw new ArgumentOutOfRangeException(nameof(extent));
        var spacer = new LayoutParticipant((owner, _, _) => [new(owner, (extent, extent), "Space")], (_, _) => { });
        Add(spacer);
        return spacer;
    }

    public bool Remove(ILayoutParticipant layout)
    {
        ThrowIfDisposed();
        int index = entries.FindIndex(entry => ReferenceEquals(entry.Layout, layout));
        if (index < 0) return false;
        Host.Unbind(layout);
        entries.RemoveAt(index);
        Rebuild();
        return true;
    }

    public void Clear()
    {
        ThrowIfDisposed();
        if (entries.Count == 0) return;
        foreach (var entry in entries) Host.Unbind(entry.Layout);
        entries.Clear();
        Rebuild();
    }

    private void InsertCore(int index, ILayoutParticipant layout, Action bind, CrystalButton? sharedButton = null)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(layout);
        if ((uint)index > (uint)entries.Count) throw new ArgumentOutOfRangeException(nameof(index));
        if (entries.Any(entry => ReferenceEquals(entry.Layout, layout)))
            throw new ArgumentException("The participant is already in the toolbar.", nameof(layout));
        bind();
        entries.Insert(index, new(layout, sharedButton));
        Rebuild();
    }

    private LayoutGroup CreateGroup() => new(strategy, entries.Select(entry => new LayoutChild(entry.Layout)));
    private void Rebuild() => Host.ReplaceContent(CreateGroup());
    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(disposed, this);

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        entries.Clear();
        Host.Dispose();
    }

    private sealed record Entry(ILayoutParticipant Layout, CrystalButton? SharedButton);
}
