using System.Text.Json.Nodes;

namespace CrystalCatalystLibrary.net;

/// <summary>An optional capability for preserving meaningful Crystal element state.</summary>
public interface ICrystalStatePersist
{
    /// <summary>Returns an independent JSON snapshot without changing the element.</summary>
    JsonObject CaptureState();

    /// <summary>
    /// Restores state into a configured element without modifying or retaining the input.
    /// Rejects invalid or unsupported snapshots with <see cref="ArgumentException"/>.
    /// </summary>
    void RestoreState(JsonObject state);
}
