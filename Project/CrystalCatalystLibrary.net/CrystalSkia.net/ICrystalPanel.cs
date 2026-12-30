using CrystalCatalystLibrary.net;
using JWCEssentials.net.Binding;

namespace CrystalSkia.net;

/// <summary>An application composition that can run in a panel window or be embedded in another panel.</summary>
public interface ICrystalPanel : IDisposable, ICrystalInvalidation
{
    CrystalLayoutHost Host { get; }

    void ShowStatus(string message) { }

    /// <summary>Called after the root host has dispatched idle to its active controls.</summary>
    /// <remarks>Embedded panels can forward this notification without dispatching idle to controls again.</remarks>
    void AfterIdle() { }

    /// <summary>Invoked on the window thread before a user or posted close. False declines/defer closure.</summary>
    /// <remarks>Dispose is forced teardown. Later request closure through the host or services, not from this callback.</remarks>
    bool OnCloseRequested() => true;
}

/// <summary>Optional services supplied to a panel by its owner.</summary>
public sealed class CrystalPanelServices
{
    /// <summary>Post a new negotiated close request on the window thread; optional for embedded panels.</summary>
    public Action? RequestClose { get; init; }
    public Func<string, BoundVar<string?>?>? GetClipboard { get; init; }
    public Func<CrystalClipboardTextFormat, BoundVar<string?>?>? GetClipboardText { get; init; }
    public Func<IReadOnlyList<string>?>? ClipboardFormats { get; init; }
    /// <summary>Clipboard discovery for presentation availability. Null means unavailable or unknown.</summary>
    public IReadOnlyList<string>? DiscoverClipboardFormats()
    {
        try { return ClipboardFormats?.Invoke(); }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException) { return null; }
    }
    public Func<IReadOnlyList<string>, (string Format, byte[] Bytes)?>? ReadClipboardData { get; init; }
    public Action<IReadOnlyDictionary<string, byte[]>>? WriteClipboardData { get; init; }
    public Func<CrystalImageClipboardBinding?>? GetImageClipboard { get; init; }
    public Func<string?>? ReadClipboard { get; init; }
    public Action<string>? WriteClipboard { get; init; }
}
