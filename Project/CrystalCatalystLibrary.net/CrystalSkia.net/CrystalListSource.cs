using System.Drawing;
using System.Collections.ObjectModel;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using SkiaSharp;

namespace CrystalSkia.net;

/// <summary>A graphical binding that can be acquired and withdrawn independently of its logical owner.</summary>
public sealed record CrystalPresentation(ILayoutParticipant Layout, Action<SKCanvas>? Draw = null,
    ICrystal? Target = null, ICrystalInvalidation? Invalidation = null,
    Func<PointF, CrystalMouseButton, bool>? ScrollWheel = null)
{
    /// <summary>Adapts an editor and passes wheel input back to the list when the editor reaches its limit.</summary>
    public static CrystalPresentation ForEditor(CrystalTextEditor editor)
    {
        ArgumentNullException.ThrowIfNull(editor);
        var layout = new LayoutParticipant((owner, size, _) => [new(owner, size, "Editor")],
            (plan, at) => editor.Bounds = new RectangleF(at.X, at.Y, plan.Size.Width, plan.Size.Height));
        return new(layout, editor.OnDraw, editor, editor, (_, button) =>
        {
            var previous = editor.ScrollOffset;
            switch (button)
            {
                case CrystalMouseButton.WheelDown: editor.ScrollBy(0, 48); break;
                case CrystalMouseButton.WheelUp: editor.ScrollBy(0, -48); break;
                case CrystalMouseButton.WheelRight: editor.ScrollBy(48, 0); break;
                case CrystalMouseButton.WheelLeft: editor.ScrollBy(-48, 0); break;
            }
            return previous != editor.ScrollOffset;
        });
    }
}

/// <summary>A stable logical identity. Layout is available whether or not a presentation is acquired.</summary>
public interface ICrystalListItem
{
    ILayoutParticipant Layout { get; }

    /// <summary>Logical margins, alignment and orientation for the same stable layout participant.</summary>
    LayoutChild CollectionLayout => new(Layout);

    event Action? LayoutChanged;
    CrystalPresentation Acquire();
    void Release(CrystalPresentation presentation);
}

public class CrystalListItem : ICrystalListItem
{
    private readonly Func<CrystalPresentation> acquire;
    private readonly Action<CrystalPresentation> release;

    public CrystalListItem(ILayoutParticipant layout, Func<CrystalPresentation> acquire,
        Action<CrystalPresentation> release)
    {
        ArgumentNullException.ThrowIfNull(layout);
        Layout = layout;
        CollectionLayout = new(layout);
        this.acquire = acquire ?? throw new ArgumentNullException(nameof(acquire));
        this.release = release ?? throw new ArgumentNullException(nameof(release));
    }

    public ILayoutParticipant Layout { get; }
    public LayoutChild CollectionLayout
    {
        get;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (!ReferenceEquals(Layout, value.Participant))
                throw new ArgumentException("The collection child must describe the item's layout participant.", nameof(value));
            if (field == value) return;
            field = value;
            LayoutChanged?.Invoke();
        }
    }
    public event Action? LayoutChanged;
    public CrystalPresentation Acquire() => acquire();
    public void Release(CrystalPresentation presentation) => release(presentation);

    /// <summary>Publishes a logical spatial change. External revision sources must advance their own token first.</summary>
    public void InvalidateLayout()
    {
        switch (Layout)
        {
            case LayoutParticipant bounded: bounded.Invalidate(); break;
            case LayoutOfferParticipant partial: partial.Invalidate(); break;
        }
        LayoutChanged?.Invoke();
    }

    public static CrystalListItem Borrow(ILayoutParticipant layout, CrystalPresentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        return new(layout, () => presentation, _ => { });
    }

    public static CrystalListItem Borrow(ILayoutParticipant layout, CrystalButton button) =>
        Borrow(layout, new CrystalPresentation(button.Layout, button.OnDraw, button, button));

    public static CrystalListItem Borrow(ILayoutParticipant layout, CrystalLayoutHost host) =>
        Borrow(layout, new CrystalPresentation(host.Layout, host.OnDraw, host, host));

    public static CrystalListItem Borrow(ILayoutParticipant layout, CrystalText text) =>
        Borrow(layout, new CrystalPresentation(text.Layout, text.Draw, Invalidation: text));

    public static CrystalListItem Borrow(ILayoutParticipant layout, CrystalTextEditor editor) =>
        Borrow(layout, CrystalPresentation.ForEditor(editor));

    public static CrystalListItem Borrow(ILayoutParticipant layout, CrystalImage image) =>
        Borrow(layout, new CrystalPresentation(image.Layout, image.Draw, Invalidation: image));

    /// <summary>Balances typed resources even when their presentation descriptor cannot be produced.</summary>
    public static CrystalListItem Create<T>(ILayoutParticipant layout, Func<T> acquire,
        Func<T, CrystalPresentation> present, Action<T> release)
    {
        var lease = CreateLeaseCallbacks(acquire, present, release);
        return new(layout, lease.Acquire, lease.Release);
    }

    /// <summary>Creates a typed presentation lease with delegate-backed selection eligibility.</summary>
    public static CrystalListSelectableItem CreateSelectable<T>(ILayoutParticipant layout, Func<bool> canChoose,
        Func<T> acquire, Func<T, CrystalPresentation> present, Action<T> release)
    {
        var lease = CreateLeaseCallbacks(acquire, present, release);
        return new(layout, canChoose, lease.Acquire, lease.Release);
    }

    /// <summary>Associates delegate-backed selection eligibility with a borrowed presentation.</summary>
    public static CrystalListSelectableItem BorrowSelectable(ILayoutParticipant layout, Func<bool> canChoose,
        CrystalPresentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        return new(layout, canChoose, () => presentation, _ => { });
    }

    private static (Func<CrystalPresentation> Acquire, Action<CrystalPresentation> Release) CreateLeaseCallbacks<T>(
        Func<T> acquire, Func<T, CrystalPresentation> present, Action<T> release)
    {
        ArgumentNullException.ThrowIfNull(acquire);
        ArgumentNullException.ThrowIfNull(present);
        ArgumentNullException.ThrowIfNull(release);
        var leases = new Dictionary<CrystalPresentation, T>(ReferenceEqualityComparer.Instance);
        return (() =>
        {
            T resource = acquire();
            try
            {
                var presentation = present(resource) ?? throw new InvalidOperationException("No presentation was supplied.");
                leases.Add(presentation, resource);
                return presentation;
            }
            catch (Exception error)
            {
                try { release(resource); }
                catch (Exception cleanup) { throw new AggregateException(error, cleanup); }
                throw;
            }
        }, presentation =>
        {
            if (!leases.Remove(presentation, out var resource))
                throw new ArgumentException("This acquisition was already released or belongs to another item.", nameof(presentation));
            release(resource);
        });
    }
}

/// <summary>A list item whose selection eligibility comes from application code.</summary>
public sealed class CrystalListSelectableItem : CrystalListItem, ICrystalListSelectable
{
    private readonly Func<bool> canChoose;

    public CrystalListSelectableItem(ILayoutParticipant layout, Func<bool> canChoose,
        Func<CrystalPresentation> acquire, Action<CrystalPresentation> release) : base(layout, acquire, release)
    {
        this.canChoose = canChoose ?? throw new ArgumentNullException(nameof(canChoose));
    }

    public bool CanChoose => canChoose();
}

public interface ICrystalListSource
{
    IReadOnlyList<ICrystalListItem> Items { get; }
    event Action? CollectionChanged;
}

/// <summary>A mutable UI-thread collection with reference-unique item identities and a live read-only view.</summary>
public sealed class CrystalListSource : ICrystalListSource
{
    private readonly List<ICrystalListItem> items = [];
    private readonly HashSet<ICrystalListItem> identities = new(ReferenceEqualityComparer.Instance);
    private readonly ReadOnlyCollection<ICrystalListItem> view;

    public CrystalListSource() => view = items.AsReadOnly();
    public CrystalListSource(IEnumerable<ICrystalListItem> items) : this() => ReplaceAll(items);

    public IReadOnlyList<ICrystalListItem> Items => view;
    public event Action? CollectionChanged;

    public void Add(ICrystalListItem item) => Insert(items.Count, item);

    public void Insert(int index, ICrystalListItem item)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, items.Count);
        Validate(item);
        if (!identities.Add(item)) throw new ArgumentException("An item may occur only once.", nameof(item));
        items.Insert(index, item);
        CollectionChanged?.Invoke();
    }

    public bool Remove(ICrystalListItem item)
    {
        if (!identities.Remove(item)) return false;
        items.RemoveAt(items.FindIndex(existing => ReferenceEquals(existing, item)));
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

    public void Clear() => ReplaceAll([]);

    public void ReplaceAll(IEnumerable<ICrystalListItem> replacement)
    {
        ArgumentNullException.ThrowIfNull(replacement);
        var next = replacement.ToArray();
        var unique = new HashSet<ICrystalListItem>(ReferenceEqualityComparer.Instance);
        foreach (var item in next)
        {
            Validate(item);
            if (!unique.Add(item)) throw new ArgumentException("An item may occur only once.", nameof(replacement));
        }

        if (items.SequenceEqual(next, ReferenceEqualityComparer.Instance)) return;
        items.Clear();
        items.AddRange(next);
        identities.Clear();
        identities.UnionWith(unique);
        CollectionChanged?.Invoke();
    }

    private static void Validate(ICrystalListItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(item.Layout);
    }
}
