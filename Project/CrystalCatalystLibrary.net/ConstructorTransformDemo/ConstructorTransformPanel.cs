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
    public SKColor ButtonBackground { get; init; } = new(36, 55, 78);
    public SKColor PanelBackground { get; init; } = new(19, 30, 44);
    public SKColor PanelBorder { get; init; } = new(69, 91, 118);
}

/// <summary>Reusable hosted constructor-transform UI. Clipboard access is supplied by its owner.</summary>
public sealed class ConstructorTransformPanel : IDisposable
{
    private const float Gap = 10;
    private const float Header = 30;
    private const float Footer = 26;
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
    private bool pasting;
    private bool disposed;
    private ConstructorTransformAppearance appearance = new();

    public ConstructorTransformPanel(Func<string, string>? toConstructor = null,
        Func<string, string>? fromConstructor = null, Func<string?>? readClipboard = null,
        Action<string>? writeClipboard = null)
    {
        this.readClipboard = readClipboard;
        renderer = new AnsiSkiaRenderer { FontSize = 17, DefaultFg = appearance.LabelText };
        statusGlyphs = renderer.CreateGlyphContext();
        labels = [MakeLabel("To Constructor Transform"), MakeLabel("From Constructor Transform")];
        headings = [MakeLabel("Source"), MakeLabel("Constructor"), MakeLabel("Result")];
        buttons = labels.Select(label => new CrystalButton(label)
            { PermittedPresentations = ButtonPresentation.Text }).ToArray();
        toolbar = new CrystalLayoutHost(new LayoutGroup(new FlowLayout(Gap, Gap),
            buttons.Select(button => new LayoutChild(button.Layout))));
        foreach (var button in buttons) toolbar.Bind(button);

        editors = Enumerable.Range(0, 3).Select(_ => new EditorTarget(new CrystalTextEditor(RectangleF.Empty, renderer)
            { MultiLine = true, WordWrap = true })).ToArray();
        foreach (var editor in editors)
        {
            editor.Editor.WriteClipboardText = writeClipboard;
            if (readClipboard is not null) editor.Editor.RequestClipboardText = () => Paste(editor);
        }

        buttons[0].Activated += _ => Transform(0, 1, toConstructor, "Source → Constructor");
        buttons[1].Activated += _ => Transform(1, 2, fromConstructor, "Constructor → Result");

        var status = new LayoutParticipant((owner, offer, _) => offer.Height >= Footer
            ? [new LayoutProposition(owner, (offer.Width, Footer), "Status")] : [],
            (plan, at) => statusBounds = new RectangleF(at.X, at.Y, plan.Size.Width, plan.Size.Height));
        var children = new[] { toolbar.Layout }.Concat(headings.Select(heading => heading.Layout))
            .Concat(editors.Select(editor => editor.Layout)).Append(status);
        Host = new CrystalLayoutHost(new LayoutGroup(new PanelStrategy(), children.Select(child => new LayoutChild(child))))
        {
            Padding = new SizeF(14, 12), CornerRadius = 8, BorderThickness = 1
        };
        Host.Bind(toolbar);
        foreach (var heading in headings) Host.Bind(heading);
        foreach (var editor in editors) Host.Bind(editor.Layout, editor.Editor.OnDraw, editor);
        Host.Bind(status, DrawStatus);
        ApplyAppearance();
        ShowStatus(toConstructor is null || fromConstructor is null
            ? "Transforms without a supplied delegate copy text as-is." : "Source → Constructor → Result");
    }

    public CrystalLayoutHost Host { get; }
    public CrystalTextEditor Source => editors[0].Editor;
    public CrystalTextEditor Constructor => editors[1].Editor;
    public CrystalTextEditor Result => editors[2].Editor;
    public string Status { get; private set; } = "";
    public bool CaretVisible => editors.Any(editor => editor.Editor.CaretVisible);

    public ConstructorTransformAppearance Appearance
    {
        get => appearance;
        set
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            ArgumentNullException.ThrowIfNull(value);
            if (appearance == value) return;
            bool glyphColorChanged = appearance.LabelText != value.LabelText;
            appearance = value;
            ApplyAppearance();
            if (glyphColorChanged)
            {
                statusLine = null;
                Host.InvalidateLayout();
            }
        }
    }

    private void ApplyAppearance()
    {
        renderer.DefaultFg = appearance.LabelText;
        Host.Background = appearance.PanelBackground;
        Host.Border = appearance.PanelBorder;
        foreach (var editor in editors)
        {
            editor.Editor.BackgroundColor = appearance.EditorBackground;
            editor.Editor.TextColor = appearance.EditorText;
            editor.Editor.AccentColor = appearance.EditorAccent;
        }
        foreach (var button in buttons) button.Background = appearance.ButtonBackground;
    }

    private CrystalText MakeLabel(string text) => new(text, renderer)
    {
        SizeRange = new CrystalSizeRange(new SizeF(0, 16), new SizeF(400, 25))
    };

    public void ShowStatus(string message)
    {
        Status = string.Concat(message.Select(ch => char.IsControl(ch) ? ' ' : ch));
        statusLine = null;
    }

    private void DrawStatus(SKCanvas canvas)
    {
        statusLine ??= new GlyphLine(Status, statusGlyphs);
        canvas.ClipRect(SKRect.Create(statusBounds.X, statusBounds.Y, statusBounds.Width, statusBounds.Height));
        statusLine.Draw(canvas, statusBounds.X - statusLine.Left, statusBounds.Y + statusLine.Ascent);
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
        foreach (var editor in editors) editor.Editor.Dispose();
        foreach (var label in labels.Concat(headings)) label.Dispose();
        statusGlyphs.Dispose();
    }

    private sealed class PanelStrategy : ILayoutStrategy
    {
        public IEnumerable<LayoutProposition> Compose(ILayoutParticipant owner, IReadOnlyList<LayoutChild> children,
            (float Width, float Height) offer, LayoutOrientation orientation)
        {
            float paneWidth = MathF.Floor((offer.Width - 2 * Gap) / 3);
            float toolbarLimit = offer.Height - Header - 3 * Gap - Footer - 42;
            if (paneWidth < 35 || toolbarLimit < 0) yield break;

            var toolbarPlan = children[0].Participant.Suggest((offer.Width, toolbarLimit), LayoutOrientation.Horizontal)
                .FirstOrDefault();
            if (toolbarPlan is null) yield break;
            float headingY = toolbarPlan.Size.Height + Gap;
            float editorY = headingY + Header;
            float editorHeight = offer.Height - editorY - Gap - Footer;
            var slots = new List<LayoutSlot>(8) { new(toolbarPlan, (0, 0)) };
            for (int i = 0; i < 3; i++)
            {
                float x = i * (paneWidth + Gap);
                var heading = children[i + 1].Participant.Suggest((paneWidth, Header)).FirstOrDefault();
                var editor = children[i + 4].Participant.Suggest((paneWidth, editorHeight)).First();
                if (heading is not null) slots.Add(new(heading, (x, headingY)));
                slots.Add(new(editor, (x, editorY)));
            }
            var status = children[7].Participant.Suggest((offer.Width, Footer)).First();
            slots.Add(new(status, (0, offer.Height - Footer)));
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
