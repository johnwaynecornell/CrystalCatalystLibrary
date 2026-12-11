using System.Text.Json.Nodes;
using CrystalCatalystLibrary.net;

namespace CrystalSkia.net;

public sealed partial class CrystalSplitter : ICrystalStatePersist
{
    private float keyboardStep = 8;

    /// <summary>Logical pixels per arrow key press. Shift moves four steps.</summary>
    public float KeyboardStep
    {
        get => keyboardStep;
        set
        {
            if (!float.IsFinite(value) || value <= 0) throw new ArgumentOutOfRangeException(nameof(value));
            keyboardStep = value;
        }
    }

    public JsonObject CaptureState()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        return new JsonObject { ["version"] = 1, ["ratio"] = Ratio };
    }

    public void RestoreState(JsonObject state)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentNullException.ThrowIfNull(state);
        if (state["version"] is not JsonValue version || !version.TryGetValue<int>(out int number) || number != 1 ||
            state["ratio"] is not JsonValue value || !TryReadRatio(value, out float restored))
            throw new ArgumentException("Invalid or unsupported CrystalSplitter state.", nameof(state));
        Ratio = restored;
    }

    private static bool TryReadRatio(JsonValue value, out float result)
    {
        if (value.TryGetValue<double>(out double number))
        {
            result = (float)number;
            return double.IsFinite(number) && number >= 0 && number <= 1;
        }
        if (value.TryGetValue(out result)) return float.IsFinite(result) && result >= 0 && result <= 1;
        if (!value.TryGetValue<int>(out int integer) || integer is not (0 or 1)) return false;
        result = integer;
        return true;
    }

    private void AdjustFromKeyboard(KeyCode key, bool shift, bool control)
    {
        if (control || AcceptedSplit is not { } split) return;
        int direction = (Horizontal, key) switch
        {
            (true, KeyCode.Left or KeyCode.KP_Left) or (false, KeyCode.Up or KeyCode.KP_Up) => -1,
            (true, KeyCode.Right or KeyCode.KP_Right) or (false, KeyCode.Down or KeyCode.KP_Down) => 1,
            _ => 0
        };
        if (direction == 0) return;
        double extent = (Horizontal ? split.Size.Width : split.Size.Height) - (double)style.DividerExtent;
        if (extent <= 0) return;
        double position = Horizontal ? split.RegionA.Width : split.RegionA.Height;
        double next = position + direction * (double)keyboardStep * (shift ? 4 : 1);
        Ratio = (float)Math.Clamp(next / extent, 0, 1);
    }
}
