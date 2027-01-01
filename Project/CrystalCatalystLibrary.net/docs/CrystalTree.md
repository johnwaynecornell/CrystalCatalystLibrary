# CrystalTree — hierarchical navigation and logical realization

CrystalTree is a managed, Skia-facing composition over [CrystalList](CrystalList.md).
It owns the navigation and the logical row projection; the source owns the
ordered forest and semantic values, and the composer owns content construction
and action policy. See [Crystal Object Experience](../../../docs/CrystalObjectExperience.md).
There is no filesystem dependency, node-control base class, or mandatory
contextual presentation.

## Construct a hierarchy

```csharp
var source = new CrystalTreeSource<string>();
var root = source.AddRoot("Composition");
var highlights = source.AddChild(root, "Highlights");
var glow = source.AddChild(highlights, "Glow");

using var tree = new CrystalTree<string>(source, node =>
    CrystalListItem.Borrow(LayoutFulfillment.FixedHeight(26),
        new CrystalPresentation(LayoutFulfillment.FixedHeight(26),
            canvas => { /* custom content renderer */ })));
host.Bind(tree);
tree.SetExpanded(root, true);
tree.SetExpanded(highlights, true);
tree.NavigateTo(glow);
```

A more useful content example is below. The callback above is a *logical
descriptor factory*, not a graphical acquisition callback. It runs when a node
first enters the expanded projection. The descriptor is retained until that
occurrence permanently leaves the source or the tree is disposed. Its layout
must remain meaningful without acquisition.

### Identity and mutation

`CrystalTreeNode<T>` is a sealed occurrence handle containing an arbitrary
domain value. Handles use reference identity. Two handles containing the same
value can be independently expanded and selected. Domain objects need not
implement an interface. The same handle must not occur twice in one forest;
different trees may consume the same source and handles.

`CrystalTreeSource<T>` provides ordered roots and children, insertion, Move
(final sibling index), Remove (whole subtree), ReplaceChildren (null parent
means roots), SetPotential, and Batch. ReplaceChildren preserves retained
direct children's descendants, inserts new detached handles as leaves, and
rejects duplicates / attached nodes from a different parent before modifying
the hierarchy. Move preserves branch identity and rejects ancestry cycles.
Removal permanently forgets descendants; a removed handle can be inserted
again as a new leaf. Within a single Batch, continuity is determined by the
final membership and identity. Batch coalesces notifications; it is not a
transaction and does not undo mutations on failure.

A custom source for an existing model can use the same occurrence handles
while keeping the relationships in its own index:

```csharp
sealed class ModelSource<T> : ICrystalTreeSource<T>
{
    public IReadOnlyList<CrystalTreeNode<T>> Roots { get; private set; } = [];
    private readonly Dictionary<CrystalTreeNode<T>,
        (CrystalTreeNode<T>? Parent, IReadOnlyList<CrystalTreeNode<T>> Children, bool Potential)> index = new();
    public bool Contains(CrystalTreeNode<T> n) => index.ContainsKey(n);
    public CrystalTreeNode<T>? GetParent(CrystalTreeNode<T> n) => index[n].Parent;
    public IReadOnlyList<CrystalTreeNode<T>> GetChildren(CrystalTreeNode<T> n) => index[n].Children;
    public bool CanExpand(CrystalTreeNode<T> n) =>
        index[n].Potential || index[n].Children.Count != 0;
    public event Action? HierarchyChanged;
    // Model owner constructs stable handles and maintains this index and Roots.
    // After publishing a coherent mutation on the UI thread:
    public void Publish() => HierarchyChanged?.Invoke();
}
```

Contains and GetParent must be available without recursively discovering
children, even for known nodes in collapsed branches. CanExpand must be cheap
and must not discover children. The projection asks GetChildren only for
expanded branches. A reachable inconsistency (duplicate, incorrect parent,
cycle) throws before publishing a new projection. Unknown, collapsed custom
subtrees are not audited eagerly. The built-in source enforces these rules on
mutation. Projection, removal and known-parent traversal are iterative.

## Navigation versus choice

```csharp
using var left = new CrystalTree<MyObject>(model, MakeLeftRow);
using var right = new CrystalTree<MyObject>(model, MakeRightRow);
left.SetExpanded(firstRoot, true);
right.SetExpanded(firstRoot, false);
left.RevealPath(knownDescendant); // opens known ancestors, scrolls if arranged
left.NavigateTo(knownDescendant); // current only, not choice or activation
left.ToggleChoose(knownDescendant);
```

Each tree has an independent expansion set and current item, and by default a
single-choice CrystalListSelection. Replace Selection with an independent
multiple-choice policy or null to decline selection. The policy receives
stable list-row adapters; ChosenNodes projects the policy's choices back to
occurrences. A composer can use CanChoose or a selectable content descriptor
to control eligibility. Do not share a row selection policy between trees
unless its handling of their distinct adapter identities is deliberate.

SetExpanded, ToggleExpanded, Reveal, NavigateTo, NavigateParent and NavigateChild
are programmatic operations. CurrentItem accepts null or a projected occurrence.
RevealPath follows the source's known ancestor links rather than searching
arbitrary children. It opens the known ancestors coherently and offers discovery
for newly expanded branches. If rebuilding throws, SetExpanded and RevealPath
restore the expansion preferences changed by the operation; existing expansion
preferences are not discarded. Malformed visible hierarchies are rejected before
publication. This is not a transaction over external callbacks or source mutations.
Reveal reports whether the row can be revealed in
the current arrangement; a known projection can be navigated before layout.
Collapse moves a hidden current to a surviving visible ancestor, retaining
chosen descendants and their expansion preferences. Permanent removal forgets
expansion, choice and descriptor subscriptions. CurrentItemChanged reports
the settled change rather than an intermediate null. ProjectionChanged reports
a rebuilt projection; ExpansionChanged reports explicit expansion changes.
Activated is independent of all these operations.

With navigation focus, arrows move current / open or close branches, Home/End
move to the ends, Page Up/Down scroll the viewport, Space toggles choice,
Enter activates and Menu/Shift+F10 use contextual routing. An expander click
only toggles expansion (not selection, current or activation). Plain row
clicks follow CrystalList choice behavior. Interactive content receives pointer
and keyboard authority first; a composer can define activation in that
content. There is no timed double-click detector or global Expand All.

## Deferred discovery

```csharp
var archive = source.AddRoot("Archive", potential: true);
tree.ExpansionRequested += node =>
{
    if (node != archive || source.GetChildren(node).Count != 0) return;
    // Alternatively start application-owned asynchronous work here.
    source.Batch(() =>
    {
        source.AddChild(node, "Study 01");
        source.AddChild(node, "Study 02");
        source.SetPotential(node, false);
    });
};
```

Potential denotes a node that may have children even when its child list is
empty. ExpansionRequested follows committed expansion. The application owns
discovery, deduplication, cancellation, retry, failure and pending presentations.
For an asynchronous result, marshal back to the UI thread and check membership
and any application generation token before publishing. Publishing children
does not expand a collapsed parent or reinsert a removed one. More than one tree
may request discovery; owners coordinate shared discovery as needed.

## Content and resource ownership

Use a logical partial-offer layout, such as FixedHeight or a
LayoutOfferParticipant, independently of the acquired presentation. The tree
reserves an indentation gutter, negotiates content with the remaining width
and fills the row's cross extent. If no content fits, a gutter-only row retains
a fallback height of 24 pixels (bounded by the offer). The tree's rows are
vertical, contiguous, with no per-item outer margins; use content layout for
padding or alignments. A narrow allocation clips decoration and content, and
zero-size content is not registered for interaction.

Borrowed content: each simultaneously visible occurrence needs its own
presentation/target; do not borrow the same interactive control into two trees
at once.

```csharp
var item = CrystalListItem.Borrow(LayoutFulfillment.FixedHeight(30), editor);
```

An independently acquired editor (or a compound layout host) is more natural
for a virtualized row:

```csharp
ICrystalListItem MakeRow(CrystalTreeNode<string> node) =>
    CrystalListItem.Create(LayoutFulfillment.FixedHeight(32),
        () => new CrystalTextEditor(RectangleF.Empty, renderer) { Text = node.Value },
        CrystalPresentation.ForEditor,
        editor => editor.Dispose());
```

The example displays a value, not a bidirectional semantic editor; a real
composer connects validated writes to its domain model. Tree wraps the original
presentation layout to offset its content, retaining the actual interaction
target (including nested hosts) and invalidation / wheel contracts. CrystalList
withdraws interaction, focus, capture and invalidation subscriptions before
calling Release. The wrapper releases the original descriptor. Descriptor
LayoutChanged invalidates negotiation. Disposing a tree releases presentations,
unsubscribes from the source and forgets its logical adapters; source and borrowed
content remain caller-owned.

To hide a tree (for example in a future splitter-hosted file picker), exclude
its layout from the host and call WithdrawPresentation. This releases all
viewport leases without forgetting expansion, current, choice or scroll
preference. Hierarchy changes continue to update the logical projection while
hidden. On resumption, the saved numerical main and cross scroll offsets are clamped to the new
content extents; they are not occurrence-based scroll anchors. An optional `MinimumCrossExtent` enables independent horizontal scrolling (Shift+Left/Right for tree navigation focus, horizontal wheel or scrollbar). The composer supplies the measured extent including the gutter. Repeated withdrawal
does not overwrite that preference. The composer owns splitter proportion.
A host merely omitting a borrowed control does not dispose that control.

## Connector geometry and decoration

The standard tree draws a disclosure triangle for branches, a reserved gutter
for leaves, and unobtrusive straight connectors. Style and the standard list
background/overlay delegates control current, chosen, hover and focus appearance.
Indent, ConnectorColor, DisclosureColor and ShowConnectors configure structural
appearance. DrawDisclosure replaces triangle drawing; the full gutter rectangle
remains the hit area. No additional glyph realization is required.

```csharp
tree.DrawConnector = (canvas, segment) =>
{
    using var dashed = SKPathEffect.CreateDash([3, 3], 0);
    using var paint = new SKPaint
    {
        Color = SKColors.Plum, IsAntialias = true, StrokeWidth = 1.5f,
        Style = SKPaintStyle.Stroke, PathEffect = dashed
    };
    canvas.DrawLine(segment.Start, segment.End, paint);
};
tree.ShowConnectors = true; // false omits even custom connector drawing
```

Each segment carries the visible row occurrence (including depth and expansion),
the branch handle whose continuation is drawn, kind, endpoints, full row
allocation and viewport. Incoming, elbow, outgoing and ancestor-continuation
segments share a fixed depth column across contiguous variable-height rows.
Roots are independent (no synthetic root connector). Source-derived parent
links allow continuation when ancestors are offscreen; no ancestor leases
are acquired. GetConnectors returns these same geometry records from a committed
logical allocation without drawing or requiring realization, including for
offscreen projected rows. Cells are in tree-local coordinates, not target-local
or window coordinates. The callback canvas already uses tree-local coordinates
and is clipped to the viewport and row. Each connector callback and disclosure
callback is isolated by Save/Restore; do not restore the enclosing save or
retain the canvas. Use borrowed resources synchronously and dispose owned
paints/paths/glyphs yourself. Specialized curves should meet the segment
endpoints to maintain continuity across clipped rows. Callback replacement or
color changes repaint; a changed gutter triggers layout. If a callback closes
over externally modified appearance, call InvalidateVisual.

## Contextual specialization

```csharp
tree.ContextProvider = (node, position) =>
{
    var bounds = tree.RowBounds(node);
    return new(CrystalContextMenu.Create(
        position ?? new PointF(bounds.Left, bounds.Bottom),
        node.Value, [
            new("Toggle branch", () => tree.ToggleExpanded(node),
                () => source.Contains(node) && source.CanExpand(node))
        ], borrowedFont));
};
```

Embedded content gets its contextual route first, including its opted-in
inherited fallback; a fulfilled or explicitly declined route stops the gesture.
An unfulfilled route offers the invoking logical node (pointer hit or keyboard
current), not its selection. A node provider may fulfill, explicitly Decline,
or return default to delegate to the containing fallback, where the target is
the tree (NodeAt / CurrentItem provide identity). No provider is required.
Invocation does not choose or activate the node. Node context requests are
anchored tree-locally and guarded by occurrence membership, projection,
realization lease, row geometry and provider identity. A collapse, removal,
viewport release or movement invalidates a pending/open request. The existing
contextual host checks the route before drawing or dispatching input. The
composer revalidates mutable command conditions at execution as in
[contextual actions](CrystalContextualActions.md).

## Complexity and verification

A structural update traverses the expanded projection, plus membership checks
for previously visited rows to forget removed identities. It does not walk
collapsed subtrees. Existing descriptors are preserved by occurrence identity;
the list retains unchanged viewport leases. The row negotiation is linear in
projected rows, drawing is limited to the viewport, and connector traversal
uses visible rows' ancestors. Very deep trees may clip all node content,
but traversal is not recursive. Large expanded projections still cost logical
memory and layout; avoiding speculative spatial or incremental indexing is
intentional. The tests include 5,000 children, a 12,000-deep chain, shared
source views, asynchronous-style publication, selection/withdrawal, context,
custom connectors and keyboard behavior.

All source notifications, navigation, layout, acquisition and interaction
belong to the owning UI thread. Source mutation callbacks must publish coherent
changes. Avoid source mutations inside layout and drawing callbacks; the tree
coalesces reentrant source notifications while rebuilding but detects repeated
invalidation rather than running indefinitely.

See [Showcase](../CrystalUIShowcase/README.md) for native Wayland/Windows smoke.
The headless screenshot and tests are not a claim of native interactive testing.
The future file picker can supply its own filesystem model, split contents and
directory views, and Open/Save selection policy without adding those semantics
to CrystalTree.

### Headless specimen

![Shared composition, independent solid and dashed connector treatments](images/CrystalTreeShowcase.png)

![Deferred archive discovery — only the visible rows are realized](images/CrystalTreeDiscovery.png)

The capture after archive discovery shows 310 projected rows in tree A and
7 in tree B, with just 27 live presentation leases across both views.

Two local Debug timings (Linux, .NET 10, 200 × 100 viewport) expanded a
5,000-child branch in about 218–222 ms, including adapter creation and layout.
The final projection had 5,002 rows and only 5 realized rows at a time; across
expansion, subsequent scrolling, mutation, hiding and resuming, just 16
acquisitions occurred and all were released. This is an example measurement,
not a performance guarantee. The 12,000-level known-parent path also projects
and withdraws without recursive hierarchy traversal.
