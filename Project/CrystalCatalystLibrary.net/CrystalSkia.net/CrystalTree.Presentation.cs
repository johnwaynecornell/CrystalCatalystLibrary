using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using SkiaSharp;

namespace CrystalSkia.net;

public enum CrystalTreeConnectorKind { AncestorContinuation, Incoming, Elbow, Outgoing }

/// <summary>One logical connector segment in tree-local coordinates. Allocation and
/// viewport are provided for specialized geometry; the canvas is already clipped.</summary>
public readonly record struct CrystalTreeConnector<T>(CrystalTreeOccurrence<T> Row, CrystalTreeNode<T> Branch,
    CrystalTreeConnectorKind Kind, SKPoint Start, SKPoint End, SKRect Allocation, SKRect Viewport);

public readonly record struct CrystalTreeDisclosure<T>(CrystalTreeOccurrence<T> Row, SKRect Bounds,
    bool IsHovered, bool IsCurrent, bool IsChosen, bool IsFocused);

public sealed partial class CrystalTree<T>
{
    private bool showConnectors = true;
    private SKColor connectorColor = new(99, 126, 146), disclosureColor = new(173, 208, 224);
    private Action<SKCanvas, CrystalTreeConnector<T>>? drawConnector;
    private Action<SKCanvas, CrystalTreeDisclosure<T>>? drawDisclosure;

    public float Indent
    {
        get => indent;
        set
        {
            Check();
            if (!float.IsFinite(value) || value <= 0) throw new ArgumentOutOfRangeException(nameof(value));
            if (indent == value) return;
            indent = value;
            foreach (var row in rows.Values) row.InvalidateGeometry();
            list.InvalidateArrangement();
        }
    }
    public bool ShowConnectors { get => showConnectors; set { showConnectors = value; InvalidateVisual(); } }
    public SKColor ConnectorColor { get => connectorColor; set { connectorColor = value; InvalidateVisual(); } }
    public SKColor DisclosureColor { get => disclosureColor; set { disclosureColor = value; InvalidateVisual(); } }
    public Action<SKCanvas, CrystalTreeConnector<T>>? DrawConnector
    {
        get => drawConnector;
        set { drawConnector = value; InvalidateVisual(); }
    }
    public Action<SKCanvas, CrystalTreeDisclosure<T>>? DrawDisclosure
    {
        get => drawDisclosure;
        set { drawDisclosure = value; InvalidateVisual(); }
    }
    public Action<SKCanvas, SKRect>? DrawFrame { get => list.DrawFrame; set => list.DrawFrame = value; }
    /// <summary>Replace the standard row hover background; null restores the default.</summary>
    public Action<SKCanvas, CrystalTreeOccurrence<T>, CrystalListItemVisual>? DrawItemBackground
    {
        get;
        set
        {
            field = value;
            list.DrawItemBackground = value is null ? null :
                (canvas, visual) => value(canvas, ((Row)visual.Item).Occurrence, visual);
        }
    }
    /// <summary>Replace the standard current/choice overlay; null restores the default.</summary>
    public Action<SKCanvas, CrystalTreeOccurrence<T>, CrystalListItemVisual>? DrawItemOverlay
    {
        get;
        set
        {
            field = value;
            list.DrawItemOverlay = value is null ? null :
                (canvas, visual) => value(canvas, ((Row)visual.Item).Occurrence, visual);
        }
    }

    private float Indentation(int depth, float width) => (float)Math.Min(width, ((double)depth + 1) * indent);
    private float Column(int depth, SKRect row) =>
        row.Left + (float)Math.Min(row.Width, ((double)depth + .5) * indent);

    private SKRect DisclosureBounds(Row row, SKRect bounds)
    {
        float left = bounds.Left + Indentation(row.Depth - 1, bounds.Width);
        float right = bounds.Left + Indentation(row.Depth, bounds.Width);
        return new(left, bounds.Top, right, bounds.Bottom);
    }

    private static SKRect Rect(RectangleF r) => SKRect.Create(r.X, r.Y, r.Width, r.Height);

    /// <summary>Read connector geometry without acquiring any presentation. Rows need
    /// only a committed logical arrangement, including those outside the viewport.</summary>
    public IEnumerable<CrystalTreeConnector<T>> GetConnectors(CrystalTreeNode<T> node)
    {
        if (!rows.TryGetValue(node, out var row) || !row.Projected) return [];
        return Connectors(row, Rect(list.ItemBounds(row))).ToArray();
    }

    private IEnumerable<CrystalTreeConnector<T>> Connectors(Row row, SKRect allocation)
    {
        if (allocation.Width <= 0 || allocation.Height <= 0) yield break;
        var occurrence = row.Occurrence;
        var viewport = Rect(list.Viewport);
        float mid = allocation.MidY;
        // Ancestor continuation uses logical parent links, never realized ancestor rows.
        for (var ancestor = row.Parent; ancestor?.Parent is not null; ancestor = ancestor.Parent)
            if (ancestor.More)
            {
                float x = Column(ancestor.Depth - 1, allocation);
                yield return Segment(ancestor.Node, CrystalTreeConnectorKind.AncestorContinuation,
                    x, allocation.Top, x, allocation.Bottom);
            }
        float own = Column(row.Depth, allocation);
        if (row.Parent is { } parent)
        {
            float x = Column(parent.Depth, allocation);
            yield return Segment(parent.Node, CrystalTreeConnectorKind.Incoming, x, allocation.Top,
                x, row.More ? allocation.Bottom : mid);
            yield return Segment(parent.Node, CrystalTreeConnectorKind.Elbow, x, mid, own, mid);
        }
        if (row.Index + 1 < visible.Length && ReferenceEquals(visible[row.Index + 1].Parent, row))
            yield return Segment(row.Node, CrystalTreeConnectorKind.Outgoing, own, mid, own, allocation.Bottom);

        CrystalTreeConnector<T> Segment(CrystalTreeNode<T> branch, CrystalTreeConnectorKind kind,
            float x, float y, float x2, float y2) =>
            new(occurrence, branch, kind, new(x, y), new(x2, y2), allocation, viewport);
    }

    private void DrawStructure(SKCanvas canvas, CrystalListItemVisual visual)
    {
        if (visual.Item is not Row row || !row.Projected) return;
        if (ShowConnectors)
        {
            using var line = new SKPaint { Color = ConnectorColor, IsAntialias = true, StrokeWidth = 1, Style = SKPaintStyle.Stroke };
            foreach (var segment in Connectors(row, visual.Allocation))
            {
                if (DrawConnector is { } custom)
                {
                    int save = canvas.Save();
                    try { custom(canvas, segment); }
                    finally { canvas.RestoreToCount(save); }
                }
                else canvas.DrawLine(segment.Start, segment.End, line);
            }
        }
        if (!row.Branch) return;
        var rect = DisclosureBounds(row, visual.Allocation);
        if (rect.Width <= 0 || rect.Height <= 0) return;
        int state = canvas.Save();
        try
        {
            canvas.ClipRect(rect);
            if (DrawDisclosure is { } custom)
                custom(canvas, new(row.Occurrence, rect, visual.IsHovered, visual.IsCurrent, visual.IsChosen,
                    visual.IsFocused || (visual.IsCurrent && HasNavigationFocus)));
            else
            {
                float r = Math.Min(4.5f, Math.Min(rect.Width, rect.Height) / 3);
                float x = rect.MidX, y = rect.MidY;
                using var path = new SKPath();
                if (expanded.Contains(row.Node))
                {
                    path.MoveTo(x - r, y - r / 2); path.LineTo(x + r, y - r / 2); path.LineTo(x, y + r);
                }
                else
                {
                    path.MoveTo(x - r / 2, y - r); path.LineTo(x - r / 2, y + r); path.LineTo(x + r, y);
                }
                path.Close();
                using var paint = new SKPaint { Color = DisclosureColor, IsAntialias = true };
                canvas.DrawPath(path, paint);
            }
        }
        finally { canvas.RestoreToCount(state); }
    }

    private sealed class Row : ICrystalListSelectable, IDisposable
    {
        public CrystalTree<T> Tree { get; }
        public CrystalTreeNode<T> Node { get; }
        public Row? Parent;
        public int Depth, Index;
        public bool More, Branch, Projected;
        private readonly ICrystalListItem content;
        private readonly LayoutOfferParticipant layout;
        private LayoutOfferParticipant? acquiredLayout;
        private CrystalPresentation? acquired;
        private object? lease;
        public object? Lease => lease;
        public ILayoutParticipant Layout => layout;
        public bool CanChoose => Tree.CanChoose?.Invoke(Node) ?? (content as ICrystalListSelectable)?.CanChoose ?? true;
        public CrystalTreeOccurrence<T> Occurrence => new(Node, Depth, Branch, Branch && Tree.IsExpanded(Node));
        public event Action? LayoutChanged;

        public Row(CrystalTree<T> tree, CrystalTreeNode<T> node, ICrystalListItem content)
        {
            Tree = tree;
            Node = node;
            this.content = content ?? throw new ArgumentNullException(nameof(content));
            layout = new((owner, offer, orientation) => Suggest(owner, content.Layout, offer, orientation, true));
            content.LayoutChanged += OnLayoutChanged;
        }

        public void Update(int index, int depth, Row? parent, bool more, bool branch)
        {
            if (Depth != depth) { Depth = depth; InvalidateGeometry(); }
            Index = index; Parent = parent; More = more; Branch = branch; Projected = true;
        }

        public void InvalidateGeometry() { layout.Invalidate(); acquiredLayout?.Invalidate(); }
        private void OnLayoutChanged() { InvalidateGeometry(); LayoutChanged?.Invoke(); }

        // Tree rows own their gutter and use the entire available cross extent.
        // For a narrow row with no feasible content, keep a logical height and
        // disclosure rather than forcing child acquisition or drawing over the gutter.
        private IEnumerable<LayoutProposition> Suggest(ILayoutParticipant owner, ILayoutParticipant inner,
            LayoutOffer offer, LayoutOrientation orientation, bool logical)
        {
            if (offer.Width is not float width) yield break;
            float gutter = Tree.Indentation(Depth, width);
            var remaining = new LayoutOffer(Math.Max(0, width - gutter), offer.Height);
            IEnumerable<LayoutProposition> candidates = inner is ILayoutOfferParticipant partial
                ? partial.SuggestOffer(remaining, orientation)
                : offer.Height is float h ? inner.Suggest((remaining.Width!.Value, h), orientation) : [];
            bool found = false;
            foreach (var plan in candidates)
            {
                if (plan.Size.Width > remaining.Width || (offer.Height is float limit && plan.Size.Height > limit)) continue;
                if (plan.Size.Height <= 0) continue;
                found = true;
                yield return new(owner, (width, logical ? plan.Size.Height : offer.Height ?? plan.Size.Height),
                    "Tree row", orientation, [new(plan, (gutter, 0))]);
            }
            if (!found)
            {
                float height = Math.Min(24, offer.Height ?? 24);
                // The graphical wrapper fills the allocated row, even if its content cannot fit.
                yield return new(owner, (width, logical ? height : offer.Height ?? height), "Tree gutter", orientation);
            }
        }

        public CrystalPresentation Acquire()
        {
            var original = content.Acquire();
            try
            {
                RectangleF clip = RectangleF.Empty;
                acquiredLayout = new((owner, offer, orientation) => Suggest(owner, original.Layout, offer, orientation, false),
                    (plan, at) =>
                    {
                        if (plan.Children.Count == 0)
                        {
                            clip = RectangleF.Empty;
                            if (original.Target is { } target) target.Bounds = RectangleF.Empty;
                            return;
                        }
                        var child = plan.Children[0];
                        var origin = (at.X + child.Offset.X, at.Y + child.Offset.Y);
                        child.Proposition.Participant.Arrange(child.Proposition, origin);
                        clip = new(origin.Item1, origin.Item2, child.Proposition.Size.Width, child.Proposition.Size.Height);
                    });
                var wrapper = original with
                {
                    Layout = acquiredLayout,
                    Draw = original.Draw is { } draw ? canvas =>
                    {
                        if (clip.IsEmpty) return;
                        int save = canvas.Save();
                        try { canvas.ClipRect(Rect(clip)); draw(canvas); }
                        finally { canvas.RestoreToCount(save); }
                    } : null
                };
                acquired = original;
                lease = new object();
                return wrapper;
            }
            catch { acquiredLayout = null; content.Release(original); throw; }
        }

        public void Release(CrystalPresentation presentation)
        {
            if (!ReferenceEquals(presentation.Layout, acquiredLayout))
                throw new ArgumentException("Presentation does not belong to this row's current lease.", nameof(presentation));
            var original = acquired ?? throw new InvalidOperationException("No tree row lease.");
            lease = null;
            acquired = null;
            acquiredLayout = null;
            content.Release(original);
        }

        public void Dispose() => content.LayoutChanged -= OnLayoutChanged;
    }
}
