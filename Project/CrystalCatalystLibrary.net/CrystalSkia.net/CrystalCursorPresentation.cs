using CrystalCatalystLibrary.net;

namespace CrystalSkia.net;

// The presenter retains provider identity and revision only. Pixel data is borrowed for the callback.
internal sealed class CrystalCursorPresentation(
    Action<CrystalCursor> standard,
    Action<PixData, int, int> custom) : IDisposable
{
    private ICrystalCursor? observed;
    private long revision;
    private long appliedRevision;
    private bool customApplied;
    private bool applying;
    private bool disposed;
    private CrystalCursor lastStandard = CrystalCursor.Default;

    internal void Reconcile(ICrystalCursor? provider)
    {
        if (disposed || applying) return;
        applying = true;
        try
        {
            if (provider is { CursorKind: CrystalCursorKind.Custom })
            {
                if (!ReferenceEquals(observed, provider))
                {
                    Observe(provider);
                    customApplied = false;
                }
                if (customApplied && revision == appliedRevision) return;

                long applyingRevision = revision;
                var (pix, x, y) = provider.GetCustomCursor();
                if (!pix || pix.pix_data_length.ToInt64() <= 0 || pix.width <= 0 || pix.height <= 0)
                    throw new ArgumentException("A custom cursor needs a nonempty pixel buffer.");
                if ((uint)x >= (uint)pix.width || (uint)y >= (uint)pix.height)
                    throw new ArgumentOutOfRangeException(nameof(provider), "The cursor hotspot must be inside its image.");

                if (disposed) return;
                custom(pix, x, y);
                appliedRevision = applyingRevision;
                customApplied = true;
                return;
            }

            var value = provider is { CursorKind: CrystalCursorKind.Standard }
                ? provider.GetStandardCursor() : CrystalCursor.Default;
            if (customApplied || observed is not null || lastStandard != value)
            {
                if (disposed) return;
                standard(value);
                lastStandard = value;
                customApplied = false;
                Observe(null);
            }
        }
        finally { applying = false; }
    }

    private void Observe(ICrystalCursor? provider)
    {
        if (observed is not null) observed.CursorChanged -= Invalidate;
        observed = provider;
        if (observed is not null) observed.CursorChanged += Invalidate;
    }

    private void Invalidate() => revision++;

    public void Dispose()
    {
        disposed = true;
        Observe(null);
    }
}
