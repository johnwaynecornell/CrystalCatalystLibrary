using SkiaSharp;

namespace CrystalCatalystLibrary.net;

/// <summary>Read-only caret geometry in editor-local coordinates, before viewport clipping.</summary>
/// <param name="TextOffset">UTF-16 insertion offset in the editor text.</param>
/// <param name="Position">Horizontal insertion position and line baseline.</param>
/// <param name="LineBounds">Vertical extent of the visual line across the text viewport.</param>
/// <param name="InsertionCell">Extent of the next grapheme or a space-sized cell at the end of a visual line.</param>
/// <param name="Viewport">The padded text viewport.</param>
/// <param name="Color">The effective caret color.</param>
public readonly record struct CrystalCaretVisual(int TextOffset, SKPoint Position, SKRect LineBounds,
    SKRect InsertionCell, SKRect Viewport, SKColor Color);
