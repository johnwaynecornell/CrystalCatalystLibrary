using System.Drawing;
using System.Text;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using CrystalSkia.net;
using SkiaSharp;

namespace ConstructorTransformDemo;

/// <summary>Appearance shared by the controls of this panel.</summary>
public sealed record ConstructorTransformAppearance
{
    public Color EditorBackground { get; init; } = Color.FromArgb(24, 34, 50);
    public Color EditorText { get; init; } = Color.FromArgb(232, 239, 248);
    public Color EditorAccent { get; init; } = Color.FromArgb(77, 132, 195);
    public SKColor LabelText { get; init; } = new(224, 237, 255);
    public SKColor? StatusText { get; init; }
    public string FontFamily { get; init; } = "DejaVu Sans Mono";
    public float SuggestedFontSize { get; init; } = 17;
    public bool Bold { get; init; }
    public bool Italic { get; init; }
    public CrystalButtonStyle ButtonStyle { get; init; } = CrystalButtonStyle.Default;
    public SKColor PanelBackground { get; init; } = new(19, 30, 44);
    public SKColor PanelBorder { get; init; } = new(69, 91, 118);
}

/// <summary>Reusable hosted constructor-transform UI. Clipboard access is supplied by its owner.</summary>
public sealed class ConstructorTransformPanel : ICrystalPanel
{
    private const float Gap = 10;
    private readonly AnsiSkiaRenderer renderer;
    private readonly GlyphContext statusGlyphs;
    private readonly CrystalText[] labels;
    private readonly CrystalText[] headings;
    private readonly CrystalButton[] buttons;
    private readonly EditorTarget[] editors;
    private readonly CrystalLayoutHost toolbar;
    private readonly Func<string?>? readClipboard;
    private RectangleF statusBounds;
    private GlyphLine? statusLine;
    private float statusHeight;
    private float headingHeight;
    private bool pasting;
    private bool reportedCaret;
    private bool disposed;
    private ConstructorTransformAppearance appearance = new();

    public ConstructorTransformPanel(Func<string, string>? toConstructor = null,
        Func<string, string>? fromConstructor = null, Func<string?>? readClipboard = null,
        Action<string>? writeClipboard = null, ConstructorTransformAppearance? appearance = null)
    {
        this.readClipboard = readClipboard;
        renderer = new AnsiSkiaRenderer { FontSize = 17, DefaultFg = this.appearance.LabelText };
        statusGlyphs = renderer.CreateGlyphContext((_, paint) =>
            paint.Color = this.appearance.StatusText ?? this.appearance.LabelText);
        labels = [MakeLabel("To Constructor Transform"), MakeLabel("From Constructor Transform")];
        headings = [MakeLabel("Source"), MakeLabel("Constructor"), MakeLabel("Result")];
        buttons = labels.Select(label => new CrystalButton(label)
            { PermittedPresentations = ButtonPresentation.Text }).ToArray();
        toolbar = new CrystalLayoutHost(new LayoutGroup(new FlowLayout(Gap, Gap),
            buttons.Select(button => new LayoutChild(button.Layout))));
        foreach (var button in buttons) toolbar.Bind(button);

        var editorOptions = new CrystalTextEditorOptions { MultiLine = true, WordWrap = true, AcceptsTab = true };
        editors = Enumerable.Range(0, 3).Select(_ => new EditorTarget(new CrystalTextEditor(RectangleF.Empty, renderer)
            { Options = editorOptions })).ToArray();
        foreach (var editor in editors)
        {
            editor.Editor.Changed += RequestRedraw;
            editor.Editor.WriteClipboardText = writeClipboard;
            if (readClipboard is not null) editor.Editor.RequestClipboardText = () => Paste(editor);
        }

        buttons[0].Activated += _ => Transform(0, 1, toConstructor, "Source → Constructor");
        buttons[1].Activated += _ => Transform(1, 2, fromConstructor, "Constructor → Result");

        var status = new LayoutParticipant((owner, offer, _) => offer.Height >= statusHeight
            ? [new LayoutProposition(owner, (offer.Width, statusHeight), "Status")] : [],
            (plan, at) =>
            {
                if (statusBounds.Width != plan.Size.Width) statusLine = null;
                statusBounds = new RectangleF(at.X, at.Y, plan.Size.Width, plan.Size.Height);
            });
        var children = new[] { toolbar.Layout }.Concat(headings.Select(heading => heading.Layout))
            .Concat(editors.Select(editor => editor.Layout)).Append(status);
        Host = new CrystalLayoutHost(new LayoutGroup(new PanelStrategy(() => (headingHeight, statusHeight)), children.Select(child => new LayoutChild(child))))
        {
            Padding = new SizeF(14, 12), CornerRadius = 8, BorderThickness = 1
        };
        Host.Bind(toolbar);
        foreach (var heading in headings) Host.Bind(heading);
        foreach (var editor in editors) Host.Bind(editor.Layout, editor.Editor.OnDraw, editor);
        Host.Bind(status, DrawStatus);
        ApplyAppearance(appearance ?? this.appearance, initial: true);
        ShowStatus(toConstructor is null || fromConstructor is null
            ? "Transforms without a supplied delegate copy text as-is." : "Source → Constructor → Result");
    }

    public CrystalLayoutHost Host { get; }
    public CrystalTextEditor Source => editors[0].Editor;
    public CrystalTextEditor Constructor => editors[1].Editor;
    public CrystalTextEditor Result => editors[2].Editor;
    public string Status { get; private set; } = "";
    public bool CaretVisible => editors.Any(editor => editor.Editor.CaretVisible);

    /// <summary>Raised after a change that requires a new layout offer.</summary>
    public event Action? LayoutChanged;

    /// <summary>Raised after any applied appearance change, including redraw-only changes.</summary>
    public event Action? AppearanceChanged;

    public event Action? RedrawRequested;

    public void AfterIdle()
    {
        bool visible = CaretVisible;
        if (visible == reportedCaret) return;
        reportedCaret = visible;
        RequestRedraw();
    }

    private void RequestRedraw() => RedrawRequested?.Invoke();

    public ConstructorTransformAppearance Appearance
    {
        get => appearance;
        set
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            ArgumentNullException.ThrowIfNull(value);
            if (appearance != value) ApplyAppearance(value);
        }
    }

    private void ApplyAppearance(ConstructorTransformAppearance next, bool initial = false)
    {
        var previous = appearance;
        ArgumentException.ThrowIfNullOrWhiteSpace(next.FontFamily);
        if (!float.IsFinite(next.SuggestedFontSize) || next.SuggestedFontSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(next.SuggestedFontSize));
        var buttonStyle = EffectiveButtonStyle(next);
        buttonStyle.Validate();
        var oldButton = EffectiveButtonStyle(previous);
        bool typography = initial || previous.FontFamily != next.FontFamily ||
            previous.SuggestedFontSize != next.SuggestedFontSize || previous.Bold != next.Bold || previous.Italic != next.Italic;
        bool labelPaint = previous.LabelText != next.LabelText;
        bool buttonFont = initial || oldButton.Font != buttonStyle.Font;
        bool buttonMetrics = initial ||
            (oldButton.Font with { Foreground = null }) != (buttonStyle.Font with { Foreground = null });
        bool buttonSpacing = oldButton.Padding != buttonStyle.Padding || oldButton.ContentSpacing != buttonStyle.ContentSpacing;
        bool statusPaint = (previous.StatusText ?? previous.LabelText) != (next.StatusText ?? next.LabelText);
        appearance = next;

        renderer.FontFamily = next.FontFamily;
        renderer.FontSize = next.SuggestedFontSize;
        renderer.DefaultBold = next.Bold;
        renderer.DefaultItalic = next.Italic;
        renderer.DefaultFg = next.LabelText;
        Host.Background = next.PanelBackground;
        Host.Border = next.PanelBorder;
        foreach (var editor in editors)
        {
            editor.Editor.BackgroundColor = next.EditorBackground;
            editor.Editor.TextColor = next.EditorText;
            editor.Editor.AccentColor = next.EditorAccent;
        }
        foreach (var button in buttons) button.Style = buttonStyle;

        if (typography || labelPaint || statusPaint) statusLine = null;
        if (statusPaint && !typography && !labelPaint) statusGlyphs.Invalidate();
        if (typography)
        {
            headingHeight = MathF.Ceiling(GlyphLine.MeasureSize("Ag", statusGlyphs).Height) + 4;
            statusHeight = MathF.Ceiling(GlyphLine.MeasureSize("Ag😀", statusGlyphs).Height) + 4;
            foreach (var heading in headings) SetLabelRange(heading);
        }
        if (buttonMetrics)
            foreach (var label in labels) SetLabelRange(label);
        if (typography || labelPaint)
            foreach (var label in labels.Concat(headings)) label.RefreshGlyphPolicy();

        if (!initial && (typography || labelPaint || buttonFont || buttonSpacing))
        {
            Host.InvalidateLayout();
            LayoutChanged?.Invoke();
        }
        if (!initial)
        {
            AppearanceChanged?.Invoke();
            RequestRedraw();
        }
    }

    private static CrystalButtonStyle EffectiveButtonStyle(ConstructorTransformAppearance panel)
    {
        ArgumentNullException.ThrowIfNull(panel.ButtonStyle);
        var font = panel.ButtonStyle.Font;
        ArgumentNullException.ThrowIfNull(font);
        return panel.ButtonStyle with
        {
            Font = font with
            {
                Family = font.Family ?? panel.FontFamily,
                SuggestedFontSize = font.SuggestedFontSize ?? panel.SuggestedFontSize,
                Foreground = font.Foreground ?? panel.LabelText,
                Bold = font.Bold ?? panel.Bold,
                Italic = font.Italic ?? panel.Italic
            }
        };
    }

    private static void SetLabelRange(CrystalText label)
    {
        float naturalHeight = label.MeasureNaturalSize().Height;
        // The panel's compact toolbar policy leaves room for the content and a
        // modest size variation. The font suggestion alone imposes no range.
        label.SizeRange = new CrystalSizeRange(new SizeF(0, Math.Min(16, naturalHeight)),
            new SizeF(float.MaxValue, MathF.Ceiling(naturalHeight * 1.15f)));
    }

    private CrystalText MakeLabel(string text) => new(text, renderer);

    public void ShowStatus(string message)
    {
        Status = string.Concat(message.Select(ch => char.IsControl(ch) ? ' ' : ch));
        statusLine = null;
        RequestRedraw();
    }

    private void DrawStatus(SKCanvas canvas)
    {
        statusLine ??= FitStatus();
        canvas.ClipRect(SKRect.Create(statusBounds.X, statusBounds.Y, statusBounds.Width, statusBounds.Height));
        statusLine.Draw(canvas, statusBounds.X - statusLine.Left, statusBounds.Y + statusLine.Ascent);
    }

    private GlyphLine FitStatus()
    {
        var full = new GlyphLine(Status, statusGlyphs);
        if (Fits(full)) return full;
        var ellipsis = new GlyphLine("…", statusGlyphs);
        if (!Fits(ellipsis)) return new GlyphLine("", statusGlyphs);
        var best = ellipsis;
        int low = 1, high = full.Glyphs.Count - 1;
        while (low <= high)
        {
            int middle = (low + high) / 2;
            var candidate = new GlyphLine(Status[..full.GetSourceOffset(middle)] + "…", statusGlyphs);
            if (Fits(candidate))
            {
                best = candidate;
                low = middle + 1;
            }
            else high = middle - 1;
        }
        return best;

        bool Fits(GlyphLine line) => line.Right - line.Left <= statusBounds.Width &&
            line.Ascent + line.Descent <= statusBounds.Height;
    }

    private void Transform(int from, int to, Func<string, string>? operation, string description)
    {
        try
        {
            string source = editors[from].Editor.Text;
            editors[to].Editor.Text = operation is null ? source : operation(source);
            Host.FocusChild(editors[to]);
            ShowStatus(operation is null ? $"{description} · copied as-is" : description);
        }
        catch (Exception error) { ShowStatus($"Transform failed · {error.Message}"); }
    }

    private void Paste(EditorTarget target)
    {
        if (pasting || readClipboard is null) return;
        pasting = true;
        var editor = target.Editor;
        var snapshot = Snapshot();
        try
        {
            string? value = readClipboard();
            if (value is not null && !disposed && ReferenceEquals(Host.FocusedLeaf, target) && snapshot == Snapshot())
                editor.Paste(value);
        }
        catch (ArgumentException error) { ShowStatus(error.Message); }
        catch (InvalidOperationException error) { ShowStatus(error.Message); }
        finally { pasting = false; }

        (int FocusVersion, string Text, int Caret, int Start, int Length) Snapshot() =>
            (target.FocusVersion, editor.Text, editor.Caret, editor.SelectionStart, editor.SelectionLength);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Host.Dispose();
        toolbar.Dispose();
        foreach (var button in buttons) button.Dispose();
        foreach (var editor in editors)
        {
            editor.Editor.Changed -= RequestRedraw;
            editor.Editor.Dispose();
        }
        foreach (var label in labels.Concat(headings)) label.Dispose();
        statusGlyphs.Dispose();
        // Drop this renderer's cache references after its consumers are gone.
        // A cached face may also be held by another Skia consumer.
        renderer.TypefaceCache.Clear();
        renderer.FamilyCache.Clear();
    }

    private sealed class PanelStrategy(Func<(float Heading, float Footer)> heights) : ILayoutStrategy
    {
        public IEnumerable<LayoutProposition> Compose(ILayoutParticipant owner, IReadOnlyList<LayoutChild> children,
            (float Width, float Height) offer, LayoutOrientation orientation)
        {
            float paneWidth = MathF.Floor((offer.Width - 2 * Gap) / 3);
            var (headingHeight, footer) = heights();
            float headingLimit = Math.Min(headingHeight, offer.Height - footer - 3 * Gap - 42);
            if (paneWidth < 35 || headingLimit < 0) yield break;
            var headingPlans = Enumerable.Range(1, 3).Select(index =>
                children[index].Participant.Suggest((paneWidth, headingLimit)).MaxBy(plan => plan.Area)).ToArray();
            float headingExtent = headingPlans.Max(plan => plan?.Size.Height ?? 0);
            float toolbarLimit = offer.Height - headingExtent - 3 * Gap - footer - 42;

            var toolbarPlan = children[0].Participant.Suggest((offer.Width, toolbarLimit), LayoutOrientation.Horizontal)
                .FirstOrDefault();
            if (toolbarPlan is null) yield break;
            float headingY = toolbarPlan.Size.Height + Gap;
            float editorY = headingY + headingExtent + Gap;
            float editorHeight = offer.Height - editorY - Gap - footer;
            var slots = new List<LayoutSlot>(8) { new(toolbarPlan, (0, 0)) };
            for (int i = 0; i < 3; i++)
            {
                float x = i * (paneWidth + Gap);
                var heading = headingPlans[i];
                var editor = children[i + 4].Participant.Suggest((paneWidth, editorHeight)).First();
                if (heading is not null) slots.Add(new(heading, (x, headingY)));
                slots.Add(new(editor, (x, editorY)));
            }
            var status = children[7].Participant.Suggest((offer.Width, footer)).First();
            slots.Add(new(status, (0, offer.Height - footer)));
            yield return new LayoutProposition(owner, offer, "Constructor transform panel", orientation, slots);
        }
    }

    // Wheel events already reach the hit target as button events, so only editors
    // that need scrolling require this adapter.
    private sealed class EditorTarget : ICrystalInteractionTarget
    {
        public EditorTarget(CrystalTextEditor editor)
        {
            Editor = editor;
            Layout = new LayoutParticipant(
                (owner, offer, _) => [new LayoutProposition(owner, offer, "Editor")],
                (plan, at) => Bounds = new RectangleF(at.X, at.Y, plan.Size.Width, plan.Size.Height));
        }

        public CrystalTextEditor Editor { get; }
        public ILayoutParticipant Layout { get; }
        public int FocusVersion { get; private set; }
        public RectangleF Bounds { get => Editor.Bounds; set => Editor.Bounds = value; }
        public void SetFocus(bool focused)
        {
            if (Editor.IsFocused != focused) FocusVersion++;
            Editor.SetFocus(focused);
        }

        public void PointerDown(PointF position, CrystalMouseButton button)
        {
            var scroll = button switch
            {
                CrystalMouseButton.WheelUp => (0, -54), CrystalMouseButton.WheelDown => (0, 54),
                CrystalMouseButton.WheelLeft => (-54, 0), CrystalMouseButton.WheelRight => (54, 0),
                _ => (0, 0)
            };
            if (scroll == (0, 0)) Editor.PointerDown(position, button);
            else Editor.ScrollBy(scroll.Item1, scroll.Item2);
        }

        public bool HandleTab(bool shift) => Editor.HandleTab(shift);

        public void KeyDown(KeyCode key, bool shift, bool control)
        {
            int code = (int)key;
            int scalar = (code & 0xff000000) == 0x01000000 ? code & 0xffffff :
                code is >= 32 and <= 126 or >= 160 and <= 255 ? code : -1;
            if (!control && Rune.TryCreate(scalar, out var rune) && !Rune.IsControl(rune))
                Editor.TextInput(rune.ToString());
            else Editor.KeyDown(key, shift, control);
        }

        public void PointerMove(PointF position) => Editor.PointerMove(position);
        public void PointerUp(PointF position, CrystalMouseButton button) => Editor.PointerUp(position, button);
        public void CancelPointerCapture() => ((ICrystalInteractionTarget)Editor).CancelPointerCapture();
        public void TextInput(string text) => Editor.TextInput(text);
        public void OnIdle(double timeSeconds) => Editor.OnIdle(timeSeconds);
    }
}
