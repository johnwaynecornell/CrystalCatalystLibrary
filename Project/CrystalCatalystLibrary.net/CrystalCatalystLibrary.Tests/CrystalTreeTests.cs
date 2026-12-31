using System.Diagnostics;
using System.Drawing;
using CrystalCatalystLibrary.net;
using CrystalLayout;
using CrystalSkia.net;
using CrystalUIShowcase;
using SkiaSharp;
using Xunit;

namespace CrystalCatalystLibrary.Tests;

public sealed class CrystalTreeTests
{
    private static CrystalListStyle Bare => new() { Padding = SizeF.Empty };
    private static CrystalListItem Item(float height = 20) =>
        CrystalListItem.Borrow(LayoutFulfillment.FixedHeight(height),
            new CrystalPresentation(LayoutFulfillment.FixedHeight(height)));

    private static CrystalTree<T> Tree<T>(ICrystalTreeSource<T> source, Func<CrystalTreeNode<T>, ICrystalListItem>? factory = null) =>
        new(source, factory ?? (_ => Item())) { Style = Bare };
    private static void Arrange<T>(CrystalTree<T> tree, float w = 200, float h = 100) =>
        tree.Bounds = new(0, 0, w, h);

    [Fact]
    public void SharedForestIndependentOccurrencesExpansionAndChoice()
    {
        var source = new CrystalTreeSource<string>();
        var root = source.AddRoot("Composition");
        var a = source.AddChild(root, "Same");
        var b = source.AddChild(root, "Same");
        var c = source.AddChild(a, "Nested");
        using var left = Tree(source);
        using var right = Tree(source);
        Arrange(left); Arrange(right);
        left.SetExpanded(root, true);
        left.SetExpanded(a, true);
        Assert.Equal(new[] { root, a, c, b }, left.ProjectedOccurrences.Select(r => r.Node));
        Assert.Equal(new[] { 0, 1, 2, 1 }, left.ProjectedOccurrences.Select(r => r.Depth));
        Assert.Same(root, Assert.Single(right.ProjectedOccurrences).Node);
        left.NavigateTo(c);
        left.ToggleChoose(c);
        int changes = 0;
        left.CurrentItemChanged += () => changes++;
        left.SetExpanded(root, false);
        Assert.Same(root, left.CurrentItem);
        Assert.Equal(1, changes);
        Assert.Same(c, Assert.Single(left.ChosenNodes));
        Assert.True(left.IsExpanded(a));
        left.SetExpanded(root, true);
        Assert.Contains(left.ProjectedOccurrences, r => r.Node == c);
        source.Remove(a);
        Assert.Empty(left.ChosenNodes);
        Assert.False(left.IsExpanded(a));
        Assert.Empty(right.ChosenNodes);
        Assert.Contains(left.ProjectedOccurrences, r => r.Node == b);
        var movable = source.AddChild(root, "Move me");
        left.NavigateTo(movable);
        source.Move(movable, b, 0);
        Assert.Same(b, left.CurrentItem);
        Assert.DoesNotContain(left.ProjectedOccurrences, r => r.Node == movable);
    }

    [Fact]
    public void MutationIsOrderedAndBatchNotifiesOnceAndRejectsCycles()
    {
        var source = new CrystalTreeSource<int>();
        int notifications = 0;
        source.HierarchyChanged += () => notifications++;
        var a = source.AddRoot(1);
        var b = source.AddRoot(2);
        var child = source.AddChild(a, 3);
        var nested = source.AddChild(child, 4);
        Assert.Throws<ArgumentException>(() => source.Move(a, nested, 0));
        Assert.Throws<ArgumentException>(() => source.ReplaceChildren(a, [child, child]));
        Assert.Throws<ArgumentException>(() => source.ReplaceChildren(a, [b]));
        int before = notifications;
        var fresh = new CrystalTreeNode<int>(5);
        source.Batch(() =>
        {
            source.Move(child, b, 0);
            source.ReplaceChildren(null, [b, fresh, a]);
            source.SetPotential(fresh, true);
        });
        Assert.Equal(before + 1, notifications);
        Assert.Equal(new[] { b, fresh, a }, source.Roots);
        Assert.Same(b, source.GetParent(child));
        Assert.Same(child, source.GetParent(nested));
        Assert.True(source.CanExpand(fresh));
        source.Remove(b);
        Assert.False(source.Contains(nested));
    }

    [Fact]
    public void DeferredDiscoveryDoesNotEnumerateCollapsedBranchesOrReopenOnArrival()
    {
        var source = new TrackingSource();
        var branch = source.Mutable.AddRoot("Potential", true);
        using var tree = Tree(source);
        Arrange(tree);
        Assert.Equal(0, source.ChildQueries);
        int requests = 0;
        tree.ExpansionRequested += _ => requests++;
        tree.SetExpanded(branch, true);
        Assert.Equal(1, requests);
        tree.SetExpanded(branch, false);
        int queries = source.ChildQueries;
        var child = source.Mutable.AddChild(branch, "Discovered");
        Assert.Equal(queries, source.ChildQueries);
        Assert.Single(tree.ProjectedOccurrences);
        Assert.False(tree.IsExpanded(branch));
        Assert.True(tree.RevealPath(child));
        Assert.Equal(2, requests);
        Assert.Equal(2, tree.ProjectedCount);
        source.Mutable.Remove(branch);
        Assert.Empty(tree.ProjectedOccurrences);
        Assert.False(tree.IsExpanded(branch));
    }

    [Fact]
    public void LogicalProjectionRetainsUnrelatedLeasesAndVirtualizesLargeBranches()
    {
        var source = new CrystalTreeSource<int>();
        var root = source.AddRoot(-1);
        var other = source.AddRoot(-2);
        source.Batch(() => { for (int i = 0; i < 5000; i++) source.AddChild(root, i); });
        int factories = 0, acquires = 0, releases = 0;
        var perNode = new Dictionary<CrystalTreeNode<int>, int>();
        using var tree = Tree(source, node =>
        {
            factories++;
            return new CrystalListItem(LayoutFulfillment.FixedHeight(20), () =>
            {
                acquires++;
                perNode[node] = perNode.GetValueOrDefault(node) + 1;
                return new(LayoutFulfillment.FixedHeight(20));
            }, _ => releases++);
        });
        Arrange(tree);
        Assert.Equal(2, factories);
        Assert.Equal(2, acquires);
        var watch = Stopwatch.StartNew();
        tree.SetExpanded(root, true);
        watch.Stop();
        Assert.Equal(5002, tree.ProjectedCount);
        Assert.Equal(5002, factories);
        Assert.InRange(tree.RealizedCount, 4, 6);
        Assert.Equal(1, perNode[root]);
        // Stable identity even if a new sibling is inserted within the viewport.
        var insertion = source.AddChild(root, 5001);
        source.Move(insertion, root, 1);
        Assert.Equal(1, perNode[root]);
        tree.ScrollTo(40000);
        Assert.InRange(tree.RealizedCount, 4, 6);
        tree.SetExpanded(root, false);
        Assert.Equal(2, tree.RealizedCount);
        Assert.True(perNode.GetValueOrDefault(other) >= 1);
        tree.WithdrawPresentation();
        Assert.Equal(0, tree.RealizedCount);
        Assert.Equal(2, tree.ProjectedCount);
        Arrange(tree);
        Assert.Equal(2, tree.RealizedCount);
        tree.Dispose();
        Assert.Equal(acquires, releases);
        // A reproducible diagnostic, not a wall-clock test assertion.
        Console.WriteLine($"5000-child expansion: {watch.Elapsed.TotalMilliseconds:F2} ms, {factories} logical descriptors, {acquires} acquired over all viewports");
    }

    [Fact]
    public void WithdrawalRestoresDeepScrollPreferenceThroughHiddenSourceChanges()
    {
        var source = new CrystalTreeSource<int>();
        var root = source.AddRoot(-1);
        source.Batch(() => { for (int i = 0; i < 200; i++) source.AddChild(root, i); });
        var original = source.GetChildren(root).ToArray();
        int acquires = 0, releases = 0;
        using var tree = Tree(source, _ => new CrystalListItem(LayoutFulfillment.FixedHeight(20),
            () => { acquires++; return new(LayoutFulfillment.FixedHeight(20)); }, _ => releases++));
        Arrange(tree);
        tree.SetExpanded(root, true);
        tree.ScrollTo(3007);
        var firstVisible = tree.NodeAt(new(70, 1));
        Assert.Same(original[149], firstVisible);
        tree.CurrentItem = original[5];
        tree.ToggleChoose(original[5]);

        tree.WithdrawPresentation();
        Assert.Equal(0, tree.RealizedCount);
        Assert.Equal(acquires, releases);
        int before = acquires;
        // Shrinking the hidden arrangement can clamp its internal offset.
        // Growing it again must not erase the saved scroll preference.
        source.ReplaceChildren(root, original.Take(10));
        tree.WithdrawPresentation(); // Repeated withdrawal is idempotent.
        source.ReplaceChildren(root, original.Take(10)
            .Concat(Enumerable.Range(10, 190).Select(i => new CrystalTreeNode<int>(i))));
        Assert.Equal(0, tree.RealizedCount);
        Assert.Equal(before, acquires);
        Assert.True(tree.IsExpanded(root));
        Assert.Same(original[5], tree.CurrentItem);
        Assert.Same(original[5], Assert.Single(tree.ChosenNodes));

        Arrange(tree);
        Assert.Equal(3007f, tree.ScrollOffset);
        Assert.Equal(firstVisible!.Value, tree.NodeAt(new(70, 1))!.Value);
        Assert.InRange(tree.RealizedCount, 5, 6);

        tree.WithdrawPresentation();
        source.ReplaceChildren(root, original.Take(10));
        Assert.Equal(0, tree.RealizedCount);
        Arrange(tree);
        Assert.Equal(120f, tree.ScrollOffset); // 11 rows * 20 - 100 viewport.
        Assert.Same(original[5], tree.CurrentItem);
        Assert.Same(original[5], Assert.Single(tree.ChosenNodes));
        tree.Dispose();
        Assert.Equal(acquires, releases);
    }

    [Fact]
    public void PointerAndKeyboardNavigateWithoutActivatingOnDisclosure()
    {
        var source = new CrystalTreeSource<int>();
        var root = source.AddRoot(0);
        var child = source.AddChild(root, 1);
        using var tree = Tree(source);
        Arrange(tree);
        tree.SetFocus(true);
        int activated = 0;
        tree.Activated += _ => activated++;
        tree.PointerDown(new(10, 10), CrystalMouseButton.Left);
        tree.PointerUp(new(10, 10), CrystalMouseButton.Left);
        Assert.True(tree.IsExpanded(root));
        Assert.Empty(tree.ChosenNodes);
        Assert.Equal(0, activated);
        tree.KeyDown(KeyCode.Home, false, false);
        Assert.Same(root, tree.CurrentItem);
        tree.KeyDown(KeyCode.Right, false, false);
        Assert.Same(child, tree.CurrentItem);
        tree.KeyDown(KeyCode.Space, false, false);
        Assert.Same(child, Assert.Single(tree.ChosenNodes));
        tree.KeyDown(KeyCode.Enter, false, false);
        Assert.Equal(1, activated);
        tree.KeyDown(KeyCode.Left, false, false);
        Assert.Same(root, tree.CurrentItem);
        tree.KeyDown(KeyCode.Left, false, false);
        Assert.False(tree.IsExpanded(root));
        Assert.Equal(1, activated);
    }

    [Fact]
    public void ConnectorsUseVariableAllocationsAndOffscreenAncestorsWithoutAcquiringThem()
    {
        var source = new CrystalTreeSource<string>();
        var root = source.AddRoot("root");
        var a = source.AddChild(root, "a");
        var b = source.AddChild(root, "b");
        var child = source.AddChild(a, "child");
        using var tree = Tree(source, n => Item(n == child ? 40 : 20));
        Arrange(tree, 180, 36);
        tree.SetExpanded(root, true);
        tree.SetExpanded(a, true);
        tree.ScrollTo(40);
        var connectors = tree.GetConnectors(child).ToArray();
        var bounds = tree.RowBounds(child);
        Assert.Equal(40, bounds.Height);
        var continuation = Assert.Single(connectors, c => c.Kind == CrystalTreeConnectorKind.AncestorContinuation);
        Assert.Equal(bounds.Top, continuation.Start.Y);
        Assert.Equal(bounds.Bottom, continuation.End.Y);
        Assert.Equal(a, continuation.Branch);
        Assert.True(tree.RowBounds(root).Bottom <= tree.Viewport.Top);
        int realized = tree.RealizedCount, drawn = 0;
        tree.DrawConnector = (canvas, part) => { drawn++; canvas.Translate(999, 999); };
        using var surface = SKSurface.Create(new SKImageInfo(180, 36));
        tree.OnDraw(surface.Canvas);
        Assert.True(drawn > 0);
        Assert.Equal(SKMatrix.Identity, surface.Canvas.TotalMatrix);
        Assert.Equal(realized, tree.RealizedCount);
        tree.ShowConnectors = false; drawn = 0;
        tree.OnDraw(surface.Canvas);
        Assert.Equal(0, drawn);
        Arrange(tree, 8, 36);
        tree.OnDraw(surface.Canvas);
        Assert.Contains(tree.ProjectedOccurrences, n => n.Node == b);
    }

    [Fact]
    public void ContextRefersToInvokingOccurrenceAndExpiresOnCollapseOrScroll()
    {
        var source = new CrystalTreeSource<int>();
        var root = source.AddRoot(0);
        var first = source.AddChild(root, 1);
        var second = source.AddChild(root, 2);
        using var tree = Tree(source);
        Arrange(tree, 180, 60);
        tree.SetExpanded(root, true);
        tree.CurrentItem = first;
        CrystalTreeNode<int>? invoked = null;
        tree.ContextProvider = (node, p) =>
        {
            invoked = node;
            return new(new(p ?? PointF.Empty, _ => throw new InvalidOperationException("not constructed until shown")));
        };
        var request = Assert.IsType<CrystalContextRequest>(tree.GetContextRequest(new(70, 50)));
        Assert.Same(second, invoked);
        Assert.Same(first, tree.CurrentItem);
        Assert.True(request.IsCurrent!());
        tree.SetExpanded(root, false);
        Assert.False(request.IsCurrent!());
        tree.SetExpanded(root, true);
        var scrollRequest = Assert.IsType<CrystalContextRequest>(tree.GetContextRequest(new(70, 50)));
        source.Batch(() => { for (int i = 3; i < 20; i++) source.AddChild(root, i); });
        tree.ScrollTo(200);
        Assert.False(scrollRequest.IsCurrent!());
        tree.ScrollTo(0);
        tree.ContextProvider = (_, _) => CrystalContextResolution.Decline;
        Assert.True(tree.ResolveContext(new(60, 30), (_, _) => throw new InvalidOperationException()).Declined);
        tree.ContextProvider = null;
        Assert.NotNull(tree.ResolveContext(new(60, 30), (_, p) => new(p!.Value, _ => throw new InvalidOperationException())).Request);
    }

    [Fact]
    public void EmbeddedEditorRetainsKeyboardAndIsWithdrawnBeforeRelease()
    {
        var renderer = new AnsiSkiaRenderer();
        var source = new CrystalTreeSource<int>();
        var root = source.AddRoot(0);
        var child = source.AddChild(root, 1);
        CrystalTextEditor? editor = null;
        bool released = false;
        using var tree = Tree(source, node => node != child ? Item() :
            CrystalListItem.Create(LayoutFulfillment.FixedHeight(30),
                () => editor = new CrystalTextEditor(RectangleF.Empty, renderer) { Text = "ABC", WriteClipboardText = _ => {} },
                CrystalPresentation.ForEditor,
                e => { Assert.False(e.IsFocused); released = true; e.Dispose(); }));
        Arrange(tree);
        tree.SetExpanded(root, true);
        tree.SetFocus(true);
        tree.PointerDown(new(80, 31), CrystalMouseButton.Left);
        tree.PointerUp(new(80, 31), CrystalMouseButton.Left);
        Assert.Same(editor, tree.FocusedLeaf);
        tree.KeyDown(KeyCode.A, false, true);
        Assert.True(editor!.CanCopy);
        tree.KeyDown(KeyCode.Left, false, false);
        Assert.Same(child, tree.CurrentItem);
        tree.SetExpanded(root, false);
        Assert.True(released);
        Assert.Null(tree.FocusedLeaf);
    }

    [Fact]
    public void BadCustomSourceRejectsVisibleCycleWithoutPublishingIt()
    {
        var source = new CyclicSource();
        using var tree = Tree(source);
        Assert.Throws<InvalidOperationException>(() => tree.SetExpanded(source.Root, true));
        Assert.False(tree.IsExpanded(source.Root));
        Assert.Same(source.Root, Assert.Single(tree.ProjectedOccurrences).Node);
    }

    [Fact]
    public void RevealPathRestoresOnlyNewExpansionPreferencesWhenProjectionFails()
    {
        var source = new TrackingSource();
        var root = source.Mutable.AddRoot("root");
        var branch = source.Mutable.AddChild(root, "branch");
        var nested = source.Mutable.AddChild(branch, "nested");
        var leaf = source.Mutable.AddChild(nested, "leaf");
        using var tree = Tree(source);
        Arrange(tree);
        tree.SetExpanded(root, true);
        tree.CurrentItem = branch;
        tree.ToggleChoose(branch);
        var before = tree.ProjectedOccurrences.ToArray();
        var changes = new List<CrystalTreeNode<string>>();
        var requests = new List<CrystalTreeNode<string>>();
        tree.ExpansionChanged += (node, _) => changes.Add(node);
        tree.ExpansionRequested += requests.Add;

        source.InvalidChildrenFor = nested;
        Assert.Throws<InvalidOperationException>(() => tree.RevealPath(leaf));
        Assert.True(tree.IsExpanded(root));
        Assert.False(tree.IsExpanded(branch));
        Assert.False(tree.IsExpanded(nested));
        Assert.Equal(before, tree.ProjectedOccurrences.ToArray());
        Assert.Same(branch, tree.CurrentItem);
        Assert.Same(branch, Assert.Single(tree.ChosenNodes));
        Assert.Empty(changes);
        Assert.Empty(requests);

        source.InvalidChildrenFor = null;
        Assert.True(tree.RevealPath(leaf));
        Assert.Equal(new[] { branch, nested }, changes);
        Assert.Equal(changes, requests);
        Assert.True(tree.IsExpanded(root));
        Assert.Contains(tree.ProjectedOccurrences, row => row.Node == leaf);
    }

    private sealed class CyclicSource : ICrystalTreeSource<int>
    {
        public CrystalTreeNode<int> Root { get; } = new(0);
        public IReadOnlyList<CrystalTreeNode<int>> Roots => [Root];
        public IReadOnlyList<CrystalTreeNode<int>> GetChildren(CrystalTreeNode<int> node) => [Root];
        public bool CanExpand(CrystalTreeNode<int> node) => true;
        public bool Contains(CrystalTreeNode<int> node) => ReferenceEquals(node, Root);
        public CrystalTreeNode<int>? GetParent(CrystalTreeNode<int> node) => null;
        public event Action? HierarchyChanged { add {} remove {} }
    }

    [Fact]
    public void DeepKnownParentPathAndCycleValidationAreIterative()
    {
        var source = new CrystalTreeSource<int>();
        var root = source.AddRoot(0);
        var tail = root;
        source.Batch(() => { for (int i = 1; i <= 12000; i++) tail = source.AddChild(tail, i); });
        using var tree = Tree(source);
        Assert.Equal(1, tree.ProjectedCount);
        Arrange(tree, 120, 48);
        Assert.True(tree.RevealPath(tail));
        Assert.Equal(12001, tree.ProjectedCount);
        Assert.Equal(12000, tree.ProjectedOccurrences[^1].Depth);
        Assert.InRange(tree.RealizedCount, 1, 4);
        Assert.Throws<ArgumentException>(() => source.Move(root, tail, 0));
        source.Remove(root);
        Assert.Empty(tree.ProjectedOccurrences);
    }

    [Fact]
    public void ShowcaseTreePageRendersWideAndNarrow()
    {
        using var panel = new ShowcasePanel(new CrystalPanelServices());
        string? screenshot = Environment.GetEnvironmentVariable("CRYSTAL_TREE_SCREENSHOT");
        string? discoveryScreenshot = Environment.GetEnvironmentVariable("CRYSTAL_TREE_DISCOVERY_SCREENSHOT");
        bool discovered = false;
        using var session = new CrystalPanelSession(panel, false, new() { HandleCommand = panel.Handle }, () => {}, frame =>
        {
            string? path = discovered ? discoveryScreenshot : screenshot;
            if (path is not null && frame.Width == 1120)
            {
                using var png = frame.Encode(SKEncodedImageFormat.Png, 100);
                using var file = File.Create(path);
                png.SaveTo(file);
            }
        });
        session.Resize(1120, 760);
        for (int i = 0; i < 3; i++)
        {
            session.PointerDown(1000, 20, CrystalMouseButton.Left);
            session.PointerUp(1000, 20, CrystalMouseButton.Left);
            session.Draw();
        }
        session.PointerDown(65, 140, CrystalMouseButton.Left);
        session.PointerUp(65, 140, CrystalMouseButton.Left);
        var tree = Assert.IsType<CrystalTree<string>>(panel.Host.FocusedLeaf);
        var archive = tree.ProjectedOccurrences.Single(r => r.Node.Value == "Study archive").Node;
        var row = tree.RowBounds(archive);
        session.PointerDown((int)(tree.Bounds.X + row.Left + 10), (int)(44 + tree.Bounds.Y + row.Top + 10), CrystalMouseButton.Left);
        session.PointerUp((int)(tree.Bounds.X + row.Left + 10), (int)(44 + tree.Bounds.Y + row.Top + 10), CrystalMouseButton.Left);
        Assert.True(tree.IsExpanded(archive));
        Assert.True(tree.ProjectedCount > 300);
        Assert.True(tree.RealizedCount < 30);
        discovered = true;
        session.Draw();
        session.PointerDown(65, 140, CrystalMouseButton.Right);
        Assert.True(session.ContextualPopup.IsVisible);
        session.KeyDown(KeyCode.Escape);
        Assert.False(session.ContextualPopup.IsVisible);
        session.Resize(360, 320);
        session.Draw();
        session.Resize(1120, 760);
        session.Draw();
        session.PointerDown(1000, 20, CrystalMouseButton.Left);
        session.PointerUp(1000, 20, CrystalMouseButton.Left);
        Assert.Equal(0, tree.RealizedCount);
        Assert.True(tree.IsExpanded(archive));
    }

    private sealed class TrackingSource : ICrystalTreeSource<string>
    {
        public CrystalTreeSource<string> Mutable { get; } = new();
        public int ChildQueries;
        public CrystalTreeNode<string>? InvalidChildrenFor;
        public IReadOnlyList<CrystalTreeNode<string>> Roots => Mutable.Roots;
        public IReadOnlyList<CrystalTreeNode<string>> GetChildren(CrystalTreeNode<string> node)
        {
            ChildQueries++;
            return ReferenceEquals(node, InvalidChildrenFor) ? [node] : Mutable.GetChildren(node);
        }
        public bool CanExpand(CrystalTreeNode<string> node) => Mutable.CanExpand(node);
        public bool Contains(CrystalTreeNode<string> node) => Mutable.Contains(node);
        public CrystalTreeNode<string>? GetParent(CrystalTreeNode<string> node) => Mutable.GetParent(node);
        public event Action? HierarchyChanged { add => Mutable.HierarchyChanged += value; remove => Mutable.HierarchyChanged -= value; }
    }
}
