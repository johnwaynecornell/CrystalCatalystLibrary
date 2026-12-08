namespace CrystalCatalystLibrary.net;

/// <summary>Requests work from a consumer when a Crystal element changes.</summary>
public interface ICrystalInvalidation
{
    /// <summary>Requests layout renegotiation and repaint when saved geometry may be stale.</summary>
    event Action? LayoutChanged;

    /// <summary>Requests repaint while preserving otherwise valid geometry.</summary>
    event Action? RedrawRequested;
}
