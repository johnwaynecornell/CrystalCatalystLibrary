using System.Runtime.InteropServices;
using CrystalCatalystLibrary.net;

namespace CrystalSkia.net;

// The window owns this transfer and releases it only after native clipboard calls unwind.
internal sealed class CrystalClipboardTransfer : IDisposable
{
    private readonly CrystalWindow window;
    private readonly int thread = Environment.CurrentManagedThreadId;
    private DataInterchange? offer;
    private IReadOnlyDictionary<string, byte[]>? payloads;
    private string? error;
    private bool busy;
    private bool writing;

    internal CrystalClipboardTransfer(CrystalWindow window)
    {
        this.window = window;
        window.OnClipboardProvideChosen = Provide;
        window.OnDataInterchangeError = (_, data, message) =>
        {
            if (data == offer)
            {
                if (writing) error = message;
                else ProvideFailed?.Invoke(message);
            }
            else if (busy && !writing && data.isClipboard())
            {
                error = message;
            }
        };
    }

    internal event Action<string>? ProvideFailed;

    internal (string Format, byte[] Bytes)? Read(IReadOnlyList<string> formats)
    {
        Begin();
        try
        {
            using var data = window.ClipboardPaste();
            if (window.hasClosed) return null;
            CheckError();
            foreach (string format in formats)
            {
                if (!data.FormatExists(format)) continue;

                data.Select(format);
                if (window.hasClosed) return null;
                CheckError();
                data.SelectionReveal(out string received, out var address, out var size);
                if (address == IntPtr.Zero) continue;

                var bytes = new byte[checked((int)size)];
                Marshal.Copy(address, bytes, 0, bytes.Length);
                return (received, bytes);
            }
            return null;
        }
        finally { busy = false; }
    }

    internal IReadOnlyList<string> Formats()
    {
        Begin();
        try
        {
            using var data = window.ClipboardPaste();
            CheckError();
            var result = new List<string>();
            if (window.hasClosed) return result;
            for (var node = data.FormatEnum(); node != IntPtr.Zero; node = DataInterchange.FormatEnumNext(node))
            {
                DataInterchange.FormatEnumText(node, out string name);
                result.Add(name);
            }
            return result.AsReadOnly();
        }
        finally { busy = false; }
    }

    internal void Write(IReadOnlyDictionary<string, byte[]> formats)
    {
        Begin();
        writing = true;
        var previous = offer;
        var previousPayloads = payloads;
        DataInterchange? next = null;
        try
        {
            if (formats.Count == 0) throw new ArgumentException("Offer at least one clipboard format.", nameof(formats));
            var snapshot = formats.ToDictionary(pair => pair.Key, pair => (byte[])pair.Value.Clone(), StringComparer.Ordinal);
            next = DataInterchange.Create();
            foreach (string format in snapshot.Keys) next.FormatAdd(format);
            offer = next;
            payloads = snapshot;
            if (OperatingSystem.IsWindows()) window.ClipboardCopyPersist(next);
            else window.ClipboardCopy(next);
            CheckError();
            previous?.Dispose();
        }
        catch
        {
            offer = previous;
            payloads = previousPayloads;
            next?.Dispose();
            throw;
        }
        finally { busy = writing = false; }
    }

    private void Begin()
    {
        if (Environment.CurrentManagedThreadId != thread)
            throw new InvalidOperationException("Clipboard access requires the window thread.");
        if (busy) throw new InvalidOperationException("A clipboard request is already in progress.");
        busy = true;
        error = null;
    }

    private void CheckError()
    {
        if (error is { } message) throw new InvalidOperationException(message);
    }

    private void Provide(CrystalWindow _, DataInterchange data, string format)
    {
        if (data != offer || payloads is null || !payloads.TryGetValue(format, out var bytes)) return;

        var address = Marshal.AllocHGlobal(Math.Max(1, bytes.Length));
        try
        {
            Marshal.Copy(bytes, 0, address, bytes.Length);
            data.SelectionSet(format, address, (IntPtr)bytes.Length);
        }
        finally { Marshal.FreeHGlobal(address); }
    }

    public void Dispose()
    {
        offer?.Dispose();
        offer = null;
        payloads = null;
    }
}
