using CrystalCatalystLibrary.net;

namespace CrystalSkia.net;

// A control borrows an assigned provider. Only observed controls subscribe to it.
internal sealed class CrystalCursorSlot : IDisposable
{
    private ICrystalCursor? provider;
    private Action? changed;
    private bool disposed;

    internal ICrystalCursor? Provider
    {
        get => provider;
        set
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (ReferenceEquals(provider, value)) return;
            Unsubscribe();
            provider = value;
            Subscribe();
            Notify();
        }
    }

    internal event Action? Changed
    {
        add
        {
            if (value is null || disposed) return;
            bool first = changed is null;
            changed += value;
            if (first) Subscribe();
        }
        remove
        {
            if (changed is null) return;
            var remaining = changed - value;
            if (remaining is null) Unsubscribe();
            changed = remaining;
        }
    }

    internal ICrystalCursor? Resolve() => provider?.ResolveCursor();
    private void Subscribe() { if (changed is not null && provider is not null) provider.CursorChanged += Notify; }
    private void Unsubscribe() { if (changed is not null && provider is not null) provider.CursorChanged -= Notify; }
    private void Notify() => changed?.Invoke();

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Unsubscribe();
        provider = null;
        var listeners = changed;
        changed = null;
        listeners?.Invoke();
    }
}
