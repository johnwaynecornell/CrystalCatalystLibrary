using System.Drawing;
using System.Text.Json.Nodes;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using CrystalSkia.net;
using SkiaSharp;

namespace CrystalListDemo;

internal sealed class ListPanel : ICrystalPanel
{
    private readonly CrystalPanelServices services;
    private readonly CrystalListSource source = new();
    private readonly CrystalList list;
    private readonly CrystalToolBar toolbar = new();
    private readonly AnsiSkiaRenderer renderer = new() { FontSize = 16 };
    private readonly SKFont contextFont;
    private bool pasting, disposed;
    private readonly List<IDisposable> shell = [], borrowed = [];
    private readonly List<CrystalTextEditor> activeEditors = [];
    private readonly List<TestItem> inventory = [];
    private readonly CrystalListSelection chosen = new(multiple: true);
    private readonly LayoutParticipant footer;
    private RectangleF footerBounds;
    private CrystalListItem? testHeading, informationHeading;
    private int scene, acquisitions, releases, generations, nextTest;
    private bool horizontal, custom, filtered, caretVisible;
    private string status = "";
    private static readonly CrystalListStyle CustomStyle = CrystalListStyle.Default with
    {
        Background = new SKColor(15, 37, 50, 170), Padding = new SizeF(9, 7), Border = new SKColor(84, 169, 181)
    };

    public ListPanel(CrystalPanelServices services)
    {
        this.services = services;
        list = new(source);
        contextFont = new SKFont(renderer.GetTypeface(renderer.FontFamily), 15);
        list.ContextProvider = (item, at) => inventory.Find(test => ReferenceEquals(test.Item, item)) is { } test
            ? new(TestContext(test, at ?? new PointF(list.ItemBounds(item).Left, list.ItemBounds(item).Bottom))) : default;
        foreach ((string title, int index) in new[] { ("Borrowed", 0), ("Lazy", 1), ("Editors", 2), ("Inventory", 3), ("Style", 4) })
            Button(toolbar, title, () => Switch(index), shell);
        Button(toolbar, "Rotate", () => { horizontal = !horizontal; Switch(scene); }, shell);
        Button(toolbar, "Theme", () => { custom = !custom; ApplyStyle(); }, shell);
        Button(toolbar, "Filter", () => { if (scene == 3) { filtered = !filtered; PublishInventory(); } }, shell);
        Button(toolbar, "Add", () => { if (scene == 3) { AddTest(); PublishInventory(); } }, shell);
        Button(toolbar, "Remove", RemoveTest, shell);
        Button(toolbar, "Reverse", () => { if (scene == 3) { inventory.Reverse(); PublishInventory(); } }, shell);
        Button(toolbar, "Run chosen", RunChosen, shell);
        Button(toolbar, "Choose current", () =>
        {
            if (scene == 3 && list.CurrentItem is ICrystalListSelectable item) chosen.Choose(item);
        }, shell);
        Button(toolbar, "Clear chosen", () => { if (scene == 3) chosen.ClearSelection(); }, shell);
        footer = new LayoutParticipant((owner, size, _) => [new(owner, size, "Diagnostics")],
            (plan, at) => footerBounds = new RectangleF(at.X, at.Y, plan.Size.Width, plan.Size.Height));
        Host = new CrystalLayoutHost(new LayoutParticipant(Suggest, Arrange));
        Host.ContextFallbackProvider = (target, position) => target is CrystalTextEditor editor
            ? CrystalContextMenu.Text(editor, position, editor.Font) : null;
        Host.Bind(toolbar.Host);
        Host.Bind(list);
        Host.Bind(footer, DrawFooter);
        Switch(0);
    }

    public CrystalLayoutHost Host { get; }
    event Action? ICrystalInvalidation.LayoutChanged { add { } remove { } }
    public event Action? RedrawRequested;
    public void ShowStatus(string message) { status = message; RedrawRequested?.Invoke(); }
    public void AfterIdle()
    {
        bool visible = activeEditors.Any(editor => editor.CaretVisible);
        if (caretVisible == visible) return;
        caretVisible = visible;
        RedrawRequested?.Invoke();
    }

    private IEnumerable<LayoutProposition> Suggest(LayoutParticipant owner, (float Width, float Height) size,
        LayoutOrientation orientation)
    {
        var slots = new List<LayoutSlot>();
        float top = 0;
        if (toolbar.Layout.Suggest(size, LayoutOrientation.Horizontal).FirstOrDefault() is { } tools)
        {
            slots.Add(new(tools, (0, 0)));
            top = tools.Size.Height;
        }
        float foot = Math.Min(60, size.Height - top);
        if (size.Height - top > foot)
            slots.Add(new(list.Layout.Suggest((size.Width, size.Height - top - foot)).First(), (0, top)));
        slots.Add(new(footer.Suggest((size.Width, foot)).First(), (0, size.Height - foot)));
        yield return new(owner, size, "List lab", orientation, slots);
    }

    private void Arrange(LayoutProposition plan, (float X, float Y) at)
    {
        if (!plan.Children.Any(slot => ReferenceEquals(slot.Proposition.Participant, list.Layout)))
            list.Bounds = RectangleF.Empty;
        foreach (var slot in plan.Children)
            new LayoutPlacement(slot.Proposition, (at.X + slot.Offset.X, at.Y + slot.Offset.Y)).Arrange();
    }

    private ILayoutParticipant Extent(float size) =>
        horizontal ? LayoutFulfillment.FixedWidth(size) : LayoutFulfillment.FixedHeight(size);

    private void Switch(int index)
    {
        source.Clear();
        DisposeAll(borrowed);
        activeEditors.Clear();
        inventory.Clear();
        chosen.ClearSelection();
        acquisitions = releases = generations = nextTest = 0;
        scene = index;
        list.Selection = index == 3 ? chosen : null;
        list.Strategy = new CountingStrategy(horizontal ? LayoutOrientation.Horizontal : LayoutOrientation.Vertical,
            () => generations++);
        list.ScrollTo(0);
        switch (index)
        {
            case 1:
                source.ReplaceAll(Enumerable.Range(1, 5000).Select(n => CrystalListItem.Create(
                    Extent(horizontal ? 135 + n % 43 : 26 + n % 27),
                    () => { acquisitions++; return new CrystalText($"Logical item {n:N0}", renderer); },
                    text => new(text.Layout, text.Draw), text => { releases++; text.Dispose(); })));
                break;
            case 2:
                source.ReplaceAll(Enumerable.Range(1, 24).Select(StatefulEditor));
                break;
            case 3:
                testHeading = TextItem("Runnable tests", Extent(horizontal ? 230 : 38));
                informationHeading = TextItem("Informational tests", Extent(horizontal ? 230 : 38));
                for (int i = 0; i < 50; i++) AddTest();
                PublishInventory();
                break;
            default:
                source.ReplaceAll(BorrowedItems());
                break;
        }
        if (index == 4) custom = true;
        ApplyStyle();
        ShowStatus(index switch
        {
            1 => "Scroll a collection of 5,000 items and watch acquisitions, releases and arrangement generations.",
            2 => "Edit and select text, then scroll the editor fully away and back. Press Tab to focus it again.",
            3 => "Click a circle to toggle choice. Choose current and Clear chosen update the policy. Arrows move current only.",
            _ => "Resize or rotate to explore aspect ratios, independent negotiation and the outlined fallbacks."
        });
    }

    private IEnumerable<ICrystalListItem> BorrowedItems()
    {
        yield return TextItem("CrystalList · mixed borrowed presentations", Extent(horizontal ? 340 : 40));
        using var surface = SKSurface.Create(new SKImageInfo(240, 54));
        surface.Canvas.Clear(new SKColor(42, 117, 135));
        using var paint = new SKPaint { Color = new SKColor(189, 246, 218), IsAntialias = true };
        for (int x = 20; x < 240; x += 40) surface.Canvas.DrawCircle(x, 27, 11, paint);
        var image = new CrystalImage(surface.Snapshot(), ownsImage: true);
        borrowed.Add(image);
        yield return CrystalListItem.Borrow(LayoutFulfillment.AspectRatio(4.5f), image);
        var nested = new CrystalToolBar();
        borrowed.Add(nested);
        Button(nested, "Inspect", () => ShowStatus("Embedded button activated"), borrowed);
        Button(nested, "Clear message", () => ShowStatus(""), borrowed);
        yield return CrystalListItem.Borrow(Extent(horizontal ? 230 : 45), nested.Host);
        var editor = NewEditor();
        editor.Text = "Borrowed editor\nSelect and edit this text.\nThe list borrows this editor.";
        borrowed.Add(editor);
        activeEditors.Add(editor);
        yield return CrystalListItem.Borrow(Extent(horizontal ? 250 : 120), editor);
        yield return TextItem("Adaptive declaration", new LayoutOfferParticipant((owner, offer, _) =>
        {
            float cross = (horizontal ? offer.Height : offer.Width) ?? 0;
            return [new(owner, horizontal ? (Math.Min(cross, 180), cross) : (cross, cross > 340 ? 38 : 68), "Adaptive")];
        }));
        yield return TextItem("Logical fallback", LayoutFulfillment.FixedSize((5000, 5000)));
        yield return CrystalListItem.Borrow(Extent(horizontal ? 120 : 36),
            new CrystalPresentation(LayoutFulfillment.FixedSize((5000, 5000))));
        for (int i = 0; i < 12; i++)
            yield return TextItem($"Additional item {i + 1}", Extent(horizontal ? 155 : 32));
    }

    private CrystalListItem StatefulEditor(int number)
    {
        string text = $"Editor {number}\n" + string.Join("\n", Enumerable.Range(1, 16).Select(n => $"Line {n} · scroll here, then continue at the edge."));
        JsonObject? state = null;
        return CrystalListItem.Create(Extent(horizontal ? 360 : 150), () =>
        {
            var editor = NewEditor();
            try
            {
                editor.Text = text;
                if (state is not null) editor.RestoreState(state);
                activeEditors.Add(editor);
                acquisitions++;
                return editor;
            }
            catch { editor.Dispose(); throw; }
        }, CrystalPresentation.ForEditor, editor =>
        {
            try { text = editor.Text; state = editor.CaptureState(); }
            finally { activeEditors.Remove(editor); releases++; editor.Dispose(); }
        });
    }

    private CrystalTextEditor NewEditor()
    {
        var editor = new CrystalTextEditor(RectangleF.Empty, renderer)
        {
            Options = new() { MultiLine = true },
            WriteClipboardText = services.WriteClipboard
        };
        editor.ClipboardTextAvailable = () => CrystalContextMenu.HasPlainText(services.DiscoverClipboardFormats());
        if (services.ReadClipboard is { } read)
            editor.RequestClipboardText = () =>
            {
                if (pasting) return;
                pasting = true;
                var before = Snapshot();
                try
                {
                    if (read() is { } text && !disposed && activeEditors.Contains(editor) &&
                        editor.IsFocused && before == Snapshot()) editor.Paste(text);
                }
                finally { pasting = false; }
                (long, string, int, int, int) Snapshot() =>
                    (editor.FocusVersion, editor.Text, editor.Caret, editor.SelectionStart, editor.SelectionLength);
            };
        return editor;
    }

    private CrystalListItem TextItem(string label, ILayoutParticipant layout) => CrystalListItem.Create(layout,
        () => new CrystalText(label, renderer), text => new(text.Layout, text.Draw), text => text.Dispose());

    private sealed class TestItem
    {
        public int Id { get; }
        public bool CanChoose => Id % 7 != 0;
        public string Result { get; set; } = "Pending";
        public CrystalListSelectableItem Item { get; }

        public TestItem(int id, ILayoutParticipant layout, ListPanel panel)
        {
            Id = id;
            Item = CrystalListItem.CreateSelectable(layout, () => CanChoose,
                () => CanChoose ? panel.ChoiceButton(Item!) : null,
                button => panel.TestPresentation(this, button),
                button => button?.Dispose());
        }
    }

    private CrystalButton ChoiceButton(ICrystalListSelectable item)
    {
        var button = new CrystalButton { Cursor = new StandardCrystalCursor(CrystalCursor.Hand) };
        button.Activated += _ => list.ToggleChoose(item);
        button.DrawFrame = (canvas, control) =>
        {
            var bounds = control.Bounds;
            float x = bounds.Left + bounds.Width / 2, y = bounds.Top + bounds.Height / 2;
            using var paint = new SKPaint { IsAntialias = true, StrokeWidth = 1.5f, Style = SKPaintStyle.Stroke };
            paint.Color = control.IsPressed ? SKColors.LightSeaGreen :
                control.IsHovered ? SKColors.Aquamarine : SKColors.LightSteelBlue;
            canvas.DrawCircle(x, y, 6, paint);
            if (chosen.IsChosen(item))
            {
                paint.Style = SKPaintStyle.Fill;
                canvas.DrawCircle(x, y, 3.5f, paint);
            }
            if (control.IsFocused)
            {
                paint.Style = SKPaintStyle.Stroke;
                paint.Color = control.FocusBorder;
                canvas.DrawRoundRect(SKRect.Create(bounds.X + 1, bounds.Y + 1, bounds.Width - 2, bounds.Height - 2),
                    5, 5, paint);
            }
        };
        return button;
    }

    private CrystalPresentation TestPresentation(TestItem test, CrystalButton? button)
    {
        RectangleF bounds = default;
        var layout = new LayoutParticipant((owner, size, _) => [new(owner, size, "Test status")],
            (plan, at) =>
            {
                bounds = new RectangleF(at.X, at.Y, plan.Size.Width, plan.Size.Height);
                if (button is not null)
                    button.Bounds = new RectangleF(at.X + 5, at.Y + 3, 24, 26);
            });
        return new(layout, canvas =>
        {
            button?.OnDraw(canvas);
            DrawText(canvas, $"Test {test.Id:D3}    {test.Result}" + (test.CanChoose ? "" : "    informational"),
                bounds.X + 36, bounds.Y + 21);
        }, button, button);
    }

    private CrystalContextRequest TestContext(TestItem test, PointF anchor)
    {
        bool Current() => !disposed && scene == 3 && source.Items.Contains(test.Item);
        bool wasChosen = chosen.IsChosen(test.Item);
        return CrystalContextMenu.Create(anchor, $"Test {test.Id:D3}",
        [
            new(wasChosen ? "Unchoose test" : "Choose test",
                () => { if (wasChosen) chosen.UnChoose(test.Item); else chosen.Choose(test.Item); },
                () => Current() && test.CanChoose && chosen.IsChosen(test.Item) == wasChosen),
            new("Copy test identifier", () => services.WriteClipboard?.Invoke($"Test {test.Id:D3}"),
                () => Current() && services.WriteClipboard is not null)
        ], contextFont) with { IsCurrent = Current };
    }

    private void AddTest()
    {
        int id = ++nextTest;
        inventory.Add(new TestItem(id, Extent(horizontal ? 230 : 32), this));
    }

    private TestItem? CurrentTest() => inventory.Find(test => ReferenceEquals(test.Item, list.CurrentItem));

    private void RemoveTest()
    {
        if (scene != 3 || CurrentTest() is not { } test) return;
        inventory.Remove(test);
        chosen.UnChoose(test.Item);
        PublishInventory();
    }

    private void PublishInventory()
    {
        var rows = new List<ICrystalListItem> { testHeading! };
        rows.AddRange(inventory.Where(test => test.CanChoose && (!filtered || test.Id % 2 == 0)).Select(test => test.Item));
        if (!filtered)
        {
            rows.Add(informationHeading!);
            rows.AddRange(inventory.Where(test => !test.CanChoose).Select(test => test.Item));
        }
        source.ReplaceAll(rows);
    }

    private void RunChosen()
    {
        if (scene != 3) return;
        foreach (var test in inventory.Where(test => chosen.IsChosen(test.Item)))
            test.Result = test.Id % 5 == 0 ? "Failed" : "Passed";
        ShowStatus($"Simulated execution for {chosen.Selections.Count()} chosen tests.");
    }

    private void ApplyStyle()
    {
        list.Style = custom ? CustomStyle : CrystalListStyle.Default;
        list.Cursor = custom ? new StandardCrystalCursor(CrystalCursor.Crosshair) : null;
        list.ScrollBarCursor = custom ? new StandardCrystalCursor(CrystalCursor.Hand) : null;
        list.ScrollBarStyle = custom ? CrystalScrollBarStyle.Default with
        {
            Draw = (canvas, visual) =>
            {
                using var paint = new SKPaint { Color = new SKColor(41, 60, 74) };
                canvas.DrawRect(visual.Track, paint);
                paint.Color = visual.IsDragging ? new SKColor(188, 245, 218) : new SKColor(76, 173, 175);
                canvas.DrawRoundRect(visual.Thumb, 5, 5, paint);
            }
        } : CrystalScrollBarStyle.Default;
        list.DrawItemOverlay = custom ? (canvas, item) =>
        {
            using var paint = new SKPaint { Color = new SKColor(105, 216, 196), IsAntialias = true };
            if (item.IsChosen) canvas.DrawCircle(item.Allocation.Left + 5, item.Allocation.MidY, 4, paint);
            if (item.IsCurrent) canvas.DrawRect(SKRect.Create(item.Allocation.Left, item.Allocation.Bottom - 2,
                item.Allocation.Width, 2), paint);
        } : null;
        list.DrawUnfulfilled = custom ? (canvas, item) =>
            DrawText(canvas, item.PresentationUnfulfilled ? "Presentation cannot fit" : "Logical offer unfulfilled",
                item.Allocation.Left + 6, item.Allocation.Top + 17) : null;
    }

    private void DrawFooter(SKCanvas canvas)
    {
        DrawText(canvas, $"Items {source.Items.Count:N0}   Realized {list.RealizedCount}   Acquired {acquisitions:N0}   Released {releases:N0}   Arrangements {generations}   Offset {list.ScrollOffset:N0}",
            footerBounds.Left + 6, footerBounds.Top + 18);
        DrawText(canvas, CurrentTest() is { } test
            ? $"Current test {test.Id:D3} · {test.Result}   |   Chosen {chosen.Selections.Count()}   |   Filter {(filtered ? "on" : "off")}"
            : status, footerBounds.Left + 6, footerBounds.Top + 40);
    }

    private void DrawText(SKCanvas canvas, string text, float x, float y)
    {
        using var font = new SKFont(renderer.GetTypeface(renderer.FontFamily), 15);
        using var paint = new SKPaint { IsAntialias = true, Color = new SKColor(169, 203, 212) };
        canvas.DrawText(text, x, y, font, paint);
    }

    private void Button(CrystalToolBar bar, string title, Action action, List<IDisposable> resources)
    {
        var label = new CrystalText(title, renderer);
        var button = new CrystalButton(label) { PermittedPresentations = ButtonPresentation.Text };
        button.Activated += _ => action();
        bar.Add(button, useSharedStyle: true);
        resources.Add(label);
        resources.Add(button);
    }

    private static void DisposeAll(List<IDisposable> resources)
    {
        for (int i = resources.Count - 1; i >= 0; i--) resources[i].Dispose();
        resources.Clear();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Host.Dispose();
        list.Dispose();
        DisposeAll(borrowed);
        toolbar.Dispose();
        DisposeAll(shell);
        contextFont.Dispose();
    }

    private sealed class CountingStrategy(LayoutOrientation orientation, Action count) : ICollectionLayoutStrategy
    {
        private readonly LinearCollectionLayout inner = new(orientation, spacing: 6, unfulfilledExtent: 25);
        public LayoutOrientation Orientation => orientation;
        public ICollectionArrangement Arrange(IReadOnlyList<LayoutChild> children, float crossExtent)
        {
            count();
            return inner.Arrange(children, crossExtent);
        }
    }
}
