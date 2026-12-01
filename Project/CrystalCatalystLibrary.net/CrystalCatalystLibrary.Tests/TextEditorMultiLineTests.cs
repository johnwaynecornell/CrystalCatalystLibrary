using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalSkia.net;
using SkiaSharp;
using Xunit;

namespace CrystalCatalystLibrary.Tests;

public class TextEditorMultiLineTests
{
    [Fact]
    public void EnterSplitsAndDeletionJoinsAcrossLineBoundaries()
    {
        using var editor = NewEditor();
        editor.Text = "ab";
        Press(editor, KeyCode.Left);
        Press(editor, KeyCode.Enter);
        Assert.Equal("a\nb", editor.Text);
        Assert.Equal(2, editor.Caret);
        Press(editor, KeyCode.Left);
        Assert.Equal(1, editor.Caret);
        Press(editor, KeyCode.Right);
        Assert.Equal(2, editor.Caret);
        Press(editor, KeyCode.BackSpace);
        Assert.Equal("ab", editor.Text);
        Press(editor, KeyCode.KP_Enter);
        Press(editor, KeyCode.Left);
        Press(editor, KeyCode.Delete);
        Assert.Equal("ab", editor.Text);
        Press(editor, KeyCode.End);
        Press(editor, KeyCode.Enter);
        Assert.Equal("ab\n", editor.Text);
        Press(editor, KeyCode.Home);
        Assert.Equal(3, editor.Caret);
    }

    [Fact]
    public void VerticalMovementRecoversPreferredXAcrossAnEmptyLine()
    {
        using var editor = NewEditor();
        editor.Text = "abcdef\n\nabcdef";
        Press(editor, KeyCode.Left);
        Press(editor, KeyCode.Left);
        Assert.Equal(12, editor.Caret);
        Press(editor, KeyCode.Up, shift: true);
        Assert.Equal(7, editor.Caret);
        Press(editor, KeyCode.Up, shift: true);
        Assert.Equal(4, editor.Caret);
        Assert.Equal("ef\n\nabcd", editor.SelectedText);
        Press(editor, KeyCode.Down);
        Press(editor, KeyCode.Down);
        Assert.Equal(12, editor.Caret);
        Assert.Equal(0, editor.SelectionLength);
    }

    [Fact]
    public void ShiftDownFromFirstInsertionSelectsThroughTheEndOfTheLastLine()
    {
        using var editor = NewEditor();
        editor.Text = "first\n\nthird\nlast";
        Press(editor, KeyCode.Home);
        Press(editor, KeyCode.Up);
        Press(editor, KeyCode.Up);
        Press(editor, KeyCode.Up);
        Assert.Equal(0, editor.Caret);

        foreach (int expected in new[] { 6, 7, 13, editor.Text.Length })
        {
            Press(editor, KeyCode.Down, shift: true);
            Assert.Equal(expected, editor.Caret);
            Assert.Equal(editor.Text[..expected], editor.SelectedText);
        }
    }

    [Fact]
    public void ShiftUpFromTheFirstLineExtendsSelectionToTheStart()
    {
        using var editor = NewEditor();
        editor.Text = "first\nfirst";
        Press(editor, KeyCode.Up, shift: true);
        Assert.Equal(5, editor.Caret);
        Press(editor, KeyCode.Up, shift: true);
        Assert.Equal(0, editor.Caret);
        Assert.Equal(editor.Text, editor.SelectedText);
    }

    [Fact]
    public void MouseAndClipboardPreserveGraphemesAndLineBreaks()
    {
        using var editor = NewEditor();
        editor.Text = "a\u0301\r\ncd\r";
        editor.SetFocus(true);
        using var glyphs = new GlyphContext(() => editor.Font);
        var first = new GlyphLine("a\u0301", glyphs);
        var second = new GlyphLine("cd", glyphs);
        float origin = -Math.Min(first.Left, second.Left);
        var start = new PointF(origin, first.Ascent / 2);
        var end = new PointF(origin + second.GetCaretX(1), first.Ascent + first.Descent + second.Ascent / 2);
        editor.PointerDown(start, CrystalMouseButton.Left);
        editor.PointerMove(end);
        editor.PointerUp(end, CrystalMouseButton.Left);
        Assert.Equal(4, editor.Caret);
        Assert.Equal("a\u0301\nc", editor.SelectedText);

        string clipboard = "";
        editor.WriteClipboardText = value => clipboard = value;
        editor.RequestClipboardText = () => editor.Paste(clipboard.Replace("\n", "\r\n"));
        Press(editor, KeyCode.C, control: true);
        Assert.Equal("a\u0301\nc", clipboard);
        Assert.Equal("a\u0301\ncd\n", editor.Text);
        Press(editor, KeyCode.X, control: true);
        Assert.Equal("d\n", editor.Text);
        Press(editor, KeyCode.V, control: true);
        Assert.Equal("a\u0301\ncd\n", editor.Text);
        Press(editor, KeyCode.Left);
        Assert.Equal(3, editor.Caret);
        Press(editor, KeyCode.Left);
        Assert.Equal(2, editor.Caret);
        Press(editor, KeyCode.Left);
        Assert.Equal(0, editor.Caret);
    }

    [Fact]
    public void DragSelectionPaintsTheSameInsertionsThatHitTestingFinds()
    {
        using var font = new SKFont(SKTypeface.FromFamilyName("Arial"), 24);
        using var editor = new CrystalTextEditor(new RectangleF(0, 0, 200, 100), font)
        {
            MultiLine = true, Text = "WW\nii", AccentColor = Color.Blue
        };
        using var glyphs = new GlyphContext(() => font);
        var first = new GlyphLine("WW", glyphs);
        var second = new GlyphLine("ii", glyphs);
        float origin = -Math.Min(first.Left, second.Left);
        float secondTop = first.Ascent + first.Descent;
        var start = new PointF(origin + first.GetCaretX(1), first.Ascent / 2);
        var end = new PointF(origin + second.GetCaretX(1), secondTop + second.Ascent / 2);
        editor.SetFocus(true);
        editor.PointerDown(start, CrystalMouseButton.Left);
        editor.PointerMove(end);
        editor.PointerUp(end, CrystalMouseButton.Left);

        Assert.Equal("W\ni", editor.SelectedText);
        Assert.Equal(4, editor.Caret);
        using var bitmap = new SKBitmap(200, 100);
        using var canvas = new SKCanvas(bitmap);
        editor.OnDraw(canvas);
        int firstBottom = (int)secondTop - 2;
        int secondBottom = (int)(secondTop + second.Ascent + second.Descent) - 2;
        Assert.Equal(SKColors.Black, bitmap.GetPixel((int)(start.X / 2), firstBottom));
        Assert.Equal(SKColors.Blue, bitmap.GetPixel((int)(start.X + 2), firstBottom));
        int pastFirstHighlight = (int)(origin + first.Width + (first.Ascent + first.Descent) / 4) + 2;
        Assert.Equal(SKColors.Black, bitmap.GetPixel(pastFirstHighlight, firstBottom));
        Assert.Equal(SKColors.Blue, bitmap.GetPixel((int)(end.X - 2), secondBottom));
        Assert.Equal(SKColors.Black, bitmap.GetPixel((int)(end.X + 2), secondBottom));
        Assert.Equal(SKColors.Black, bitmap.GetPixel((int)(end.X / 2), secondBottom + 5));
    }

    [Fact]
    public void ScrollAndCaretVisibilityUseDocumentCoordinates()
    {
        using var editor = NewEditor();
        editor.Bounds = new RectangleF(20, 30, 30, 25);
        editor.Text = "a\nb\nc\n" + new string('W', 20);
        editor.SetFocus(true);
        Assert.True(editor.ScrollOffset.X > 0);
        Assert.True(editor.ScrollOffset.Y > 0);
        editor.PointerDown(new PointF(29.5f, 17), CrystalMouseButton.Left);
        editor.PointerUp(new PointF(29.5f, 17), CrystalMouseButton.Left);
        Assert.Equal(editor.Text.Length, editor.Caret);
        editor.ScrollBy(-10000, -10000);
        Assert.Equal(PointF.Empty, editor.ScrollOffset);
        editor.PointerDown(PointF.Empty, CrystalMouseButton.Left);
        editor.PointerUp(PointF.Empty, CrystalMouseButton.Left);
        Assert.Equal(0, editor.Caret);
        Press(editor, KeyCode.Down);
        Press(editor, KeyCode.Down);
        Press(editor, KeyCode.Down);
        Assert.Equal(0, editor.ScrollOffset.X);
        Assert.True(editor.ScrollOffset.Y > 0);
    }

    [Fact]
    public void TransitionPreservesTextAndMultilineCommitIsExplicit()
    {
        using var editor = new CrystalTextEditor(new RectangleF(0, 0, 200, 100));
        Assert.False(editor.MultiLine);
        var defaults = new AnsiSkiaRenderer();
        Assert.Equal(defaults.GetTypeface(defaults.FontFamily).FamilyName, editor.Font.Typeface.FamilyName);
        Assert.Equal(defaults.FontSize, editor.Font.Size);
        editor.Text = "abc";
        int changes = 0, commits = 0;
        editor.Changed += () => changes++;
        editor.CommitRequested += () => commits++;
        Press(editor, KeyCode.Enter);
        Assert.Throws<ArgumentException>(() => editor.Paste("\r\n"));
        editor.MultiLine = true;
        Press(editor, KeyCode.Enter);
        Press(editor, KeyCode.Enter, control: true);
        Assert.Equal(1, changes);
        Assert.Equal(1, commits);
        Assert.Throws<InvalidOperationException>(() => editor.MultiLine = false);
        Assert.True(editor.MultiLine);
        Assert.Equal("abc\n", editor.Text);
        Press(editor, KeyCode.BackSpace);
        editor.MultiLine = false;
        Assert.Equal("abc", editor.Text);
        Assert.Equal(3, editor.Caret);
    }

    [Fact]
    public void EditorReusesGlyphsAndRefreshesInheritedAndExplicitFonts()
    {
        var renderer = new AnsiSkiaRenderer { FontFamily = SKTypeface.FromFamilyName("Arial").FamilyName, FontSize = 17 };
        using var editor = new CrystalTextEditor(new RectangleF(0, 0, 300, 100), renderer);
        int calls = 0;
        editor.SuggestGlyphPaint = (_, _) => calls++;
        editor.Text = "WW";
        editor.SetFocus(true);
        Press(editor, KeyCode.Left, shift: true);
        float originalWidth = editor.ContentSize.Width;
        Assert.Equal(1, calls);
        Assert.Equal(renderer.FontFamily, editor.Font.Typeface.FamilyName);
        Assert.Equal(17, editor.Font.Size);
        using var bitmap = new SKBitmap(300, 100);
        using var canvas = new SKCanvas(bitmap);
        editor.OnDraw(canvas);
        editor.OnDraw(canvas);
        Assert.Equal(1, calls);

        int changes = 0;
        editor.Changed += () => changes++;
        renderer.FontSize = 35;
        Assert.True(editor.ContentSize.Width > originalWidth);
        Assert.Equal("WW", editor.Text);
        Assert.Equal("W", editor.SelectedText);
        Assert.Equal(1, editor.Caret);
        Assert.Equal(0, changes);
        Assert.Equal(2, calls);
        editor.TextInput("Wiii");
        editor.OnDraw(canvas);
        Assert.Equal(3, calls);

        using var overrideFont = new SKFont(SKTypeface.FromFamilyName("Arial"), 12);
        editor.Font = overrideFont;
        float narrow = editor.ContentSize.Width;
        overrideFont.Size = 28;
        Assert.True(editor.ContentSize.Width > narrow);
        editor.UseRendererFont();
        Assert.Equal(35, editor.Font.Size);
        float proportionalWidth = editor.ContentSize.Width;
        renderer.FontFamily = MonoFamily;
        Assert.Equal(renderer.GetTypeface(MonoFamily).FamilyName, editor.Font.Typeface.FamilyName);
        Assert.NotEqual(proportionalWidth, editor.ContentSize.Width);
        Assert.Equal(1, changes);
    }

    [Fact]
    public void InheritedFallbackFileReplacesTheRealizedTypeface()
    {
        using var stream = SKTypeface.FromFamilyName("Arial").OpenStream();
        var bytes = new byte[stream.Length];
        Assert.Equal(bytes.Length, stream.Read(bytes, bytes.Length));
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, bytes);
            using var fallback = new CrystalFontFileFallback([path]);
            var renderer = new AnsiSkiaRenderer { FontFamily = MonoFamily, FontSize = 26 };
            using var editor = new CrystalTextEditor(new RectangleF(0, 0, 200, 100), renderer);
            editor.Text = "WWW";
            float originalWidth = editor.ContentSize.Width;
            renderer.FontFileFallback = fallback;
            using var expectedContext = new GlyphContext(() => editor.Font, renderer.TypefaceForGlyph);
            var expected = new GlyphLine(editor.Text, expectedContext);
            Assert.NotNull(fallback.FindTypeface("W"));
            Assert.Same(fallback.FindTypeface("W"), renderer.TypefaceForGlyph("W"));
            Assert.NotEqual(originalWidth, editor.ContentSize.Width);
            Assert.Equal(expected.Right - expected.Left + 1, editor.ContentSize.Width);
            Assert.Equal("WWW", editor.Text);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static string MonoFamily =>
        OperatingSystem.IsWindows() ? "Courier New" : OperatingSystem.IsMacOS() ? "Menlo" : "DejaVu Sans Mono";

    private static CrystalTextEditor NewEditor() =>
        new(new RectangleF(0, 0, 250, 150)) { MultiLine = true };

    private static void Press(CrystalTextEditor editor, KeyCode key, bool shift = false, bool control = false) =>
        editor.KeyDown(key, shift, control);
}
