using System.Runtime.InteropServices;
using System.Text;

namespace CrystalCatalystLibrary.net;

/// <summary>Plain-text clipboard for one Crystal window. Use on the window thread.</summary>
public sealed class CrystalTextClipboard : IDisposable
{
    private const string TextFormat = "text/plain";
    private static readonly string[] TextFormats = [TextFormat, "UTF8_STRING", "text/plain;charset=utf-8", "STRING", "TEXT"];
    private readonly CrystalWindow window;
    private DataInterchange? offered;
    private byte[]? bytes;
    private string? copyError;
    private string? pasteError;
    private bool reading;

    /// <summary>Attaches the window's clipboard provider and interchange error callbacks.</summary>
    public CrystalTextClipboard(CrystalWindow window)
    {
        this.window = window;
        window.OnClipboardProvideChosen = ProvideText;
        window.OnDataInterchangeError = (_, data, message) =>
        {
            if (data == offered) copyError = message;
            else if (reading) pasteError = message;
        };
    }

    /// <summary>Reports failures when another application requests the offered text.</summary>
    public event Action<string>? ProvideFailed;

    public void WriteText(string text)
    {
        if (offered == null)
        {
            offered = DataInterchange.Create();
            offered.FormatAdd(TextFormat);
        }

        var previous = bytes;
        bytes = Encoding.UTF8.GetBytes(text);
        copyError = null;
        try
        {
            if (OperatingSystem.IsWindows()) window.ClipboardCopyPersist(offered);
            else window.ClipboardCopy(offered);
            if (copyError is { } error) throw new InvalidOperationException(error);
        }
        catch
        {
            bytes = previous;
            throw;
        }
    }

    /// <summary>Reads the best advertised plain-text format. Returns null when unavailable.</summary>
    public string? ReadText()
    {
        // X11 pumps window events inside its clipboard calls.
        if (reading) return null;
        reading = true;
        pasteError = null;
        try
        {
            using var data = window.ClipboardPaste();
            ThrowIfPasteFailed();
            var format = Array.Find(TextFormats, data.FormatExists);
            if (format == null) return null;

            data.Select(format);
            ThrowIfPasteFailed();
            data.SelectionReveal(out var receivedFormat, out var address, out var size);
            if (address == IntPtr.Zero) return null;
            int length = checked((int)size);
            if (receivedFormat != "STRING") return Marshal.PtrToStringUTF8(address, length);
            var latin1 = new byte[length];
            Marshal.Copy(address, latin1, 0, length);
            return Encoding.Latin1.GetString(latin1);
        }
        finally { reading = false; }
    }

    private void ThrowIfPasteFailed()
    {
        if (pasteError is { } error) throw new InvalidOperationException(error);
    }

    private void ProvideText(CrystalWindow _, DataInterchange data, string format)
    {
        if (data != offered || format != TextFormat || bytes is not { } payload) return;
        try
        {
            var address = Marshal.AllocHGlobal(payload.Length);
            try
            {
                Marshal.Copy(payload, 0, address, payload.Length);
                data.SelectionSet(format, address, (IntPtr)payload.Length);
            }
            finally { Marshal.FreeHGlobal(address); }
        }
        catch (Exception ex)
        {
            copyError = ex.Message;
            ProvideFailed?.Invoke(ex.Message);
        }
    }

    public void Dispose()
    {
        offered?.Dispose();
        offered = null;
        bytes = null;
    }
}
