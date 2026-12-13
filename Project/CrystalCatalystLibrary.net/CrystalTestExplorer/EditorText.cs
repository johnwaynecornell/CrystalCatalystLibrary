using System.Text;

namespace CrystalTestExplorer;

internal static class EditorText
{
    internal static string? PrintableKey(int key, bool windows)
    {
        if (!windows && (key & unchecked((int)0xff000000)) == 0x01000000) key &= 0x00ffffff;
        else if (windows ? key >= 0xfe00 : key > 0xff) return null;
        if (!Rune.TryCreate(key, out var rune) || Rune.IsControl(rune) ||
            key is 0x2028 or 0x2029) return null;
        return rune.ToString();
    }

    internal static string Clean(string input, bool multiline)
    {
        input = input.Replace("\r\n", "\n", StringComparison.Ordinal);
        var text = new StringBuilder(input.Length);
        foreach (char ch in input)
        {
            if (ch is '\r' or '\n' or '\u2028' or '\u2029') text.Append(multiline ? '\n' : ' ');
            else if (ch == '\t' || !char.IsControl(ch)) text.Append(ch);
        }
        return text.ToString();
    }
}
