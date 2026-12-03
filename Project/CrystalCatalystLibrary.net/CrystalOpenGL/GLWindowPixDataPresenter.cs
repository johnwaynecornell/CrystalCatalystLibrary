using CrystalCatalystLibrary.net;
using Silk.NET.OpenGL;

namespace CrystalOpenGL;

/// <summary>Presents caller-owned packed RGBA8 pixels through a Crystal window's OpenGL context.</summary>
public sealed class GLWindowPixDataPresenter : IDisposable
{
    private readonly CrystalWindow window;
    private readonly GL gl;
    private readonly GLPixDataPresenter presenter;
    private bool disposed;

    public GLWindowPixDataPresenter(CrystalWindow window)
    {
        this.window = window;
        if (!window.GLInitVersioned(3, 3))
            throw new InvalidOperationException("Could not initialize OpenGL 3.3.");
        window.GLMakeCurrent();
        gl = GL.GetApi(window.GLGetProcAddress);
        try { presenter = new GLPixDataPresenter(gl); }
        catch { gl.Dispose(); throw; }
    }

    public string? LastError => presenter.LastError;

    public bool Present(IntPtr pixels, IntPtr bytes, int width, int height)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        window.GLMakeCurrent();
        presenter.SetViewport(width, height);
        var data = new PixData { pix_format = "rgba:int8", pix_data = pixels, pix_data_length = bytes,
            width = width, height = height };
        try
        {
            if (!presenter.Present(ref data)) return false;
            window.GLPresent();
            return true;
        }
        finally { data.Dispose(); }
    }

    /// <summary>Release the presenter before the native window destroys its GL context.</summary>
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        try
        {
            window.GLMakeCurrent();
            presenter.Dispose();
        }
        finally { gl.Dispose(); }
    }
}
