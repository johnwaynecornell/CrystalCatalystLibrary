using CrystalCatalystLibrary.net;
using CrystalLayout;
using CrystalOpenGL;
using SkiaSharp;

namespace CrystalSkia.net;

/// <summary>Runs a panel in a native Crystal window after Application.Init, on the window thread.</summary>
public sealed class CrystalPanelWindow : IDisposable
{
    private CrystalPanelSession? session;
    private CrystalTextClipboard? clipboard;
    private GLWindowPixDataPresenter? gl;
    private bool retained, closed, nativeCapture;
    private int clipboardCalls;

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
        GLPresent = options.GLPresent;
        Window = CrystalWindow.Create(width, height, title);
        ICrystalPanel? panel = null;
        try
        {
            Window.OnClose = _ => CloseCore();
            Window.ApplicationRetain();
            retained = true;
            if (supplyClipboard)
            {
                clipboard = new CrystalTextClipboard(Window);
                clipboard.ProvideFailed += ReportStatus;
            }

            panel = createPanel(supplyClipboard ? new CrystalPanelServices
                { ReadClipboard = ReadClipboard, WriteClipboard = WriteClipboard } : new())
                ?? throw new InvalidOperationException("The panel factory returned null.");
            session = new CrystalPanelSession(panel, ownsPanel, options, Window.QueueRedraw, Present);
            if (GLPresent)
            {
                try { gl = new GLWindowPixDataPresenter(Window); }
                catch (Exception error) when (CanFallback(error))
                {
                    ReportStatus($"OpenGL unavailable: {error.Message}");
                }
            }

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
    /// <summary>Whether OpenGL presentation was requested at construction.</summary>
    public bool GLPresent { get; }
    public bool IsGLPresentActive => gl is not null;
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
        Window.OnResize = (_, width, height) => session?.Resize(width, height);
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

    private void Present(SKBitmap bitmap)
    {
        if (closed) return;
        var pixels = bitmap.GetPixels();
        var bytes = (IntPtr)bitmap.ByteCount;
        if (gl is { } presenter)
        {
            string? error;
            try
            {
                if (presenter.Present(pixels, bytes, bitmap.Width, bitmap.Height)) return;
                error = presenter.LastError;
            }
            catch (Exception exception) when (CanFallback(exception)) { error = exception.Message; }
            gl = null;
            presenter.Dispose();
            ReportStatus($"OpenGL presentation failed: {error ?? "unknown error"}");
        }
        if (!closed) Window.PresentImage("rgba:int8", pixels, bytes, bitmap.Width, bitmap.Height);
    }

    private static bool CanFallback(Exception error) =>
        error is not (OutOfMemoryException or AccessViolationException);

    private string? ReadClipboard() => WithClipboard(clipboard => clipboard.ReadText());

    private void WriteClipboard(string value) => WithClipboard(clipboard =>
    {
        clipboard.WriteText(value);
        return true;
    });

    private T? WithClipboard<T>(Func<CrystalTextClipboard, T> operation)
    {
        if (closed || clipboard is not { } service) return default;
        clipboardCalls++;
        try { return operation(service); }
        catch (InvalidOperationException error) { ReportStatus(error.Message); return default; }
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
        Window.OnMouseMove = null;
        Window.OnMouseUp = null;
        Window.OnMouseLeave = null;
        Window.OnFocusOut = null;
        Window.OnKeyDown = null;
        Window.OnKeyUp = null;
        Window.OnIdle = null;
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
            try { gl?.Dispose(); }
            finally
            {
                gl = null;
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
