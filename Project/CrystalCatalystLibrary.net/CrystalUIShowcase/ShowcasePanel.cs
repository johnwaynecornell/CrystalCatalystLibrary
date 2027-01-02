using System.Drawing;
using System.Globalization;
using System.Text;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using CrystalSkia.net;
using SkiaSharp;
using JWCEssentials.net.FileSystems;

namespace CrystalUIShowcase;

/// <summary>Live library examples, with explanatory text in the same layout.</summary>
public sealed class ShowcasePanel : ICrystalPanel
{
    private readonly AnsiSkiaRenderer renderer = new() { FontSize = 16 };
    private readonly List<IDisposable> resources = [];
    private readonly CrystalTabSource source = new();
    private readonly CrystalTabs tabs;
    private readonly CrystalSlider slider, verticalSlider;
    private readonly CrystalTextEditor entry;
    private readonly CrystalImage lockImage;
    private CrystalLockGlyph.Realization lockRealization;
    private readonly CrystalButton lockButton, paletteButton, modeButton, addButton, removeButton, placementButton;
    private readonly LayoutParticipant notes, entryLayout;
    private RectangleF notesBounds;
    private RectangleF lockArea, sliderArea, tabArea, lockInfo, sliderInfo, tabInfo;
    private bool locked = true, alternate, syncing, invalid;
    private float value = 1.5f;
    private int nextTab, headerAcquires, headerReleases, contentAcquires, contentReleases;
    private bool disposed, showParameters, showContext, showTree, showPicker;
    private readonly ParameterShowcase parameterShowcase;
    private readonly ContextShowcase contextShowcase;
    private readonly TreeShowcase treeShowcase;
    private readonly CrystalButton pageButton;
    private readonly CrystalFilePicker picker;
    private readonly CrystalButton pickerMode;
    private readonly CrystalText pickerNotes, pickerEntryInfo;
    private static readonly SKColor Cyan = new(91, 210, 224);
    private static readonly SKColor Gold = new(240, 181, 93);
    private static readonly SKColor Background = new(21, 28, 38);

    public ShowcasePanel(CrystalPanelServices services)
        : this(services, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)) { }

    // The hosted example can be exercised against an isolated directory.
    internal CrystalFilePicker FilePicker => picker;

    internal ShowcasePanel(CrystalPanelServices services, string pickerDirectory)
    {
        Host = new(new LayoutParticipant(Suggest, Arrange)) { Background = Background };
        notes = Fill("Explanations", r => notesBounds = r);
        Host.Bind(notes, DrawNotes);
        parameterShowcase = new(renderer, services);
        resources.Add(parameterShowcase);
        Host.Bind(parameterShowcase.Host);
        contextShowcase = new(renderer, services);
        resources.Add(contextShowcase);
        Host.Bind(contextShowcase.Host);
        treeShowcase = new(renderer);
        resources.Add(treeShowcase);
        Host.Bind(treeShowcase.Host);
        picker = new(renderer, pickerDirectory,
            new(FilePickerMode.Open, [".json", ".png", ".svg"]), copyText: services.WriteClipboard, readText: services.ReadClipboard);
        resources.Add(picker); Host.Bind(picker.Layout, picker);
        picker.ContextFallbackProvider = (target, pos) => target is CrystalTextEditor editor
            ? CrystalContextMenu.Text(editor, pos, renderer.GetFont(renderer.GetTypeface(renderer.FontFamily), 14, false, false))
            : null;
        pickerNotes = new("FileSystem → accepted navigation → CrystalTree / CrystalList. Selection never writes.", renderer);
        resources.Add(pickerNotes); Host.Bind(pickerNotes);
        pickerEntryInfo = new("Current entry: none", renderer);
        resources.Add(pickerEntryInfo); Host.Bind(pickerEntryInfo);
        picker.CurrentEntryChanged += () =>
        {
            var entry = picker.CurrentEntry;
            pickerEntryInfo.Text = entry is null ? "Current entry: none"
                : $"Current {(entry.IsDirectory ? "directory" : "file")}: {entry.Name}" +
                  (entry.IsLink ? " · link" : "") + (entry.IsHidden ? " · hidden" : "");
        };
        picker.SelectionAccepted += path => pickerNotes.Text = "Selected: " + path;
        picker.SelectionsAccepted += paths => pickerNotes.Text = $"Accepted {paths.Count}: " + string.Join(" · ", paths);
        picker.SelectedEntriesChanged += () => pickerNotes.Text = $"{picker.SelectedEntries.Count} chosen. Enter filename to toggle choice.";
        picker.Cancelled += () => pickerNotes.Text = "Cancelled (no filesystem operation).";
        string[] modeNames = ["Open file", "Open files", "Select directory", "Select directories", "Select objects", "Save file"];
        FileSelectionOptions[] modes =
        [
            new(FilePickerMode.Open, [".json", ".png", ".svg"]),
            new(FilePickerMode.Open, [".json", ".png", ".svg"]) { AllowMultiple = true },
            new(FilePickerMode.Open) { EligibleEntries = FileEntryKind.Directory },
            new(FilePickerMode.Open) { EligibleEntries = FileEntryKind.Directory, AllowMultiple = true },
            new(FilePickerMode.Open, [".json", ".png", ".svg"]) { EligibleEntries = FileEntryKind.File | FileEntryKind.Directory, AllowMultiple = true },
            new(FilePickerMode.Save, [".json"], ".json")
        ];
        int modeIndex = 0;
        pickerMode = Button(modeNames[0], () =>
        {
            modeIndex = (modeIndex + 1) % modes.Length;
            picker.Options = modes[modeIndex];
            pickerMode!.Text!.Text = modeNames[modeIndex];
            pickerNotes.Text = $"Policy: {modeNames[modeIndex]}. Selection never writes.";
        });
        pageButton = Button("Switch showcase page", () =>
        {
            if (showParameters) { showParameters = false; showContext = true; }
            else if (showContext) { showContext = false; showTree = true; }
            else if (showTree) { showTree = false; treeShowcase.Withdraw(); showPicker = true; }
            else if (showPicker) { showPicker = false; picker.Bounds = RectangleF.Empty; }
            else showParameters = true;
            Host.InvalidateLayout();
            RedrawRequested?.Invoke();
        });

        lockImage = new CrystalImage(CrystalLockGlyph.CreateImage(locked, Cyan), ownsImage: true);
        resources.Add(lockImage);
        lockRealization = CrystalLockGlyph.Realize(locked, Cyan, width: 36, height: 36, rasterScale: 2);
        var lockLabel = new CrystalText("Toggle", renderer);
        resources.Add(lockLabel);
        lockButton = new CrystalButton(lockLabel, lockImage);
        resources.Add(lockButton);
        lockButton.Activated += _ => { locked = !locked; UpdateLock(); };
        Host.Bind(lockButton);
        paletteButton = Button("Color", () => { alternate = !alternate; UpdateLock(); });

        entry = new CrystalTextEditor(RectangleF.Empty, renderer)
        {
            Text = value.ToString(CultureInfo.InvariantCulture), Padding = new SizeF(5, 2),
            WriteClipboardText = services.WriteClipboard
        };
        entry.RequestClipboardText = () =>
        {
            if (services.ReadClipboard?.Invoke() is { } text && entry.IsFocused) entry.Paste(text);
        };
        resources.Add(entry);
        entryLayout = Fill("Authoritative numeric editor", r => entry.Bounds = r);
        Host.Bind(entryLayout, entry.OnDraw, entry, entry);
        slider = new CrystalSlider(() => value, SetValue, mode: CrystalSliderMode.Open);
        resources.Add(slider);
        Host.Bind(slider.Layout, slider.OnDraw, slider, slider);
        verticalSlider = new CrystalSlider(() => value, SetValue, mode: CrystalSliderMode.Open)
        {
            Orientation = SliderOrientation.Vertical
        };
        resources.Add(verticalSlider);
        Host.Bind(verticalSlider.Layout, verticalSlider.OnDraw, verticalSlider, verticalSlider);
        entry.Changed += EntryChanged;
        modeButton = Button("Bound / open", () =>
        {
            var mode = slider.Mode == CrystalSliderMode.Open ? CrystalSliderMode.Bounded : CrystalSliderMode.Open;
            slider.Mode = verticalSlider.Mode = mode;
            RedrawRequested?.Invoke();
        });
        tabs = new(source) { HeaderStyle = CrystalListStyle.Default with { Current = Cyan, Chosen = Gold } };
        tabs.SelectionChanged += () => RedrawRequested?.Invoke();
        Host.Bind(tabs.Host);
        addButton = Button("Add", AddTab);
        removeButton = Button("Remove", () => { if (tabs.SelectedItem is { } item) source.Remove(item); });
        placementButton = Button("Placement", () =>
        {
            tabs.Placement = (TabHeaderPlacement)(((int)tabs.Placement + 1) % 4);
            RedrawRequested?.Invoke();
        });
        for (int i = 0; i < 8; i++) AddTab();
        tabs.Select(source.Items[0]);
    }

    public CrystalLayoutHost Host { get; }
    public event Action? RedrawRequested;
    event Action? ICrystalInvalidation.LayoutChanged { add { } remove { } }
    public void AfterIdle() { if (Host.FocusedLeaf is CrystalTextEditor) RedrawRequested?.Invoke(); }

    private CrystalButton Button(string name, Action action)
    {
        var text = new CrystalText(name, renderer);
        var button = new CrystalButton(text);
        button.Activated += _ => action();
        resources.Add(text); resources.Add(button);
        Host.Bind(button);
        return button;
    }

    private void UpdateLock()
    {
        var next = CrystalLockGlyph.Realize(locked, alternate ? Gold : Cyan, width: 36, height: 36, rasterScale: 2);
        lockRealization.Dispose();
        lockRealization = next;
        lockImage.Image = CrystalLockGlyph.CreateImage(locked, alternate ? Gold : Cyan);
        RedrawRequested?.Invoke();
    }

    // Native panel key callbacks carry key symbols, not a composed text event.
    // Convert printable input only when the editor owns focus; leave shortcuts,
    // navigation and slider/button gestures to the ordinary host key routing.
    public bool Handle(CrystalPanelKey key)
    {
        if (Host.FocusedLeaf is not CrystalTextEditor focused || focused.IsReadOnly || key.Control || key.OtherModifiers) return false;
        int code = (int)key.Key;
        if (key.Key is >= KeyCode.KP_0 and <= KeyCode.KP_9)
            code = '0' + code - (int)KeyCode.KP_0;
        else if (key.Key == KeyCode.KP_Decimal) code = '.';
        else if (key.Key == KeyCode.KP_Subtract) code = '-';
        else if (key.Key == KeyCode.KP_Add) code = '+';
        else if (!OperatingSystem.IsWindows() && (code & unchecked((int)0xff000000)) == 0x01000000)
            code &= 0x00ffffff;
        else if (OperatingSystem.IsWindows() ? code >= 0xfe00 : code > 0xff) return false;
        if (!Rune.TryCreate(code, out var rune) || Rune.IsControl(rune) || code is 0x2028 or 0x2029)
            return false;
        focused.TextInput(rune.ToString());
        return true;
    }

    private void EntryChanged()
    {
        if (syncing) return;
        invalid = !float.TryParse(entry.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) || !float.IsFinite(v);
        if (!invalid) { value = v; RefreshSliders(); }
        RedrawRequested?.Invoke();
    }

    private void SetValue(float v)
    {
        value = v;
        syncing = true;
        try { entry.Text = v.ToString("G", CultureInfo.InvariantCulture); invalid = false; }
        finally { syncing = false; }
        RefreshSliders();
        RedrawRequested?.Invoke();
    }

    private void RefreshSliders()
    {
        slider.Refresh();
        verticalSlider.Refresh();
    }

    private void AddTab()
    {
        int id = ++nextTab;
        string title = $"Specimen {id}";
        // Logical dimensions and identity survive withdrawal. Each acquisition owns its own text.
        CrystalText? header = null, content = null;
        var item = new CrystalTabItem(LayoutFulfillment.FixedSize((125, 32)),
            () =>
            {
                headerAcquires++;
                header = new CrystalText(title, renderer);
                return new(header.Layout, header.Draw, null, header);
            },
            _ => { headerReleases++; header?.Dispose(); header = null; },
            () =>
            {
                contentAcquires++;
                content = new CrystalText($"Content for {title}", renderer);
                return new(content.Layout, content.Draw, null, content);
            },
            _ => { contentReleases++; content?.Dispose(); content = null; });
        source.Add(item);
        tabs.Select(item);
        RedrawRequested?.Invoke();
    }

    private static LayoutParticipant Fill(string name, Action<RectangleF> arrange) =>
        new((owner, size, _) => [new(owner, size, name)],
            (plan, at) => arrange(new(at.X, at.Y, plan.Size.Width, plan.Size.Height)));

    private IEnumerable<LayoutProposition> Suggest(LayoutParticipant owner, (float Width, float Height) size,
        LayoutOrientation orientation)
    {
        var slots = new List<LayoutSlot>();
        float w = Math.Max(0, size.Width), h = Math.Max(0, size.Height);
        bool wide = w >= 760;
        float top = Math.Min(44, h), avail = h - top;
        if (pageButton.Layout.Suggest((Math.Min(200, w), top)).FirstOrDefault() is { } page)
            slots.Add(new(page, (Math.Max(0, w - 205), 0)));
        if (showPicker)
        {
            if (pickerMode.Layout.Suggest((Math.Min(200, w * .48f), top)).FirstOrDefault() is { } mode) slots.Add(new(mode, (0, 0)));
            float note = Math.Min(24, avail / 7);
            if (picker.Layout.Suggest((w, Math.Max(0, avail - 2 * note))).FirstOrDefault() is { } pick) slots.Add(new(pick, (0, top)));
            if (pickerEntryInfo.Layout.Suggest((w, note)).FirstOrDefault() is { } entryInfo) slots.Add(new(entryInfo, (0, h - 2 * note)));
            if (pickerNotes.Layout.Suggest((w, note)).FirstOrDefault() is { } info) slots.Add(new(info, (0, h - note)));
            yield return new(owner, size, "Filesystem navigation showcase", orientation, slots);
            yield break;
        }
        if (showTree)
        {
            if (treeShowcase.Host.Layout.Suggest((w, avail)).FirstOrDefault() is { } treePage)
                slots.Add(new(treePage, (0, top)));
            yield return new(owner, size, "Hierarchy showcase", orientation, slots);
            yield break;
        }
        if (showContext)
        {
            if (contextShowcase.Host.Layout.Suggest((w, avail)).FirstOrDefault() is { } contextPage)
                slots.Add(new(contextPage, (0, top)));
            yield return new(owner, size, "Contextual actions showcase", orientation, slots);
            yield break;
        }
        if (showParameters)
        {
            if (parameterShowcase.Host.Layout.Suggest((w, avail)).FirstOrDefault() is { } editorPage)
                slots.Add(new(editorPage, (0, top)));
            yield return new(owner, size, "Parameter showcase", orientation, slots);
            yield break;
        }
        float a = avail * .27f, b = avail * .30f, c = avail - a - b;
        float specimen = wide ? w * .54f : w;
        Section(top, a, out var lockSpec, out _);
        Section(top + a, b, out var sliderSpec, out _);
        Section(top + a + b, c, out var tabSpec, out _);

        // The full-area background notes are noninteractive. Store geometry in Arrange, not during Suggest.
        var notePlan = notes.Suggest(size).Single();
        slots.Add(new(notePlan, (0, 0)));
        Add(lockSpec, lockButton.Layout, lockSpec.X + 8, lockSpec.Y + 26, Math.Min(125, lockSpec.Width * .34f), 36);
        Add(lockSpec, paletteButton.Layout, lockSpec.X + lockSpec.Width * .36f, lockSpec.Y + 26, Math.Min(105, lockSpec.Width * .33f), 36);
        Add(sliderSpec, entryLayout, sliderSpec.X + 8, sliderSpec.Y + 30, sliderSpec.Width * .29f, 35);
        Add(sliderSpec, slider.Layout, sliderSpec.X + sliderSpec.Width * .34f, sliderSpec.Y + 30, sliderSpec.Width * .53f, 35);
        Add(sliderSpec, verticalSlider.Layout, sliderSpec.X + sliderSpec.Width * .89f, sliderSpec.Y + 26,
            Math.Min(36, sliderSpec.Width * .09f), 84);
        Add(sliderSpec, modeButton.Layout, sliderSpec.X + 8, sliderSpec.Y + 70, Math.Min(160, sliderSpec.Width - 16), 32);
        float buttonWidth = Math.Max(0, (tabSpec.Width - 16) / 3);
        Add(tabSpec, addButton.Layout, tabSpec.X + 8, tabSpec.Y + 25, buttonWidth, 32);
        Add(tabSpec, removeButton.Layout, tabSpec.X + 8 + buttonWidth, tabSpec.Y + 25, buttonWidth, 32);
        Add(tabSpec, placementButton.Layout, tabSpec.X + 8 + 2 * buttonWidth, tabSpec.Y + 25, buttonWidth, 32);
        Add(tabSpec, tabs.Host.Layout, tabSpec.X + 8, tabSpec.Y + 83, tabSpec.Width - 16, tabSpec.Height - 87);
        yield return new(owner, size, "UI Showcase", orientation, slots);

        void Section(float y, float height, out RectangleF left, out RectangleF info)
        {
            if (wide) { left = new(0, y, specimen, height); info = new(specimen, y, w - specimen, height); }
            else { float split = height * .63f; left = new(0, y, w, split); info = new(0, y + split, w, height - split); }
        }
        void Add(RectangleF region, ILayoutParticipant p, float x, float y, float width, float height)
        {
            if (width <= 0 || height <= 0 || x >= region.Right || y >= region.Bottom) return;
            if (p.Suggest((Math.Min(width, region.Right - x), Math.Min(height, region.Bottom - y))).FirstOrDefault() is { } plan)
                slots.Add(new(plan, (x, y)));
        }
    }

    private void Arrange(LayoutProposition plan, (float X, float Y) at)
    {
        float w = plan.Size.Width, h = plan.Size.Height;
        float top = Math.Min(44, h), avail = h - top;
        float a = avail * .27f, b = avail * .30f;
        Section(top, a, out lockArea, out lockInfo);
        Section(top + a, b, out sliderArea, out sliderInfo);
        Section(top + a + b, avail - a - b, out tabArea, out tabInfo);
        foreach (var slot in plan.Children)
            slot.Proposition.Participant.Arrange(slot.Proposition, (at.X + slot.Offset.X, at.Y + slot.Offset.Y));
        void Section(float y, float height, out RectangleF left, out RectangleF info)
        {
            if (w >= 760) { float split = w * .54f; left = new(at.X, at.Y + y, split, height); info = new(at.X + split, at.Y + y, w - split, height); }
            else { float split = height * .63f; left = new(at.X, at.Y + y, w, split); info = new(at.X, at.Y + y + split, w, height - split); }
        }
    }

    private void DrawNotes(SKCanvas canvas)
    {
        Text(canvas, "Crystal UI Showcase", notesBounds.X + 10, notesBounds.Y + 29, Cyan, 24);
        Card(lockArea, "Lock / unlock glyph");
        Card(sliderArea, "Authoritative scalar");
        Card(tabArea, "Dynamic tabs");
        Information(canvas, lockInfo, "CrystalLockGlyph", "Direct drawing and CreateImage share one geometry. Realize supplies a borrowed GlyphInstance and an owning lifetime. Colors, size and lock state are consumer choices. See docs/CrystalLockGlyph.md.");
        Information(canvas, sliderInfo, "CrystalSlider", "Both slider orientations project the same unrestricted float. Drag or use Left/Right or Down/Up to update within [0,1]. Open mode signals an extended value; bounded mode only projects it. Refresh never writes. See docs/CrystalSlider.md.");
        Information(canvas, tabInfo, "CrystalTabs / CrystalTabSource", "Logical identity survives header overflow. Selected content alone is acquired. Add, remove, cycle placement or scroll. Release withdraws interaction first. See docs/CrystalTabs.md.");
        using (new SKAutoCanvasRestore(canvas, true))
        {
            canvas.ClipRect(Rect(lockArea));
            float x = lockArea.X + 12, y = lockArea.Y + 72;
            CrystalLockGlyph.Draw(canvas, new SKRect(x, y, x + 34, y + 34), true, Cyan);
            CrystalLockGlyph.Draw(canvas, new SKRect(x + 42, y, x + 94, y + 52), false, Gold);
            if (lockRealization.Instance.Image is { } image) canvas.DrawImage(image, new SKRect(x + 105, y, x + 141, y + 36));
            Text(canvas, locked ? "Locked" : "Unlocked", x + 152, y + 23, Cyan);
        }
        using (new SKAutoCanvasRestore(canvas, true))
        {
        canvas.ClipRect(Rect(sliderArea));
        Text(canvas, invalid ? "Invalid draft — value retained" : $"{slider.Mode} · value {value:G} · display {slider.DisplayValue:G}",
            sliderArea.X + 10, sliderArea.Y + 119, invalid ? Gold : Cyan);
        }
        using (new SKAutoCanvasRestore(canvas, true))
        {
        canvas.ClipRect(Rect(tabArea));
        Text(canvas, $"Headers {headerAcquires}/{headerReleases}  Content {contentAcquires}/{contentReleases}  (acquire/release)",
            tabArea.X + 10, tabArea.Y + 77, Cyan, 13);
        }
        void Card(RectangleF r, string title)
        {
            using var paint = new SKPaint { Color = new SKColor(31, 42, 56) };
            canvas.DrawRect(Rect(r), paint);
            Text(canvas, title, r.X + 8, r.Y + 20, SKColors.White, 17);
        }
    }

    private void Information(SKCanvas canvas, RectangleF r, string title, string body)
    {
        using var restore = new SKAutoCanvasRestore(canvas, true);
        canvas.ClipRect(Rect(r));
        using var paint = new SKPaint { Color = new SKColor(23, 33, 46), IsAntialias = true };
        canvas.DrawRect(Rect(r), paint);
        Text(canvas, title, r.X + 12, r.Y + 19, Cyan, 17);
        Text(canvas, "CrystalSkia.net  ·  CrystalSkia.net.dll", r.X + 12, r.Y + 37, Gold, 12);
        using var font = new SKFont(renderer.GetTypeface(renderer.FontFamily), 14);
        paint.Color = new SKColor(211, 224, 237);
        string line = ""; float y = r.Y + 56;
        foreach (string word in body.Split(' '))
        {
            string next = line.Length == 0 ? word : line + " " + word;
            if (font.MeasureText(next) > r.Width - 24 && line.Length > 0)
            { canvas.DrawText(line, r.X + 12, y, font, paint); y += 17; line = word; }
            else line = next;
        }
        if (line.Length > 0) canvas.DrawText(line, r.X + 12, y, font, paint);
    }

    private void Text(SKCanvas canvas, string text, float x, float y, SKColor color, float size = 14)
    {
        using var font = new SKFont(renderer.GetTypeface(renderer.FontFamily), size);
        using var paint = new SKPaint { Color = color, IsAntialias = true };
        canvas.DrawText(text, x, y, font, paint);
    }
    private static SKRect Rect(RectangleF r) => new(r.Left, r.Top, r.Right, r.Bottom);

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Host.Dispose();
        tabs.Dispose();
        lockRealization.Dispose();
        source.Clear();
        for (int i = resources.Count - 1; i >= 0; i--) resources[i].Dispose();
    }
}
