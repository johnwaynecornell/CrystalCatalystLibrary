using System.Drawing;
using CrystalLayout;
using CrystalCatalystLibrary.net;
using CrystalSkia.net;
using JWCEssentials.net.Binding;
using SkiaSharp;

namespace CrystalClipboardDemo;

/// <summary>A clipboard workbench that can run inside a window or another panel.</summary>
public sealed class ClipboardDemoPanel : ICrystalPanel
{
    private const float Gap = 10;
    private static readonly (string Name, string Label, string Sample)[] Types =
    [
        ("text", "Text", "Hello Crystal!  Café · 漢字 · 🙂"),
        ("html", "HTML", "<p>Hello <b>Crystal</b>!</p>"),
        ("rtf", "RTF", """{\rtf1\ansi Hello \b Crystal\b0!}"""),
        ("svg", "SVG", """<svg xmlns="http://www.w3.org/2000/svg" width="120" height="64"><circle cx="45" cy="32" r="24" fill="teal"/></svg>"""),
        ("files", "Files", ""),
        ("image", "Image", ""),
        ("specimen", "Specimen JSON", """{"name":"Independent specimen","note":"雪 🙂"}""")
    ];
    private static readonly CrystalClipboardTextFormat Specimen = new("application/vnd.example.specimen+json",
        ["application/json", "text/plain"], ["application/json", "text/plain"]);
    private readonly Func<IReadOnlyList<string>?>? discover;
    private readonly Dictionary<string, string> drafts = Types.ToDictionary(type => type.Name, type => type.Sample);
    private readonly Dictionary<string, BoundVar<string?>?> textBindings;
    private readonly CrystalImageClipboardBinding? imageBinding;
    private readonly List<IDisposable> resources = [];
    private readonly Dictionary<string, CrystalButton> selectors = [];
    private readonly CrystalTextEditor source;
    private readonly CrystalTextEditor result;
    private readonly CrystalText status;
    private readonly CrystalToolBar toolbar;
    private readonly LayoutGroup headings;
    private readonly LayoutGroup editors;
    private readonly LayoutGroup images;
    private readonly CrystalImage sample;
    private readonly CrystalImage preview;
    private string selected = "text";
    private bool hasImage;
    private bool caretVisible;
    private bool disposed;
    private int selectionVersion;

    public ClipboardDemoPanel(CrystalPanelServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        textBindings = Types.Where(type => type.Name != "image")
            .ToDictionary(type => type.Name, type => type.Name == "specimen"
                ? services.GetClipboardText?.Invoke(Specimen) : services.GetClipboard?.Invoke(type.Name));
        discover = services.ClipboardFormats;
        imageBinding = services.GetImageClipboard?.Invoke();
        Host = new CrystalLayoutHost(new LayoutParticipant(Suggest, Arrange));
        var renderer = new AnsiSkiaRenderer { FontSize = 16 };
        Host.ContextFallbackProvider = (target, position) => target is CrystalTextEditor editor
            ? CrystalContextMenu.Text(editor, position, editor.Font) : null;

        source = MakeEditor();
        result = MakeEditor();
        ConfigureTextClipboard(source);
        ConfigureTextClipboard(result);
        source.Text = drafts[selected];

        toolbar = new CrystalToolBar();
        Host.Bind(toolbar.Host);
        foreach (var type in Types)
        {
            var selector = MakeButton(type.Label, () => Select(type.Name));
            selectors.Add(type.Name, selector);
        }
        MakeButton("Read Clipboard", Read);
        MakeButton("Write Clipboard", Write);
        MakeButton("Copy Result Image", () => WriteImage(useResult: true));
        MakeButton("Formats", () => RunClipboard(() =>
            ShowStatus(discover?.Invoke() is { } names ? string.Join(" · ", names) : "Format discovery unavailable.")));
        SetSelectorColor(selectors[selected], active: true);

        status = MakeLabel("Choose a type, then read or write the system clipboard.");
        var sourceHeading = MakeLabel("Source · sample image in Image mode");
        var resultHeading = MakeLabel("Clipboard result");
        headings = new LayoutGroup(new StripLayout(Gap, StripDistribution.Spread),
            [new(sourceHeading.Layout), new(resultHeading.Layout)]);

        editors = new LayoutGroup(new StripLayout(Gap),
            [new(BindEditor(source)), new(BindEditor(result))]);
        sample = Keep(new CrystalImage(MakeSample(), ownsImage: true));
        preview = Keep(new CrystalImage(BlankImage(), ownsImage: true));
        Host.Bind(sample);
        Host.Bind(preview);
        images = new LayoutGroup(new StripLayout(Gap, StripDistribution.Spread),
            [new(ImageColumn(sample)), new(ImageColumn(preview))]);

        CrystalText MakeLabel(string text)
        {
            var label = Keep(new CrystalText(text, renderer));
            Host.Bind(label);
            return label;
        }

        CrystalButton MakeButton(string label, Action execute)
        {
            var text = Keep(new CrystalText(label, renderer));
            var button = Keep(new CrystalButton(text));
            button.Activated += _ => execute();
            toolbar.Add(button);
            return button;
        }

        CrystalTextEditor MakeEditor()
        {
            var editor = Keep(new CrystalTextEditor(RectangleF.Empty) { MultiLine = true, WordWrap = true });
            editor.Changed += RequestRedraw;
            return editor;
        }

        void ConfigureTextClipboard(CrystalTextEditor editor)
        {
            editor.WriteClipboardText = services.WriteClipboard;
            editor.ClipboardTextAvailable = () => CrystalContextMenu.HasPlainText(services.DiscoverClipboardFormats());
            if (services.ReadClipboard is not { } read) return;
            editor.RequestClipboardText = () => RunClipboard(() =>
            {
                int version = selectionVersion;
                var before = Snapshot();
                var text = read();
                if (!disposed && version == selectionVersion && editor.IsFocused && before == Snapshot() && text is not null)
                    editor.Paste(text);
                (long, string, int, int, int) Snapshot() =>
                    (editor.FocusVersion, editor.Text, editor.Caret, editor.SelectionStart, editor.SelectionLength);
            });
        }
    }

    public CrystalLayoutHost Host { get; }
    public event Action? LayoutChanged
    {
        add => Host.LayoutChanged += value;
        remove => Host.LayoutChanged -= value;
    }
    public event Action? RedrawRequested;

    public void ShowStatus(string message)
    {
        if (disposed) return;
        message = string.Concat(message.Select(character => char.IsControl(character) ? ' ' : character));
        if (status.Text == message) return;
        status.Text = message;
    }

    public void AfterIdle()
    {
        bool visible = source.IsFocused && source.CaretVisible || result.IsFocused && result.CaretVisible;
        if (visible == caretVisible) return;
        caretVisible = visible;
        RequestRedraw();
    }

    private void RequestRedraw() => RedrawRequested?.Invoke();

    private void Select(string type)
    {
        if (type == selected) return;
        bool changesContent = (selected == "image") != (type == "image");
        if (selected != "image") drafts[selected] = source.Text;
        SetSelectorColor(selectors[selected], active: false);
        selected = type;
        selectionVersion++;
        SetSelectorColor(selectors[selected], active: true);
        if (type != "image") source.Text = drafts[type];
        result.Text = string.Empty;
        if (changesContent) Host.InvalidateLayout();
        ShowStatus(type == "image" ? "Write Clipboard copies the sample. Read Clipboard fills the image preview."
            : $"Selected {type}. Source and result show the original text.");
    }

    private static void SetSelectorColor(CrystalButton button, bool active) =>
        button.Style = button.Style with { Background = active ? new SKColor(31, 100, 119) : CrystalButtonStyle.Default.Background };

    private void Read() => RunClipboard(() =>
    {
        int version = selectionVersion;
        if (selected == "image")
        {
            if (imageBinding is null) { ShowStatus("Image clipboard is unavailable."); return; }
            var image = imageBinding.Value;
            if (disposed || version != selectionVersion) { image?.Dispose(); return; }
            if (image is null)
            {
                if (hasImage)
                {
                    preview.Image = BlankImage();
                    hasImage = false;
                }
                ShowStatus("The clipboard does not contain a raster image.");
                return;
            }
            preview.Image = image;
            hasImage = true;
            ShowStatus($"Read image · {image.Width} × {image.Height}");
            return;
        }

        var binding = textBindings[selected];
        if (binding is null) { ShowStatus($"The {selected} clipboard is unavailable."); return; }
        string? text = binding.Value;
        if (disposed || version != selectionVersion) return;
        result.Text = text ?? string.Empty;
        ShowStatus(text is null ? $"No {selected} representation is available."
            : $"Read {selected} · {text.Length:N0} characters");
    });

    private void Write()
    {
        if (selected == "image") { WriteImage(useResult: false); return; }
        RunClipboard(() =>
        {
            var binding = textBindings[selected];
            if (binding is null) { ShowStatus($"The {selected} clipboard is unavailable."); return; }
            binding.Value = source.Text;
            ShowStatus($"Copied {selected} · {source.Text.Length:N0} characters");
        });
    }

    private void WriteImage(bool useResult) => RunClipboard(() =>
    {
        if (imageBinding is null) { ShowStatus("Image clipboard is unavailable."); return; }
        if (useResult && !hasImage) { ShowStatus("Read an image before copying the result."); return; }
        imageBinding.Value = useResult ? preview.Image : sample.Image;
        ShowStatus(useResult ? "Copied the result image." : "Copied the sample image.");
    });

    private void RunClipboard(Action operation)
    {
        try { operation(); }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException or OverflowException)
        {
            ShowStatus(error.Message);
        }
    }

    private static LayoutParticipant ImageColumn(CrystalImage image) => new((owner, available, _) =>
    {
        float width = MathF.Floor((available.Width - Gap) / 2);
        var plan = image.Layout.Suggest((width, available.Height)).FirstOrDefault();
        return plan is null ? [] :
            [new LayoutProposition(owner, (width, plan.Size.Height), "Image column",
                children: [new LayoutSlot(plan, ((width - plan.Size.Width) / 2, 0))])];
    }, Arrange);

    private static SKImage BlankImage()
    {
        using var bitmap = new SKBitmap(1, 1);
        bitmap.Erase(SKColors.Transparent);
        return SKImage.FromBitmap(bitmap);
    }

    private LayoutParticipant BindEditor(CrystalTextEditor editor)
    {
        var participant = new LayoutParticipant((owner, available, _) =>
        {
            float width = MathF.Floor((available.Width - Gap) / 2);
            return width < 60 || available.Height < 48
                ? [] : [new LayoutProposition(owner, (width, available.Height), "Editor")];
        }, (plan, at) => editor.Bounds = new RectangleF(at.X, at.Y, plan.Size.Width, plan.Size.Height));
        Host.Bind(participant, editor);
        return participant;
    }

    private IEnumerable<LayoutProposition> Suggest(LayoutParticipant owner, (float Width, float Height) available,
        LayoutOrientation orientation)
    {
        if (available.Width < 160 || available.Height < 140) yield break;
        var commands = toolbar.Layout.Suggest(available, LayoutOrientation.Horizontal).FirstOrDefault();
        var labels = headings.Suggest((available.Width, 24), LayoutOrientation.Horizontal).FirstOrDefault();
        var info = status.Layout.Suggest((available.Width, 28)).FirstOrDefault();
        if (commands is null || labels is null || info is null) yield break;
        float labelsY = commands.Size.Height + Gap;
        float contentY = labelsY + labels.Size.Height + Gap;
        float statusY = available.Height - info.Size.Height;
        float contentHeight = statusY - Gap - contentY;
        if (contentHeight < 48) yield break;
        var content = (selected == "image" ? images : editors)
            .Suggest((available.Width, contentHeight), LayoutOrientation.Horizontal).FirstOrDefault();
        if (content is null) yield break;
        yield return new(owner, available, "Clipboard workbench", orientation,
            [new(commands, (0, 0)), new(labels, (0, labelsY)),
             new(content, (0, contentY)), new(info, (0, statusY))]);
    }

    private static void Arrange(LayoutProposition plan, (float X, float Y) origin)
    {
        foreach (var child in plan.Children)
            new LayoutPlacement(child.Proposition, (origin.X + child.Offset.X, origin.Y + child.Offset.Y)).Arrange();
    }

    private static SKImage MakeSample()
    {
        using var bitmap = new SKBitmap(164, 92);
        using var canvas = new SKCanvas(bitmap);
        using var paint = new SKPaint { Color = new SKColor(251, 190, 78), IsAntialias = true };
        canvas.Clear(new SKColor(22, 107, 123));
        canvas.DrawCircle(51, 46, 26, paint);
        paint.Color = new SKColor(237, 242, 248);
        canvas.DrawRoundRect(new SKRect(85, 26, 142, 66), 9, 9, paint);
        canvas.Flush();
        return SKImage.FromBitmap(bitmap);
    }

    private T Keep<T>(T resource) where T : IDisposable
    {
        resources.Add(resource);
        return resource;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Host.Dispose();
        toolbar.Dispose();
        for (int i = resources.Count - 1; i >= 0; i--) resources[i].Dispose();
    }
}
