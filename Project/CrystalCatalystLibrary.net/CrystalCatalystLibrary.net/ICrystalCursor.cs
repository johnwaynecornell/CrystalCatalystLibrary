namespace CrystalCatalystLibrary.net;

public enum CrystalCursorKind
{
    None,
    Standard,
    Custom
}

/// <summary>A UI-thread cursor provider independent of rendering and input targets.</summary>
public interface ICrystalCursor
{
    /// <summary>The current preference. Querying the kind must not realize pixels.</summary>
    CrystalCursorKind CursorKind { get; }

    CrystalCursor GetStandardCursor() => throw new NotSupportedException();

    /// <summary>Returns provider-owned pixels stable through synchronous cursor application.</summary>
    /// <remarks>The caller must not retain, mutate, or dispose the returned data. The hotspot must be inside the image.</remarks>
    (PixData pix, int hot_x, int hot_y) GetCustomCursor() => throw new NotSupportedException();

    /// <summary>Raised on the UI thread when the preference, pixels, or hotspot may have changed.</summary>
    event Action? CursorChanged;

    /// <summary>Called on the window thread when this becomes the effective provider, with window uptime in seconds.</summary>
    void CursorActivated(double timeSeconds) { }

    /// <summary>Called on the window thread when this ceases to be effective or the session closes, with window uptime in seconds.</summary>
    void CursorDeactivated(double timeSeconds) { }

    /// <summary>Called while effective during window idle, using the same time basis as ICrystal.OnIdle.</summary>
    void CursorTick(double timeSeconds) { }

    /// <summary>Returns the effective provider identity, or null to inherit. Composite providers can return a descendant.</summary>
    ICrystalCursor? ResolveCursor() => CursorKind == CrystalCursorKind.None ? null : this;
}

/// <summary>An explicit request to inherit the containing cursor.</summary>
public sealed class InheritedCrystalCursor : ICrystalCursor
{
    public static InheritedCrystalCursor Instance { get; } = new();
    private InheritedCrystalCursor() { }
    public CrystalCursorKind CursorKind => CrystalCursorKind.None;
    public event Action? CursorChanged { add { } remove { } }
}

/// <summary>A changeable standard cursor preference that can be shared between controls.</summary>
public sealed class StandardCrystalCursor(CrystalCursor value) : ICrystalCursor
{
    private CrystalCursor current = value;

    public CrystalCursor Value
    {
        get => current;
        set
        {
            if (current == value) return;
            current = value;
            CursorChanged?.Invoke();
        }
    }

    public CrystalCursorKind CursorKind => CrystalCursorKind.Standard;
    public CrystalCursor GetStandardCursor() => current;
    public event Action? CursorChanged;
}

public delegate void CustomCrystalCursorDelegate(CustomCrystalCursor This, double time);

/// <summary>A cursor that uses caller-owned pixel data. The factory runs only on application of a changed frame.</summary>
public sealed class CustomCrystalCursor(Func<(PixData pix, int hot_x, int hot_y)> getFrame) : ICrystalCursor
{
    private readonly Func<(PixData pix, int hot_x, int hot_y)> frame =
        getFrame ?? throw new ArgumentNullException(nameof(getFrame));

    public CrystalCursorKind CursorKind => CrystalCursorKind.Custom;
    public (PixData pix, int hot_x, int hot_y) GetCustomCursor() => frame();
    public event Action? CursorChanged;
    public void Invalidate() => CursorChanged?.Invoke();

    public CustomCrystalCursorDelegate? OnCursorActivated { get; set; }
    public CustomCrystalCursorDelegate? OnCursorDeactivated { get; set; }
    public CustomCrystalCursorDelegate? OnCursorTick { get; set; }

    private double _animationStartSeconds;
    private double _animationClockSeconds;
    private double _lastAnimationClockSeconds;

    public double AnimationTime => _animationClockSeconds - _animationStartSeconds;
    public double DeltaTime => _animationClockSeconds - _lastAnimationClockSeconds;
    public double TickInterval { get; set; } = 0;

    public void CursorActivated(double timeSeconds)
    {
        _animationStartSeconds = timeSeconds;
        _lastAnimationClockSeconds = timeSeconds;
        _animationClockSeconds = timeSeconds;
        OnCursorActivated?.Invoke(this, timeSeconds);
    }

    public void CursorDeactivated(double timeSeconds)
    {
        _lastAnimationClockSeconds = _animationClockSeconds;
        _animationClockSeconds = timeSeconds;
        OnCursorDeactivated?.Invoke(this, timeSeconds);
    }

    public void CursorTick(double timeSeconds)
    {
        if (timeSeconds - _animationClockSeconds < TickInterval)
            return;
        
        _lastAnimationClockSeconds = _animationClockSeconds;
        _animationClockSeconds = timeSeconds;
        OnCursorTick?.Invoke(this, timeSeconds);
    }
}
