using System.Drawing;
using System.Text;
using System.Text.Json.Nodes;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using CrystalSkia.net;
using SkiaSharp;

namespace CrystalSplitterDemo;

internal sealed class SplitterPanel : ICrystalPanel
{
    private static readonly string[] Names = ["Editors", "Competing", "Adaptive", "Aspect", "Nested"];
    private static readonly string[] Appearances = ["Line", "Dots", "Handle", "Hover only"];
    private readonly CrystalPanelServices services;
    private readonly ICrystalCursor?[][] dividerCursors;
    private int cursorMode;

    private static readonly CrystalScrollBarStyle MatchedScrollBars = CrystalScrollBarStyle.Default with
    {
        Draw = (canvas, bar) =>
        {
            var thumb = bar.Thumb;
            thumb.Inflate(bar.Orientation == ScrollBarOrientation.Vertical ? -2 : 0,
                bar.Orientation == ScrollBarOrientation.Horizontal ? -2 : 0);
            using var paint = new SKPaint { IsAntialias = true, Color = bar.IsDragging ? new SKColor(125, 230, 247)
                : bar.IsHovered ? new SKColor(110, 172, 195) : new SKColor(73, 108, 135) };
            canvas.DrawRoundRect(thumb, 5, 5, paint);
        }
    };
    private readonly AnsiSkiaRenderer renderer = new() { FontSize = 15 };
    private readonly CrystalToolBar commands = new();
    private readonly List<IDisposable> shellResources = [];
    private readonly List<IDisposable> sceneResources = [];
    private readonly List<CrystalTextEditor> editors = [];
    private readonly LayoutParticipant diagnostics;
    private readonly CrystalButton[] requirementCommands;
    private RectangleF diagnosticsBounds;
    private CrystalSplitter? splitter;
    private CrystalSplitter? nested;
    private CrystalSplitter.Pane first = null!, second = null!;
    private RequirementPane? requirementA, requirementB;
    private JsonObject? snapshot;
    private int savedScenario, scenario, appearance;
    private bool opaque, caretVisible, disposed;
    private string status = "Drag the divider or focus it and use the arrow keys. Shift takes a larger step.";

    public SplitterPanel(CrystalPanelServices services)
    {
        this.services = services;
        dividerCursors =
        [
            [null, null],
            [CreateCursor(true, false), CreateCursor(false, false)],
            [CreateCursor(true, true), CreateCursor(false, true)],
            [InheritedCrystalCursor.Instance, InheritedCrystalCursor.Instance]
        ];
        for (int i = 0; i < Names.Length; i++)
        {
            int index = i;
            AddButton(commands, Names[i], () => SwitchScenario(index), shellResources);
        }
        AddButton(commands, "Rotate", Rotate, shellResources);
        AddButton(commands, "Center", Center, shellResources);
        AddButton(commands, "Capture", Capture, shellResources);
        AddButton(commands, "Restore", () => Restore(false), shellResources);
        AddButton(commands, "Replace", () => Restore(true), shellResources);
        AddButton(commands, "Copy JSON", CopyJson, shellResources);
        AddButton(commands, "Grip", CycleAppearance, shellResources);
        AddButton(commands, "Fill", ToggleFill, shellResources);
        AddButton(commands, "Cursor", CycleCursor, shellResources);
        requirementCommands =
        [
            AddButton(commands, "A −", () => ChangeRequirement(requirementA, -72), shellResources),
            AddButton(commands, "A +", () => ChangeRequirement(requirementA, 72), shellResources),
            AddButton(commands, "B −", () => ChangeRequirement(requirementB, -72), shellResources),
            AddButton(commands, "B +", () => ChangeRequirement(requirementB, 72), shellResources)
        ];

        diagnostics = new LayoutParticipant(
            (owner, offer, _) => [new(owner, offer, "Diagnostics")],
            (plan, at) => diagnosticsBounds = new RectangleF(at.X, at.Y, plan.Size.Width, plan.Size.Height));
        Host = new CrystalLayoutHost(new LayoutParticipant(Suggest, Arrange));
        Host.Bind(commands.Host);
        Host.Bind(diagnostics, DrawDiagnostics);
        SwitchScenario(0);
    }

    public CrystalLayoutHost Host { get; }
    event Action? ICrystalInvalidation.LayoutChanged { add { } remove { } }
    public event Action? RedrawRequested;

    public void ShowStatus(string message)
    {
        status = message;
        RedrawRequested?.Invoke();
    }

    public void AfterIdle()
    {
        bool next = editors.Any(editor => editor.CaretVisible);
        if (next != caretVisible)
        {
            caretVisible = next;
            RedrawRequested?.Invoke();
        }
    }

    private IEnumerable<LayoutProposition> Suggest(LayoutParticipant owner, (float Width, float Height) offer,
        LayoutOrientation orientation)
    {
        const float gap = 8;
        const float footer = 110;
        var slots = new List<LayoutSlot>();
        var toolbar = commands.Layout.Suggest((offer.Width, offer.Height), LayoutOrientation.Horizontal).FirstOrDefault();
        float top = 0;
        if (toolbar is not null)
        {
            slots.Add(new(toolbar, (0, 0)));
            top = toolbar.Size.Height + gap;
        }

        if (offer.Height > top)
        {
            float diagnosticsHeight = Math.Min(footer, offer.Height - top);
            float footerY = offer.Height - diagnosticsHeight;
            if (footerY > top + gap)
            {
                var scene = splitter?.Layout.Suggest((offer.Width, footerY - top - gap)).FirstOrDefault();
                if (scene is not null) slots.Add(new(scene, (0, top)));
            }
            slots.Add(new(diagnostics.Suggest((offer.Width, diagnosticsHeight)).First(), (0, footerY)));
        }
        yield return new LayoutProposition(owner, offer, "Splitter lab", orientation, slots);
    }

    private void Arrange(LayoutProposition plan, (float X, float Y) origin)
    {
        if (splitter is { } current &&
            !plan.Children.Any(slot => ReferenceEquals(slot.Proposition.Participant, current.Layout)))
            current.Bounds = RectangleF.Empty;
        foreach (var slot in plan.Children)
            new LayoutPlacement(slot.Proposition, (origin.X + slot.Offset.X, origin.Y + slot.Offset.Y)).Arrange();
    }

    private void SwitchScenario(int index)
    {
        if (splitter is not null && scenario == index) return;
        DetachSplitter();
        DisposeScene();
        scenario = index;
        switch (index)
        {
            case 0:
                first = Editor("Editable notes\n\nSelect, copy, paste, or scroll.\n\n" +
                    string.Join('\n', Enumerable.Range(1, 28).Select(i => $"Workspace note {i:00}\tReady")));
                second = Editor("Reference (read-only)\n\nSelect and copy text here while keeping this pane protected.\n\n" +
                    "Tab traverses from this pane to the surrounding controls.", readOnly: true);
                break;
            case 1:
                requirementA = new RequirementPane(renderer, "Pane A", new SKColor(33, 58, 78), 260);
                requirementB = new RequirementPane(renderer, "Pane B", new SKColor(62, 49, 74), 300);
                first = requirementA.Binding;
                second = requirementB.Binding;
                break;
            case 2:
                var adaptive = new CrystalToolBar(new FlowLayout(6, 6));
                AddButton(adaptive, "Run inventory", () => ShowStatus("Simulated run started."), sceneResources, "▶")
                    .ContentOrientation = LayoutOrientation.Horizontal;
                AddButton(adaptive, "Inspect results", () => ShowStatus("Simulated results selected."), sceneResources, "◆")
                    .ContentOrientation = LayoutOrientation.Horizontal;
                AddButton(adaptive, "Open history", () => ShowStatus("Simulated history selected."), sceneResources, "↺")
                    .ContentOrientation = LayoutOrientation.Vertical;
                AddButton(adaptive, "Stop execution", () => ShowStatus("Simulated run stopped."), sceneResources, "■")
                    .ContentOrientation = LayoutOrientation.Vertical;
                Keep(adaptive);
                first = new CrystalSplitter.Pane(adaptive.Layout, adaptive.Host);
                second = Editor("Adaptive toolbar\n\nNarrow the toolbar allocation until its buttons wrap or select compact presentations. Rotate the divider to explore height constraints.", true);
                break;
            case 3:
                var image = Keep(new CrystalImage(Rasterize(240, 144, "5 : 3"), ownsImage: true)
                {
                    SizeRange = new(new SizeF(60, 36), new SizeF(240, 144))
                });
                first = new CrystalSplitter.Pane(
                    new LayoutChild(image.Layout, default, LayoutAlignment.Center, LayoutAlignment.Center),
                    image.Draw, Invalidation: image);
                second = Editor("Aspect-preserving presentation\n\nThe image is centered in pane A. Drag the divider while watching allocated and accepted sizes below.", true);
                break;
            default:
                first = Editor("TEST INVENTORY\n\nNative\n    Clipboard persistence\n    Key mappings\n\nManaged\n    Layout negotiation\n    Splitter interaction", true);
                nested = Keep(new CrystalSplitter(
                    Editor("EXECUTION OUTPUT\n\n[simulated] Starting registered tests\n[simulated] Clipboard persistence passed\n[simulated] Layout negotiation passed", true),
                    Editor("TEST DETAILS\n\nLayout negotiation\nStatus: Passed\nElapsed: 120 ms", true),
                    LayoutOrientation.Vertical, .58f));
                second = new CrystalSplitter.Pane(nested.Layout, nested);
                break;
        }
        var next = Keep(new CrystalSplitter(first, second, ratio: index == 4 ? .29f : .5f));
        StyleSplitter(next);
        if (nested is not null) StyleSplitter(nested);
        PublishSplitter(next);
        foreach (var command in requirementCommands) command.Enabled = index == 1;
        ShowStatus(index == 1 ? "Use A+/A− and B+/B− to change each pane's minimum width and height." :
            "Drag or use arrows on the divider. Capture and Copy JSON are separate commands.");
    }

    private CrystalSplitter.Pane Editor(string text, bool readOnly = false)
    {
        var editor = Keep(new CrystalTextEditor(RectangleF.Empty)
        {
            Options = new() { MultiLine = true, WordWrap = true, IsReadOnly = readOnly, AcceptsTab = false },
            Text = text,
            ScrollBarStyle = opaque ? MatchedScrollBars : CrystalScrollBarStyle.Default,
            BackgroundColor = readOnly ? Color.FromArgb(23, 35, 52) : Color.FromArgb(27, 40, 60),
            TextColor = Color.FromArgb(230, 239, 251),
            Cursor = new StandardCrystalCursor(CrystalCursor.Text),
            WriteClipboardText = services.WriteClipboard
        });
        editors.Add(editor);
        var target = new EditorTarget(editor, services.ReadClipboard, ShowStatus);
        editor.RequestClipboardText = target.Paste;
        var participant = new LayoutParticipant((owner, offer, _) =>
            offer.Width >= 18 && offer.Height >= 18 ? [new(owner, offer, "Text editor")] : [],
            (plan, at) => target.Bounds = new RectangleF(at.X, at.Y, plan.Size.Width, plan.Size.Height));
        return new(new LayoutChild(participant), editor.OnDraw, target, editor);
    }

    private CrystalButton AddButton(CrystalToolBar toolbar, string title, Action onPress, List<IDisposable> resources,
        string? icon = null)
    {
        var label = new CrystalText(title, renderer);
        resources.Add(label);
        CrystalImage? image = null;
        if (icon is not null)
        {
            label.SizeRange = new(new SizeF(56, 6), CrystalSizeRange.Adaptive.Maximum);
            image = new CrystalImage(Rasterize(24, 24, icon), ownsImage: true)
            {
                SizeRange = new(new SizeF(14, 14), new SizeF(24, 24))
            };
            resources.Add(image);
        }
        var button = new CrystalButton(label, image)
        {
            PermittedPresentations = image is null ? ButtonPresentation.Text : ButtonPresentation.All
        };
        button.Activated += _ => onPress();
        resources.Add(button);
        toolbar.Add(button, useSharedStyle: true);
        return button;
    }

    private SKImage Rasterize(int width, int height, string label)
    {
        using var surface = SKSurface.Create(new SKImageInfo(width, height));
        var canvas = surface.Canvas;
        canvas.Clear(new SKColor(41, 73, 100));
        using var paint = new SKPaint { Color = new SKColor(129, 211, 225), IsAntialias = true };
        if (width > 24)
        {
            canvas.DrawRect(SKRect.Create(0, 0, width, 5), paint);
            canvas.DrawRect(SKRect.Create(0, height - 5, width, 5), paint);
        }
        using var font = new SKFont(renderer.GetTypeface(renderer.FontFamily), width > 24 ? 30 : 15);
        canvas.DrawText(label, width / 2f, height / 2f + font.Size / 3, SKTextAlign.Center, font, paint);
        return surface.Snapshot();
    }

    private void Rotate()
    {
        if (splitter is not { } current) return;
        current.Orientation = current.Orientation == LayoutOrientation.Horizontal
            ? LayoutOrientation.Vertical : LayoutOrientation.Horizontal;
        ShowStatus(current.Orientation == LayoutOrientation.Horizontal ? "Left–right split" : "Top–bottom split");
    }

    private void Center()
    {
        if (splitter is not { } current) return;
        current.Ratio = .5f;
        ShowStatus("Requested a 50/50 split.");
    }

    private void Capture()
    {
        if (splitter is not { } current) return;
        snapshot = new JsonObject { ["main"] = current.CaptureState(), ["nested"] = nested?.CaptureState() };
        savedScenario = scenario;
        ShowStatus($"Captured {Names[scenario]} divider state. Use Copy JSON to inspect it.");
    }

    private void Restore(bool replace)
    {
        if (splitter is not { } current || snapshot?["main"] is not JsonObject main || savedScenario != scenario)
        {
            ShowStatus("Capture state in this scenario first.");
            return;
        }
        if (replace)
        {
            var next = Keep(new CrystalSplitter(first, second, current.Orientation));
            StyleSplitter(next);
            next.RestoreState(main);
            DetachSplitter();
            sceneResources.Remove(current);
            current.Dispose();
            if (nested is not null && snapshot["nested"] is JsonObject child) nested.RestoreState(child);
            PublishSplitter(next);
        }
        else
        {
            current.RestoreState(main);
            if (nested is not null && snapshot["nested"] is JsonObject child) nested.RestoreState(child);
        }
        ShowStatus(replace ? "Replaced the outer splitter and restored the captured ratios." : "Restored captured divider state.");
    }

    private void CopyJson()
    {
        if (snapshot is null) ShowStatus("Capture state first.");
        else if (services.WriteClipboard is { } write)
        {
            ShowStatus($"Copied captured {Names[savedScenario]} state as JSON.");
            write(snapshot.ToJsonString());
        }
    }

    private void CycleAppearance()
    {
        appearance = (appearance + 1) % Appearances.Length;
        ApplyAppearance();
        ShowStatus($"Divider appearance · {Appearances[appearance]}");
    }

    private void ToggleFill()
    {
        opaque = !opaque;
        ApplyAppearance();
        ShowStatus(opaque ? "Opaque splitter interior" : "Transparent splitter interior");
    }

    private void ApplyAppearance()
    {
        if (splitter is { } current) StyleSplitter(current);
        if (nested is not null) StyleSplitter(nested);
        foreach (var editor in editors)
            editor.ScrollBarStyle = opaque ? MatchedScrollBars : CrystalScrollBarStyle.Default;
    }

    private ICrystalCursor CreateCursor(bool horizontal, bool animated)
    {
        var art = new DividerCursorArt(horizontal);
        shellResources.Add(art);
        return art.CreateProvider(animated);
    }

    private void CycleCursor()
    {
        cursorMode = (cursorMode + 1) % dividerCursors.Length;
        if (splitter is { } current) ApplyCursors(current);
        if (nested is not null) ApplyCursors(nested);
        string[] names = ["Standard resize", "Graphic arrows", "Animated arrows", "Inherited window cursor"];
        ShowStatus(names[cursorMode]);
    }

    private void ApplyCursors(CrystalSplitter control)
    {
        control.HorizontalDividerCursor = dividerCursors[cursorMode][0];
        control.VerticalDividerCursor = dividerCursors[cursorMode][1];
    }

    private void StyleSplitter(CrystalSplitter control)
    {
        ApplyCursors(control);
        control.Style = CrystalSplitterStyle.Default with
        {
            Padding = new SizeF(6, 6), DividerExtent = 12,
            Background = opaque ? new SKColor(27, 45, 66) : SKColors.Transparent,
            Border = new SKColor(74, 103, 130), CornerRadius = 8
        };
        control.DrawDivider = PaintGrip;
        control.DrawFrame = appearance == 2 ? PaintRoundedFrame : null;
    }

    private static void PaintRoundedFrame(SKCanvas canvas, CrystalSplitter splitter)
    {
        var bounds = splitter.Bounds;
        var rect = SKRect.Create(bounds.X + 1, bounds.Y + 1, Math.Max(0, bounds.Width - 2), Math.Max(0, bounds.Height - 2));
        using var paint = new SKPaint { IsAntialias = true, Color = splitter.Style.Background };
        if (paint.Color.Alpha != 0) canvas.DrawRoundRect(rect, 8, 8, paint);
        paint.Color = splitter.Style.Border;
        paint.Style = SKPaintStyle.Stroke;
        paint.StrokeWidth = 2;
        canvas.DrawRoundRect(rect, 8, 8, paint);
    }

    private void PaintGrip(SKCanvas canvas, CrystalSplitter control)
    {
        var bounds = control.DividerBounds;
        bool verticalBar = control.Orientation == LayoutOrientation.Horizontal;
        bool active = control.IsDragging || control.IsDividerFocused;
        bool highlighted = active || control.IsDividerHovered;
        using var paint = new SKPaint
        {
            IsAntialias = true,
            Color = active ? control.Style.ActiveDivider
                : highlighted ? control.Style.HoverDivider : control.Style.Divider
        };
        var center = new SKPoint(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
        switch (appearance)
        {
            case 0:
                paint.StrokeWidth = highlighted ? 2 : 1;
                if (verticalBar) canvas.DrawLine(center.X, bounds.Top, center.X, bounds.Bottom, paint);
                else canvas.DrawLine(bounds.Left, center.Y, bounds.Right, center.Y, paint);
                break;
            case 1:
                for (int i = -2; i <= 2; i++)
                    canvas.DrawCircle(center.X + (verticalBar ? 0 : i * 6), center.Y + (verticalBar ? i * 6 : 0), 1.6f, paint);
                break;
            case 2:
                canvas.DrawRoundRect(SKRect.Create(center.X - (verticalBar ? 4 : 22),
                    center.Y - (verticalBar ? 22 : 4), verticalBar ? 8 : 44, verticalBar ? 44 : 8), 4, 4, paint);
                break;
            case 3 when highlighted:
                canvas.DrawRect(SKRect.Create(bounds.X, bounds.Y, bounds.Width, bounds.Height), paint);
                break;
        }
    }

    private void DrawDiagnostics(SKCanvas canvas)
    {
        canvas.ClipRect(SKRect.Create(diagnosticsBounds.X, diagnosticsBounds.Y, diagnosticsBounds.Width, diagnosticsBounds.Height));
        using var font = new SKFont(renderer.GetTypeface(renderer.FontFamily), 15);
        using var paint = new SKPaint { Color = new SKColor(195, 215, 235), IsAntialias = true };
        float baseline = diagnosticsBounds.Top + 16;
        if (splitter is not { } current)
        {
            Draw("Changing scenario…");
            return;
        }
        var split = current.AcceptedSplit;
        Draw($"{Names[scenario]}   Requested {current.Ratio:P0}   " +
            (split is null ? "No compatible proposition at this size" : $"Achieved {split.ActualRatio:P0}"));
        if (split is not null)
        {
            float distributable = current.Orientation == LayoutOrientation.Horizontal
                ? split.RegionA.Width + split.RegionB.Width : split.RegionA.Height + split.RegionB.Height;
            Draw($"Interior {Size(split.Size)}   Distributable {distributable:0.#} px");
            Draw(PaneDetails("A", split.RegionA, split.Children[0].Proposition));
            Draw(PaneDetails("B", split.RegionB, split.Children[1].Proposition));
        }
        if (requirementA is not null && requirementB is not null)
            Draw($"Spatial minimums (width × height)   A {requirementA.Minimum:0} × {requirementA.Minimum / 2:0}   B {requirementB.Minimum:0} × {requirementB.Minimum / 2:0}");
        else if (nested is not null)
            Draw($"Nested divider   Requested {nested.Ratio:P0}   Achieved {nested.ActualRatio?.ToString("P0") ?? "unavailable"}");
        Draw(status);

        void Draw(string line)
        {
            canvas.DrawText(line, diagnosticsBounds.Left, baseline, font, paint);
            baseline += 17;
        }
    }

    private static string PaneDetails(string label, SplitRegion region, LayoutProposition accepted) =>
        $"{label}   allocation {Size((region.Width, region.Height))}   accepted {Size(accepted.Size)}   {Describe(accepted)}";

    private static string Describe(LayoutProposition plan)
    {
        if (plan.Children.Count == 0 || Enum.TryParse<ButtonPresentation>(plan.Presentation, out _))
            return plan.Presentation;
        return string.Join(", ", plan.Children.Select(slot => Describe(slot.Proposition)).Distinct());
    }

    private static string Size((float Width, float Height) size) => $"{size.Width:0.#} × {size.Height:0.#}";

    private void ChangeRequirement(RequirementPane? pane, int delta)
    {
        if (pane is null) return;
        pane.Minimum = Math.Clamp(pane.Minimum + delta, 40, 1200);
        ShowStatus($"{pane.Name} spatial minimum updated.");
    }

    internal bool HandleCommand(CrystalPanelKey input)
    {
        if (input.OtherModifiers) return false;
        if (input.Control && scenario == 1)
        {
            switch ((int)input.Key)
            {
                case '1': ChangeRequirement(requirementA, -72); return true;
                case '2': ChangeRequirement(requirementA, 72); return true;
                case '3': ChangeRequirement(requirementB, -72); return true;
                case '4': ChangeRequirement(requirementB, 72); return true;
            }
        }
        if (input.Control && input.Key == KeyCode.F11) { CycleCursor(); return true; }
        if (input.Control) return false;
        switch (input.Key)
        {
            case >= KeyCode.F1 and <= KeyCode.F5: SwitchScenario((int)input.Key - (int)KeyCode.F1); break;
            case KeyCode.F6: Rotate(); break;
            case KeyCode.F7: Capture(); break;
            case KeyCode.F8: Restore(false); break;
            case KeyCode.F9: CopyJson(); break;
            case KeyCode.F10: Restore(true); break;
            case KeyCode.F11: CycleAppearance(); break;
            case KeyCode.F12: ToggleFill(); break;
            default: return false;
        }
        return true;
    }

    private T Keep<T>(T item) where T : IDisposable
    {
        sceneResources.Add(item);
        return item;
    }

    private void DetachSplitter()
    {
        var previous = splitter;
        // Unbind and invalidation can synchronously redraw. Suggest and draw the shell during the handoff.
        splitter = null;
        if (previous is null) return;
        Host.Unbind(previous.Layout);
        Host.InvalidateLayout();
    }

    private void PublishSplitter(CrystalSplitter next)
    {
        Host.Bind(next);
        splitter = next;
        Host.InvalidateLayout();
    }

    private void DisposeScene()
    {
        for (int i = sceneResources.Count - 1; i >= 0; i--) sceneResources[i].Dispose();
        sceneResources.Clear();
        editors.Clear();
        requirementA = requirementB = null;
        nested = null;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        splitter = null;
        Host.Dispose();
        DisposeScene();
        commands.Dispose();
        for (int i = shellResources.Count - 1; i >= 0; i--) shellResources[i].Dispose();
    }

    private sealed class RequirementPane : ICrystalInvalidation
    {
        private readonly LayoutParticipant layout;
        private readonly SKColor fill;
        private readonly AnsiSkiaRenderer renderer;
        private RectangleF bounds;
        private float minimum;

        public RequirementPane(AnsiSkiaRenderer renderer, string name, SKColor fill, float minimum)
        {
            Name = name;
            this.renderer = renderer;
            this.fill = fill;
            this.minimum = minimum;
            layout = new LayoutParticipant((owner, offer, _) =>
                offer.Width >= Minimum && offer.Height >= Minimum / 2 ? [new(owner, offer, Name)] : [],
                (plan, at) => bounds = new RectangleF(at.X, at.Y, plan.Size.Width, plan.Size.Height));
        }

        public string Name { get; }
        public float Minimum
        {
            get => minimum;
            set
            {
                if (minimum == value) return;
                minimum = value;
                layout.Invalidate();
                LayoutChanged?.Invoke();
            }
        }
        public event Action? LayoutChanged;
        event Action? ICrystalInvalidation.RedrawRequested { add { } remove { } }
        public CrystalSplitter.Pane Binding => new(new LayoutChild(layout), Draw, Invalidation: this);

        private void Draw(SKCanvas canvas)
        {
            using var paint = new SKPaint { Color = fill, IsAntialias = true };
            canvas.DrawRect(SKRect.Create(bounds.X, bounds.Y, bounds.Width, bounds.Height), paint);
            paint.Color = new SKColor(225, 238, 248);
            using var font = new SKFont(renderer.GetTypeface(renderer.FontFamily), 20);
            canvas.DrawText(Name, bounds.X + 12, bounds.Y + 30, font, paint);
        }
    }

    private sealed class EditorTarget(CrystalTextEditor editor, Func<string?>? read, Action<string> status)
        : ICrystalInteractionTarget, ICrystalCursor
    {
        private int focusVersion;
        private bool pasting;
        public RectangleF Bounds { get => editor.Bounds; set => editor.Bounds = value; }
        public CrystalCursorKind CursorKind => editor.CursorKind;
        public ICrystalCursor? ResolveCursor() => editor.ResolveCursor();
        public event Action? CursorChanged { add => editor.CursorChanged += value; remove => editor.CursorChanged -= value; }
        public void SetFocus(bool focused)
        {
            if (focused != editor.IsFocused) focusVersion++;
            editor.SetFocus(focused);
        }

        public void KeyDown(KeyCode key, bool shift, bool control)
        {
            int code = (int)key;
            int scalar = (code & 0xff000000) == 0x01000000 ? code & 0xffffff :
                code is >= 32 and <= 126 or >= 160 and <= 255 ? code : -1;
            if (!control && Rune.TryCreate(scalar, out var rune) && !Rune.IsControl(rune))
                editor.TextInput(rune.ToString());
            else editor.KeyDown(key, shift, control);
        }

        public void Paste()
        {
            if (pasting || read is null) return;
            var before = Snapshot();
            pasting = true;
            try
            {
                var value = read();
                if (value is not null && editor.IsFocused && before == Snapshot()) editor.Paste(value);
            }
            catch (ArgumentException error) { status(error.Message); }
            finally { pasting = false; }

            (int, string, int, int, int) Snapshot() =>
                (focusVersion, editor.Text, editor.Caret, editor.SelectionStart, editor.SelectionLength);
        }

        public void PointerDown(PointF position, CrystalMouseButton button)
        {
            switch (button)
            {
                case CrystalMouseButton.WheelUp: editor.ScrollBy(0, -54); break;
                case CrystalMouseButton.WheelDown: editor.ScrollBy(0, 54); break;
                case CrystalMouseButton.WheelLeft: editor.ScrollBy(-54, 0); break;
                case CrystalMouseButton.WheelRight: editor.ScrollBy(54, 0); break;
                default: editor.PointerDown(position, button); break;
            }
        }

        public void UpdatePointerOver(PointF? position) => editor.UpdatePointerOver(position);
        public void PointerMove(PointF position) => editor.PointerMove(position);
        public void PointerUp(PointF position, CrystalMouseButton button) => editor.PointerUp(position, button);
        public bool HandleTab(bool shift) => editor.HandleTab(shift);
        public void TextInput(string text) => editor.TextInput(text);
        public void OnIdle(double timeSeconds) => editor.OnIdle(timeSeconds);
        public void CancelPointerCapture() => ((ICrystalInteractionTarget)editor).CancelPointerCapture();
    }
}
