using CrystalCatalystLibrary.net;

namespace SlideScramble;

public partial class Window
{
    private readonly CrystalTextClipboard clipboard;
    private bool readingFilenameClipboard;
    private bool cancelFilenamePaste;

    private void CopyBoard() =>
        CopyToClipboard("Board", ClipboardJson.Board(MyGrid.Tiles));

    private void CopyLens() =>
        CopyToClipboard("Lens", ClipboardJson.Lens(MyGrid.Tiles, lensInteraction));

    private void CopyToClipboard(string subject, string? json)
    {
        string message = ClipboardJson.Copy(subject, json, WriteClipboardText, out bool copied);
        ShowNotification(message, copied ? NotificationKind.Confirmation :
            json == null ? NotificationKind.Warning : NotificationKind.Error);
    }

    private string? WriteClipboardText(string text)
    {
        clipboard.WriteText(text);
        return null;
    }

    private void PasteFilename()
    {
        if (readingFilenameClipboard) return;
        readingFilenameClipboard = true;
        cancelFilenamePaste = false;
        string originalText = filenameEditor.Text;
        int originalCaret = filenameEditor.Caret;
        int originalStart = filenameEditor.SelectionStart;
        int originalLength = filenameEditor.SelectionLength;
        try
        {
            string? text = clipboard.ReadText();
            if (cancelFilenamePaste || !filenameEditor.IsFocused || filenameEditor.Text != originalText ||
                filenameEditor.Caret != originalCaret || filenameEditor.SelectionStart != originalStart ||
                filenameEditor.SelectionLength != originalLength)
                return;

            if (string.IsNullOrEmpty(text))
            {
                ShowNotification("Clipboard has no text to paste.", NotificationKind.Warning);
                return;
            }

            filenameEditor.Paste(text);
        }
        catch (ArgumentException)
        {
            ShowNotification("Paste a single-line session filename.", NotificationKind.Warning);
        }
        finally { readingFilenameClipboard = false; }
    }
}
