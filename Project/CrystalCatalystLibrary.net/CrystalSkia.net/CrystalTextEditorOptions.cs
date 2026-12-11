namespace CrystalCatalystLibrary.net;

/// <summary>Behavior and text layout for a CrystalTextEditor.</summary>
public sealed record CrystalTextEditorOptions
{
    public bool MultiLine { get; init; }
    public bool WordWrap { get; init; }
    public bool IsReadOnly { get; init; }
    public bool AcceptsTab { get; init; }
    public int TabSize { get; init; } = CrystalSkia.net.GlyphLine.DefaultTabSize;
}
