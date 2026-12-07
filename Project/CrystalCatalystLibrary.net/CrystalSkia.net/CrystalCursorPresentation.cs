using CrystalCatalystLibrary.net;

namespace CrystalSkia.net;

// The presenter retains provider identity and revision only. Pixel data is borrowed for the callback.
internal sealed class CrystalCursorPresentation(
    Action<CrystalCursor> standard,
    Action<PixData, int, int> custom,
    Func<double> uptimeSeconds) : IDisposable
{
    private ICrystalCursor? active;
    private long revision;
    private long appliedRevision;
    private bool customApplied;
    private bool updating;
    private bool disposed;
    private CrystalCursor lastStandard = CrystalCursor.Default;

    internal void Reconcile(Func<ICrystalCursor?> resolve, double? tickTime = null)
    {
        if (disposed || updating) return;
        updating = true;
        double? transitionTime = tickTime;
        try
        {
            // A callback can redirect selection. Defer unstable selections to the next safe point.
            for (int attempt = 0; attempt < 32 && !disposed; attempt++)
            {
                var provider = resolve();
                if (disposed) return;
                if (!ReferenceEquals(active, provider))
                {
                    transitionTime ??= uptimeSeconds();
                    if (active is not null) Deactivate(transitionTime.Value);
                    else if (provider is not null)
                    {
                        active = provider;
                        active.CursorChanged += Invalidate;
                        active.CursorActivated(transitionTime.Value);
                    }
                    continue;
                }

                if (provider is not null && tickTime is double time)
                {
                    tickTime = null;
                    provider.CursorTick(time);
                    continue;
                }

                Apply(provider);
                return;
            }
        }
        finally { updating = false; }
    }

    private void Apply(ICrystalCursor? provider)
    {
        if (provider is { CursorKind: CrystalCursorKind.Custom })
        {
            if (customApplied && revision == appliedRevision) return;

            long applyingRevision = revision;
            var (pix, x, y) = provider.GetCustomCursor();
            if (disposed) return;
            if (!pix || pix.pix_data_length.ToInt64() <= 0 || pix.width <= 0 || pix.height <= 0)
                throw new ArgumentException("A custom cursor needs a nonempty pixel buffer.");
            if ((uint)x >= (uint)pix.width || (uint)y >= (uint)pix.height)
                throw new ArgumentOutOfRangeException(nameof(provider), "The cursor hotspot must be inside its image.");

            custom(pix, x, y);
            customApplied = true;
            appliedRevision = applyingRevision;
            return;
        }

        var value = provider is { CursorKind: CrystalCursorKind.Standard }
            ? provider.GetStandardCursor() : CrystalCursor.Default;
        if (!disposed && (customApplied || lastStandard != value))
        {
            standard(value);
            lastStandard = value;
            customApplied = false;
        }
    }

    private void Invalidate() => revision++;

    private void Deactivate(double timeSeconds)
    {
        var previous = active!;
        active = null;
        previous.CursorChanged -= Invalidate;
        // Reentry may have new pixels even if the same provider is selected again.
        Invalidate();
        previous.CursorDeactivated(timeSeconds);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (active is not null) Deactivate(uptimeSeconds());
    }
}
