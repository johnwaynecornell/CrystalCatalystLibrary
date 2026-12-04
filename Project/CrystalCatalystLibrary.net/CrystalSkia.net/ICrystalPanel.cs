namespace CrystalSkia.net;

/// <summary>An application composition that can run in a panel window or be embedded in another panel.</summary>
public interface ICrystalPanel : IDisposable
{
    CrystalLayoutHost Host { get; }
    event Action? LayoutChanged;
    event Action? RedrawRequested;

    void ShowStatus(string message) { }

    /// <summary>Called after the root host has dispatched idle to its active controls.</summary>
    /// <remarks>Embedded panels can forward this notification without dispatching idle to controls again.</remarks>
    void AfterIdle() { }
}

/// <summary>Optional services supplied to a panel by its owner.</summary>
public sealed class CrystalPanelServices
{
    public Func<string?>? ReadClipboard { get; init; }
    public Action<string>? WriteClipboard { get; init; }
}
