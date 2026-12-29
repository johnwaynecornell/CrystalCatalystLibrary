using CrystalCatalystLibrary.net;
using CrystalLayout;
using SkiaSharp;

namespace CrystalSkia.net;

/// <summary>Runs a panel in a native Crystal window after Application.Init, on the window thread.</summary>
public sealed class CrystalPanelWindow : IDisposable
{
    private CrystalPanelSession? session;
    private CrystalClipboardTransfer? clipboard;
    private readonly CrystalPanelWindowOptions options;
    private bool retained, closed, nativeCapture, closeHandlerAttached;
    private int clipboardCalls;
    private readonly int windowThread = Environment.CurrentManagedThreadId;

    public CrystalPanelWindow(Func<CrystalPanelServices, ICrystalPanel> createPanel, string title,
        int width, int height, CrystalPanelWindowOptions? options = null)
        : this(createPanel, title, width, height, options, ownsPanel: true, supplyClipboard: true) { }

    /// <summary>Hosts an existing panel, borrowed by default. It keeps its own services.</summary>
    public CrystalPanelWindow(ICrystalPanel panel, string title, int width, int height,
        CrystalPanelWindowOptions? options = null, bool ownsPanel = false)
        : this(ExistingPanel(panel), title, width, height, options, ownsPanel, supplyClipboard: false) { }

    private CrystalPanelWindow(Func<CrystalPanelServices, ICrystalPanel> createPanel, string title,
        int width, int height, CrystalPanelWindowOptions? options, bool ownsPanel, bool supplyClipboard)
    {
        ArgumentNullException.ThrowIfNull(createPanel);
        ArgumentNullException.ThrowIfNull(title);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        options ??= new CrystalPanelWindowOptions();
        options.Validate();
        this.options = options;
        Window = CrystalWindow.Create(width, height, title);
        ICrystalPanel? panel = null;
        try
        {
            Window.OnClose = _ => CloseCore();
            Window.ApplicationRetain();
            retained = true;
            panel = createPanel(supplyClipboard ? CreateServices() : new())
                ?? throw new InvalidOperationException("The panel factory returned null.");
            session = new CrystalPanelSession(panel, ownsPanel, options, Window.QueueRedraw, Present, ReleaseNativeCapture,
                new CrystalCursorPresentation(Window.SetStandardCursor, ApplyCustomCursor, Window.uptimeSeconds));
            Window.OnCloseRequested = _ =>
            {
                try { return session?.CanClose() == true ? 1 : 0; }
                catch (Exception error)
                {
                    // Never unwind a managed policy exception through the native event loop.
                    try { ReportStatus("Close request failed: " + error.Message); } catch { }
                    return 0;
                }
            };
            closeHandlerAttached = true;
            AttachCallbacks();
            session.Resize(width, height);
            session.FocusRoot();
        }
        catch
        {
            try { if (ownsPanel && session is null) panel?.Dispose(); }
            finally { Dispose(); }
            throw;
        }
    }

    public CrystalWindow Window { get; }
    public LayoutProposition? Accepted => session?.Accepted is { IsCurrent: true } plan ? plan : null;

    public int Run()
    {
        ObjectDisposedException.ThrowIf(closed, this);
        Window.Show(true);
        return Application.Run();
    }

    public void Relocate() => session?.Relocate();
    public void RequestLayout() => session?.RequestLayout();
    public void RequestRedraw() => session?.RequestRedraw();
    public void TextInput(string value) => session?.TextInput(value);

    /// <summary>Post another negotiated request. Dispose remains unconditional.</summary>
    public void RequestClose()
    {
        if (Environment.CurrentManagedThreadId != windowThread)
            throw new InvalidOperationException("Close requests require the window thread.");
        if (!closed && session is { IsNegotiatingClose: false }) Window.PostClose();
    }

    public void CancelCapture()
    {
        ReleaseNativeCapture();
        session?.CancelCapture();
    }

    private static Func<CrystalPanelServices, ICrystalPanel> ExistingPanel(ICrystalPanel panel)
    {
        ArgumentNullException.ThrowIfNull(panel);
        return _ => panel;
    }

    private void AttachCallbacks()
    {
        Window.OnResize = (w, width, height) => session?.Resize(width, height, w.uptimeSeconds());
        Window.OnDraw = _ => session?.Draw();
        Window.OnMouseDown = (w, button, x, y) =>
        {
            bool routed = session?.PointerDown(x, y, (CrystalMouseButton)button) == true;
            // X11 already applies an implicit pointer grab on button press.
            if (!closed && routed && OperatingSystem.IsWindows())
            {
                w.MouseCapture();
                nativeCapture = true;
            }
        };
        Window.OnMouseEnter = _ => session?.ReconcileCursor();
        Window.OnMouseMove = (_, x, y) => session?.PointerMove(x, y);
        Window.OnMouseUp = (_, button, x, y) =>
        {
            if (button == (int)CrystalMouseButton.Left) ReleaseNativeCapture();
            session?.PointerUp(x, y, (CrystalMouseButton)button);
        };
        Window.OnMouseLeave = _ => session?.PointerLeave();
        Window.OnFocusOut = _ => { ReleaseNativeCapture(); session?.FocusLost(); };
        Window.OnKeyDown = (_, code) => session?.KeyDown((KeyCode)code);
        Window.OnKeyUp = (_, code) => session?.KeyUp((KeyCode)code);
        Window.OnIdle = w => session?.Idle(w.uptimeSeconds());
    }

    private void ApplyCustomCursor(PixData pix, int hotX, int hotY)
    {
        if (!closed) Window.CursorPix(ref pix, hotX, hotY);
    }

    private void Present(SKBitmap bitmap)
    {
        if (closed) return;
        if (options.PresentOverride?.Invoke(Window, bitmap) == true || closed) return;
        Window.PresentImage("rgba:int8", bitmap.GetPixels(), (IntPtr)bitmap.ByteCount,
            bitmap.Width, bitmap.Height);
    }

    private CrystalPanelServices CreateServices()
    {
        clipboard = new CrystalClipboardTransfer(Window);
        clipboard.ProvideFailed += ReportStatus;
        var bindings = new CrystalClipboardBindings(
            formats => WithClipboard(transfer => transfer.Read(formats), writing: false),
            formats => WithClipboard(transfer => { transfer.Write(formats); return true; }, writing: true),
            message =>
            {
                if (Environment.CurrentManagedThreadId == windowThread) ReportStatus(message);
            });
        var text = bindings.GetText("text")!;
        return new CrystalPanelServices
        {
            RequestClose = RequestClose,
            GetClipboard = type => closed ? null : bindings.GetText(type),
            GetClipboardText = descriptor => closed ? null : bindings.GetText(descriptor),
            ClipboardFormats = () => WithClipboard(transfer => transfer.Formats(), writing: false),
            ReadClipboardData = formats => WithClipboard(transfer => transfer.Read(formats), writing: false),
            WriteClipboardData = formats =>
            {
                foreach (var name in formats.Keys) CrystalClipboardTextFormat.ValidateName(name);
                WithClipboard(transfer => { transfer.Write(formats); return true; }, writing: true);
            },
            GetImageClipboard = () => closed ? null : bindings.GetImage(),
            ReadClipboard = () =>
            {
                try { return text.Value; }
                catch (Exception error) when (error is InvalidOperationException or ArgumentException) { return null; }
            },
            WriteClipboard = value =>
            {
                try { text.Value = value; }
                catch (Exception error) when (error is InvalidOperationException or ArgumentException) { }
            }
        };
    }

    private T? WithClipboard<T>(Func<CrystalClipboardTransfer, T> operation, bool writing)
    {
        if (Environment.CurrentManagedThreadId != windowThread)
            throw new InvalidOperationException("Clipboard access requires the window thread.");
        if (closed || clipboard is not { } transfer)
        {
            if (writing) throw new ObjectDisposedException(nameof(CrystalPanelWindow));
            return default;
        }
        clipboardCalls++;
        try { return operation(transfer); }
        finally
        {
            clipboardCalls--;
            if (closed && clipboardCalls == 0) ReleaseClipboardAndHandle();
        }
    }

    private void ReportStatus(string message) => session?.Status(message);

    private void ReleaseNativeCapture()
    {
        if (!nativeCapture) return;
        nativeCapture = false;
        Window.MouseRelease();
    }

    private void CloseCore()
    {
        if (closed) return;
        closed = true;
        Window.hasClosed = true;
        Window.OnResize = null;
        Window.OnDraw = null;
        Window.OnMouseDown = null;
        Window.OnMouseEnter = null;
        Window.OnMouseMove = null;
        Window.OnMouseUp = null;
        Window.OnMouseLeave = null;
        Window.OnFocusOut = null;
        Window.OnKeyDown = null;
        Window.OnKeyUp = null;
        Window.OnIdle = null;
        if (closeHandlerAttached) { Window.OnCloseRequested = null; closeHandlerAttached = false; }
        Window.OnClose = null;
        ReleaseNativeCapture();
        if (clipboard is not null)
        {
            clipboard.ProvideFailed -= ReportStatus;
            Window.OnClipboardProvideChosen = null;
            Window.OnDataInterchangeError = null;
        }

        try { session?.Dispose(); }
        finally
        {
            session = null;
            try { options.ReleasePresenter?.Invoke(); }
            finally
            {
                try
                {
                    if (retained)
                    {
                        retained = false;
                        Window.ApplicationRelease();
                    }
                }
                finally
                {
                    // X11 can dispatch close while a clipboard request is pumping events.
                    if (clipboardCalls == 0) ReleaseClipboardAndHandle();
                }
            }
        }
    }

    private void ReleaseClipboardAndHandle()
    {
        var service = clipboard;
        clipboard = null;
        try { service?.Dispose(); }
        finally { Window.Dispose(); }
    }

    public void Dispose()
    {
        if (closed) return;
        try { Window.Close(); }
        finally { CloseCore(); }
    }
}
