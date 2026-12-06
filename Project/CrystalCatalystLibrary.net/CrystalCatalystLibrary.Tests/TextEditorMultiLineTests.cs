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

    [Theory]
    [InlineData(KeyCode.Insert)]
    [InlineData(KeyCode.KP_Insert)]
    public void InsertShortcutsRespectTheirModifiers(KeyCode insert)
    {
        using var editor = NewEditor();
        editor.Text = "selected";
        string? copied = null;
        int pastes = 0;
        editor.WriteClipboardText = value => copied = value;
        editor.RequestClipboardText = () => pastes++;

        Press(editor, insert, control: true);
        Assert.Null(copied);
        Press(editor, KeyCode.A, control: true);
        Press(editor, insert);
        Assert.Null(copied);
        Assert.Equal(0, pastes);
        Press(editor, insert, control: true);
        Assert.Equal("selected", copied);
        Assert.Equal(0, pastes);
        Press(editor, insert, shift: true);
        Assert.Equal(1, pastes);
    }

    [Theory]
    [InlineData(KeyCode.Home, KeyCode.End)]
    [InlineData(KeyCode.KP_Home, KeyCode.KP_End)]
    public void CtrlHomeAndEndReachDocumentEdgesAndHonorShift(KeyCode home, KeyCode end)
    {
        using var editor = NewEditor();
        editor.Bounds = new RectangleF(0, 0, 80, 85);
        editor.WordWrap = true;
        editor.Text = "A long first line that soft-wraps.\nAnother long line that soft-wraps.\n";
        editor.SetFocus(true);

        Press(editor, home, control: true);
        Assert.Equal(0, editor.Caret);
        Assert.Equal(0, editor.ScrollOffset.Y);

        Press(editor, end, shift: true, control: true);
        Assert.Equal(editor.Text.Length, editor.Caret);
        Assert.Equal(editor.Text, editor.SelectedText);
        Assert.True(editor.ScrollOffset.Y > 0);

        Press(editor, end, control: true);
        Assert.Equal(0, editor.SelectionLength);
        Press(editor, home, shift: true, control: true);
        Assert.Equal(0, editor.Caret);
        Assert.Equal(editor.Text, editor.SelectedText);
        Assert.Equal(0, editor.ScrollOffset.Y);
    }

    [Theory]
    [InlineData(KeyCode.Left, KeyCode.Right)]
    [InlineData(KeyCode.KP_Left, KeyCode.KP_Right)]
    public void CtrlArrowsMoveBetweenWordStartsAndExtendSelectionWithShift(KeyCode left, KeyCode right)
    {
        using var editor = NewEditor();
        editor.Bounds = new RectangleF(0, 0, 80, 100);
        editor.WordWrap = true;
        editor.Text = "one_two, e\u0301clair\n🙂 last";
        int second = editor.Text.IndexOf("e\u0301clair", StringComparison.Ordinal);
        int last = editor.Text.IndexOf("last", StringComparison.Ordinal);

        Press(editor, KeyCode.Home, control: true);
        Press(editor, right, control: true);
        Assert.Equal(second, editor.Caret);
        Press(editor, right, shift: true, control: true);
        Assert.Equal(last, editor.Caret);
        Assert.Equal("e\u0301clair\n🙂 ", editor.SelectedText);
        Press(editor, right, control: true);
        Assert.Equal(editor.Text.Length, editor.Caret);
        Assert.Equal(0, editor.SelectionLength);
        foreach (int expected in new[] { last, second, 0, 0 })
        {
            Press(editor, left, control: true);
            Assert.Equal(expected, editor.Caret);
        }

        editor.Text = "new words";
        Press(editor, left, control: true);
        Assert.Equal(4, editor.Caret);
    }

    [Fact]
    public void WrappingPreservesTextAndSoftRowNavigation()
    {
        using var font = new SKFont(SKTypeface.FromFamilyName("monospace"), 18);
        using var glyphs = new GlyphContext(() => font);
        var first = new GlyphLine("AA ", glyphs);
        float width = first.Right - first.Left + 2;
        using var editor = new CrystalTextEditor(new RectangleF(0, 0, width, 150), font) { MultiLine = true };
        editor.Text = "AA BB";
        float unwrappedHeight = editor.ContentSize.Height;
        editor.WordWrap = true;
        Assert.True(editor.ContentSize.Height > unwrappedHeight);
        Assert.True(editor.ContentSize.Width <= width);

        var start = new PointF(0, first.Ascent / 2);
        editor.PointerDown(start, CrystalMouseButton.Left);
        editor.PointerUp(start, CrystalMouseButton.Left);
        Press(editor, KeyCode.End, shift: true);
        Assert.Equal("AA ", editor.SelectedText);
        Press(editor, KeyCode.Right);
        Press(editor, KeyCode.Right);
        Assert.Equal(4, editor.Caret);
        Press(editor, KeyCode.Home);
        Assert.Equal(3, editor.Caret);
        Press(editor, KeyCode.Left);
        Assert.Equal(2, editor.Caret);
        Press(editor, KeyCode.Down);
        Assert.Equal(5, editor.Caret);
        Assert.Equal("AA BB", editor.Text);

        editor.Bounds = new RectangleF(0, 0, 150, 150);
        Assert.Equal(unwrappedHeight, editor.ContentSize.Height);
    }

    [Fact]
    public void WrappingAndEditingKeepAnEmojiClusterTogether()
    {
        const string emoji = "👩‍🔬";
        using var editor = NewEditor();
        editor.Bounds = new RectangleF(0, 0, 6, 150);
        editor.WordWrap = true;
        editor.Text = "X" + emoji + "Y";
        Press(editor, KeyCode.Home);
        Assert.Equal(1 + emoji.Length, editor.Caret);
        Press(editor, KeyCode.Left, shift: true);
        Assert.Equal(emoji, editor.SelectedText);
        Press(editor, KeyCode.Delete);
        Assert.Equal("XY", editor.Text);
    }

    [Fact]
    public void ScrollBarTracksScrollWithoutMovingTheCaret()
    {
        using var editor = NewEditor();
        editor.Bounds = new RectangleF(0, 0, 120, 90);
        editor.Text = string.Join('\n', Enumerable.Repeat(new string('W', 35), 15));
        editor.SetFocus(true);
        int caret = editor.Caret;
        editor.ScrollBy(-10000, -10000);
        Assert.Equal(PointF.Empty, editor.ScrollOffset);

        var horizontal = new PointF(8, 84);
        editor.PointerDown(horizontal, CrystalMouseButton.Left);
        editor.PointerMove(new PointF(70, 84));
        editor.PointerUp(new PointF(70, 84), CrystalMouseButton.Left);
        Assert.True(editor.ScrollOffset.X > 0);
        var vertical = new PointF(114, 66);
        editor.PointerDown(vertical, CrystalMouseButton.Left);
        editor.PointerUp(vertical, CrystalMouseButton.Left);
        Assert.True(editor.ScrollOffset.Y > 0);
        Assert.Equal(caret, editor.Caret);
    }

    [Fact]
    public void ShortSingleLineOmitsTheTrackButRevealsTheCaret()
    {
        using var font = new SKFont(SKTypeface.FromFamilyName("monospace"), 18);
        using var editor = new CrystalTextEditor(new RectangleF(0, 0, 90, 23), font);
        editor.Text = new string('W', 30);
        editor.SetFocus(true);
        Assert.True(editor.ScrollOffset.X > 0);

        using var bitmap = new SKBitmap(90, 23);
        using var canvas = new SKCanvas(bitmap);
        editor.OnDraw(canvas);
        Assert.DoesNotContain(new SKColor(30, 41, 59), bitmap.Pixels);
        editor.Bounds = new RectangleF(0, 0, 90, 60);
        using var tallBitmap = new SKBitmap(90, 60);
        using var tallCanvas = new SKCanvas(tallBitmap);
        editor.OnDraw(tallCanvas);
        Assert.Contains(new SKColor(30, 41, 59), tallBitmap.Pixels);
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
            File.Delete(path); // The fallback remains usable after the source file is removed.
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TextValidationAllowsTabsAndOnlyAllowsLineBreaksInMultilineMode(bool multiLine)
    {
        using var editor = new CrystalTextEditor(RectangleF.Empty) { MultiLine = multiLine };
        editor.Text = "A\tB";
        Assert.Equal("A\tB", editor.Text);
        Assert.Throws<ArgumentException>(() => editor.Paste("\0"));
        Assert.Throws<ArgumentException>(() => editor.Text = "\u001B");
        if (multiLine)
        {
            editor.Text = "A\r\nB\rC\nD";
            Assert.Equal("A\nB\nC\nD", editor.Text);
        }
        else
        {
            Assert.Throws<ArgumentException>(() => editor.Text = "A\nB");
            Assert.Throws<ArgumentException>(() => editor.Text = "A\rB");
        }
    }

    [Fact]
    public void OptionsValidateAndKeepAppearanceSeparateFromSharedBehavior()
    {
        using var first = new CrystalTextEditor(RectangleF.Empty);
        using var second = new CrystalTextEditor(RectangleF.Empty);
        Assert.Equal(new CrystalTextEditorOptions(), first.Options);
        Assert.False(first.MultiLine);
        Assert.False(first.WordWrap);
        Assert.False(first.AcceptsTab);
        Assert.Equal(4, first.TabSize);

        var shared = new CrystalTextEditorOptions { MultiLine = true, WordWrap = true };
        first.Options = second.Options = shared;
        first.AccentColor = Color.Orange;
        Assert.Same(shared, first.Options);
        first.AcceptsTab = true;
        first.TabSize = 8;
        Assert.Same(shared, second.Options);
        Assert.Equal(Color.Orange, first.AccentColor);
        var edited = first.Options;
        first.Options = edited with { };
        Assert.Same(edited, first.Options);
        Assert.Throws<ArgumentOutOfRangeException>(() => first.TabSize = 0);
        Assert.Throws<ArgumentNullException>(() => first.Options = null!);
        first.Text = "first\nsecond";
        Assert.Throws<InvalidOperationException>(() => first.MultiLine = false);
        Assert.Same(edited, first.Options);
        Assert.True(first.WordWrap);
    }

    [Fact]
    public void TabSizeRefreshesGeometryWithoutInvalidatingGlyphImages()
    {
        using var font = new SKFont(SKTypeface.Default, 20);
        using var editor = new CrystalTextEditor(new RectangleF(0, 0, 220, 90), font)
        {
            Text = "\tA\t", MultiLine = true
        };
        int realizations = 0;
        editor.SuggestGlyphPaint = (_, _) => realizations++;
        float width = editor.ContentSize.Width;
        int initial = realizations;
        Assert.True(initial > 0);
        editor.AcceptsTab = true;
        Assert.Equal(width, editor.ContentSize.Width);
        editor.TabSize = 8;
        float expanded = editor.ContentSize.Width;
        Assert.True(expanded > width);
        Assert.Equal(initial, realizations);
        font.Size = 32;
        Assert.True(editor.ContentSize.Width > expanded);
        Assert.True(realizations > initial);
    }

    [Fact]
    public void TabsRemainLiteralThroughKeyboardSelectionAndClipboard()
    {
        using var editor = NewEditor();
        editor.Text = "🙂X";
        Press(editor, KeyCode.Tab);
        Assert.Equal("🙂X", editor.Text);
        editor.AcceptsTab = true;
        Press(editor, KeyCode.Left, shift: true);
        Press(editor, KeyCode.Tab, shift: true);
        Assert.Equal("X", editor.SelectedText);
        Press(editor, KeyCode.Tab);
        Assert.Equal("🙂\t", editor.Text);
        Assert.Equal(3, editor.Caret);
        Press(editor, KeyCode.Left, shift: true);
        string? copied = null;
        editor.WriteClipboardText = value => copied = value;
        Press(editor, (KeyCode)'c', control: true);
        Assert.Equal("\t", copied);
        Press(editor, KeyCode.Delete);
        Assert.Equal("🙂", editor.Text);
        editor.AcceptsTab = false;
        editor.Paste(copied!);
        Assert.Equal("🙂\t", editor.Text);
        Press(editor, KeyCode.BackSpace);
        Assert.Equal("🙂", editor.Text);
    }

    [Fact]
    public void TabHitTestingAndSelectionPaintingUseTheSameCaretBoundaries()
    {
        using var font = new SKFont(SKTypeface.FromFamilyName("Arial"), 22);
        using var editor = new CrystalTextEditor(new RectangleF(0, 0, 200, 65), font)
        {
            MultiLine = true, Text = "\tA", AccentColor = Color.Red
        };
        editor.SetFocus(true);
        float tab = 4 * font.MeasureText(" ");
        Assert.True(tab > 4);
        var start = new PointF(tab / 4, 5);
        var end = new PointF(tab * 3 / 4, 5);
        editor.PointerDown(start, CrystalMouseButton.Left);
        Assert.Equal(0, editor.Caret);
        editor.PointerMove(end);
        editor.PointerUp(end, CrystalMouseButton.Left);
        Assert.Equal(1, editor.Caret);
        Assert.Equal("\t", editor.SelectedText);
        using var frame = new SKBitmap(200, 65);
        using var canvas = new SKCanvas(frame);
        editor.OnDraw(canvas);
        Assert.Equal(SKColors.Red, frame.GetPixel((int)(tab / 2), 5));
    }

    [Fact]
    public void TrailingTabsAffectHorizontalExtentAndWrappedVerticalMovement()
    {
        using var font = new SKFont(SKTypeface.FromFamilyName("Arial"), 22);
        using var editor = new CrystalTextEditor(new RectangleF(0, 0, 55, 110), font)
        {
            Options = new() { MultiLine = true, TabSize = 12 },
            Text = "\t\t"
        };
        float interval = 12 * font.MeasureText(" ");
        Assert.True(interval > 55);
        Assert.InRange(editor.ContentSize.Width, 2 * interval, 2 * interval + 1.01f);
        editor.SetFocus(true);
        editor.ScrollBy(1000, 0);
        Assert.True(editor.ScrollOffset.X > interval);

        editor.WordWrap = true;
        Assert.InRange(editor.ContentSize.Width, interval, interval + 1.01f);
        Press(editor, KeyCode.Home, control: true);
        Press(editor, KeyCode.Down);
        Assert.Equal(1, editor.Caret);
        Press(editor, KeyCode.Up);
        Assert.Equal(0, editor.Caret);
    }

    private static string MonoFamily =>
        OperatingSystem.IsWindows() ? "Courier New" : OperatingSystem.IsMacOS() ? "Menlo" : "DejaVu Sans Mono";

    private static CrystalTextEditor NewEditor() =>
        new(new RectangleF(0, 0, 250, 150)) { MultiLine = true };

    private static void Press(CrystalTextEditor editor, KeyCode key, bool shift = false, bool control = false) =>
        editor.KeyDown(key, shift, control);
}
