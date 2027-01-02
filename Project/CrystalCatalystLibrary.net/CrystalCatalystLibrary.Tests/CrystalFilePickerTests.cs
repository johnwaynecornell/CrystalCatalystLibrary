using System.Drawing;
using CrystalSkia.net;
using CrystalCatalystLibrary.net;
using CrystalUIShowcase;
using SkiaSharp;
using JWCEssentials.net.FileSystems;
using Xunit;

namespace CrystalCatalystLibrary.Tests;

public sealed class CrystalFilePickerTests
{
    [Fact]
    public void EmbeddedSelectionAndTreeWithdrawal()
    {
        string root = Directory.CreateTempSubdirectory("crystal-picker-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root,"folder"));
            File.WriteAllText(Path.Combine(root,"visible.json"),"{}");
            File.WriteAllText(Path.Combine(root,"filtered.txt"),"");
            var renderer = new AnsiSkiaRenderer();
            using var picker = new CrystalFilePicker(renderer,root,new(FilePickerMode.Open,[".json"]));
            picker.Bounds = new RectangleF(0,0,780,500);
            Wait(picker, () => picker.Navigation.Current is not null);
            picker.Bounds = new RectangleF(0,0,780,500);
            Assert.Equal(root,picker.Navigation.Current!.Path);
            Assert.Equal(3,picker.Contents.Source.Items.Count);
            picker.Splitter.Ratio = .41f;
            picker.ShowTree = false;
            picker.Bounds = new RectangleF(0,0,780,500);
            Assert.Equal(0,picker.Tree.RealizedCount);
            Assert.True(picker.Contents.Bounds.Width > 700);
            picker.ShowTree = true;
            picker.Bounds = new RectangleF(0,0,780,500);
            Assert.Equal(.41f,picker.Splitter.Ratio);
            string? path = null;
            picker.SelectionAccepted += value => path = value;
            picker.Filename = "visible.json"; picker.Accept();
            Wait(picker, () => path is not null);
            Assert.Equal(Path.Combine(root,"visible.json"),path);
            picker.Options = new(FilePickerMode.Save,[".json"],".json");
            picker.Filename = "new"; picker.Accept();
            Wait(picker, () => path == Path.Combine(root,"new.json"));
            Assert.False(File.Exists(path));
        }
        finally { Directory.Delete(root,true); }
    }
    [Fact]
    public void HiddenTreeKeepsDeepOffsetThroughRefreshAndLinkIsNotExpandable()
    {
        string root = Directory.CreateTempSubdirectory("crystal-picker-tree-").FullName;
        try
        {
            for (int i = 0; i < 140; ++i) Directory.CreateDirectory(Path.Combine(root,$"dir-{i:D3}"));
            if (!OperatingSystem.IsWindows()) Directory.CreateSymbolicLink(Path.Combine(root,"cycle"),root);
            using var picker = new CrystalFilePicker(new AnsiSkiaRenderer(),root,new(FilePickerMode.Open),
                fileSystem:new RootedFileSystem(root));
            picker.Bounds = new(0,0,800,340);
            Wait(picker, () => picker.Tree.Source.Roots.Count == 1 && picker.Navigation.Current is not null);
            var node = picker.Tree.Source.Roots[0];
            picker.Tree.SetExpanded(node,true);
            picker.Bounds = new(0,0,800,340);
            if (!OperatingSystem.IsWindows())
                Assert.False(picker.Tree.Source.CanExpand(picker.Tree.Source.GetChildren(node).Single(n => n.Value.Name == "cycle")));
            picker.Tree.ScrollTo(1600);
            float offset = picker.Tree.ScrollOffset;
            Assert.True(offset > 0);
            picker.ShowTree = false; picker.Bounds = new(0,0,800,340);
            Assert.Equal(0,picker.Tree.RealizedCount);
            Directory.CreateDirectory(Path.Combine(root,"new-directory"));
            picker.Navigate(root);
            Wait(picker, () => !picker.IsBusy);
            picker.ShowTree = true; picker.Bounds = new(0,0,800,340);
            Assert.Equal(offset,picker.Tree.ScrollOffset,1);
            Assert.Contains(picker.Tree.Source.GetChildren(node),n=>n.Value.Name=="new-directory");
            Assert.True(picker.Tree.RealizedCount < 140);
        }
        finally { Directory.Delete(root,true); }
    }

    [Fact]
    public void LongNamesScrollIndependentlyAndTreeRestoresCrossPreference()
    {
        string root = Directory.CreateTempSubdirectory("crystal-picker-width-").FullName;
        try
        {
            string directoryName = new('d', 65);
            string fileName = new string('f', 80) + ".png";
            Directory.CreateDirectory(Path.Combine(root, directoryName));
            File.WriteAllText(Path.Combine(root, fileName), "");
            using var picker = new CrystalFilePicker(new AnsiSkiaRenderer(), root, new(FilePickerMode.Open),
                fileSystem: new RootedFileSystem(root));
            picker.Bounds = new(0, 0, 460, 480);
            Wait(picker, () => !picker.IsBusy && picker.Tree.Source.Roots.Count == 1);
            var treeRoot = picker.Tree.Source.Roots[0];
            picker.Tree.SetExpanded(treeRoot, true);
            picker.Bounds = new(0, 0, 460, 480);
            Assert.True(picker.Tree.CrossContentExtent > picker.Tree.Viewport.Width);
            Assert.True(picker.Contents.CrossContentExtent > picker.Contents.Viewport.Width);
            picker.Tree.ScrollCrossTo(100);
            picker.Contents.ScrollCrossTo(150);
            Assert.Equal(100, picker.Tree.CrossScrollOffset);
            Assert.Equal(150, picker.Contents.CrossScrollOffset);
            var fileRow = picker.Contents.Source.Items[^1];
            var allocation = picker.Contents.ItemBounds(fileRow);
            var point = new PointF(picker.Contents.Viewport.Right - 2, allocation.Top + 8);
            picker.Contents.PointerDown(point, CrystalMouseButton.Left);
            picker.Contents.PointerUp(point, CrystalMouseButton.Left);
            Assert.Equal(fileName, picker.CurrentEntry?.Name);
            Assert.Equal(fileName, picker.Filename);
            picker.ShowTree = false;
            picker.Bounds = new(0, 0, 460, 480);
            Assert.Equal(0, picker.Tree.RealizedCount);
            picker.ShowTree = true;
            picker.Bounds = new(0, 0, 460, 480);
            Assert.Equal(100, picker.Tree.CrossScrollOffset);
            Assert.Equal(fileName, picker.CurrentEntry?.Name);
            picker.Bounds = new(0, 0, 4000, 480);
            Assert.Equal(0, picker.Contents.CrossScrollOffset);
            Assert.Equal(0, picker.Tree.CrossScrollOffset);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void HiddenToggleFiltersBothViewsAndKeepsAcceptedHiddenPath()
    {
        string root = Directory.CreateTempSubdirectory("crystal-picker-hidden-").FullName;
        try
        {
            string hidden = Directory.CreateDirectory(Path.Combine(root, ".settings")).FullName;
            string nested = Directory.CreateDirectory(Path.Combine(hidden, "nested")).FullName;
            Directory.CreateDirectory(Path.Combine(root, ".unrelated"));
            Directory.CreateDirectory(Path.Combine(root, "visible"));
            File.WriteAllText(Path.Combine(root, ".config"), "");
            using var picker = new CrystalFilePicker(new AnsiSkiaRenderer(), root, new(FilePickerMode.Save),
                fileSystem: new RootedFileSystem(root));
            picker.Filename = "draft";
            Wait(picker, () => !picker.IsBusy && picker.Tree.Source.Roots.Count == 1);
            var treeRoot = picker.Tree.Source.Roots[0];
            picker.Tree.SetExpanded(treeRoot, true);
            var visible = Assert.Single(picker.Tree.Source.GetChildren(treeRoot));
            Assert.Equal("visible", visible.Value.Name);
            Assert.Single(picker.Contents.Source.Items);
            picker.ShowHidden = true;
            Assert.Equal(3, picker.Tree.Source.GetChildren(treeRoot).Count);
            Assert.Equal(4, picker.Contents.Source.Items.Count);
            Assert.Contains(visible, picker.Tree.Source.GetChildren(treeRoot));
            picker.Contents.CurrentItem = picker.Contents.Source.Items[^1];
            Assert.Equal(".config", picker.CurrentEntry?.Name);
            picker.Filename = "draft";
            picker.ShowHidden = false;
            Assert.Null(picker.CurrentEntry);
            Assert.Same(visible, Assert.Single(picker.Tree.Source.GetChildren(treeRoot)));
            Assert.Single(picker.Contents.Source.Items);
            Assert.Equal(root, picker.Navigation.Current!.Path);
            Assert.Equal("draft", picker.Filename);

            // Direct navigation is still valid when the hidden path is not listed.
            picker.Navigate(nested);
            Wait(picker, () => !picker.IsBusy && picker.Tree.CurrentItem?.Value.Path == nested);
            Assert.Contains(picker.Tree.Source.GetChildren(treeRoot), n => n.Value.Path == hidden);
            Assert.DoesNotContain(picker.Tree.Source.GetChildren(treeRoot), n => n.Value.Name == ".unrelated");
            var accepted = picker.Tree.CurrentItem;
            picker.ShowHidden = true;
            Assert.Contains(picker.Tree.Source.GetChildren(treeRoot), n => n.Value.Name == ".unrelated");
            picker.ShowHidden = false;
            Assert.Same(accepted, picker.Tree.CurrentItem);
            Assert.Equal(nested, picker.Navigation.Current!.Path);
            Assert.Equal("draft", picker.Filename);
            picker.Navigate(root);
            Wait(picker, () => !picker.IsBusy && picker.Tree.CurrentItem == treeRoot);
            Assert.Same(visible, Assert.Single(picker.Tree.Source.GetChildren(treeRoot)));
            Assert.Single(picker.Contents.Source.Items);
            Assert.Equal("draft", picker.Filename);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void ShowcaseFileSystemPageRendersAtBothSizes()
    {
        using var panel = new ShowcasePanel(new CrystalPanelServices());
        using var session = new CrystalPanelSession(panel,false,new(){HandleCommand=panel.Handle},()=>{},_=>{});
        session.Resize(1120,760);
        for (int i=0;i<4;i++)
        {
            session.PointerDown(1000,20,CrystalMouseButton.Left);
            session.PointerUp(1000,20,CrystalMouseButton.Left);
            session.Draw();
        }
        session.Idle(1);
        session.Draw();
        session.Resize(440,320);
        session.Draw();
        session.Resize(1120,760);
        session.Draw();
    }

    [Fact]
    public void ShowcaseModeChangesUseCurrentChoicePolicyForPointerToggling()
    {
        string root = Directory.CreateTempSubdirectory("crystal-picker-showcase-choice-").FullName;
        try
        {
            string child = Directory.CreateDirectory(Path.Combine(root, "child")).FullName;
            string file = Path.Combine(root, "sample.png");
            File.WriteAllText(file, "");
            using var panel = new ShowcasePanel(new CrystalPanelServices(), root);
            using var session = new CrystalPanelSession(panel, false, new() { HandleCommand = panel.Handle }, () => {}, _ => {});
            var picker = panel.FilePicker;
            session.Resize(1120, 760);
            for (int i = 0; i < 4; i++) Click(1000, 20);
            Wait(picker, () => !picker.IsBusy);
            session.Draw();
            Assert.False(picker.Options.AllowMultiple);

            // Start as the actual Showcase does: single file, then cycle to multiple files.
            Click(70, 20);
            Assert.True(picker.Options.AllowMultiple);
            ClickRow(picker.Contents.Source.Items[^1], 10);
            Assert.Equal(file, Assert.Single(picker.SelectedEntries).Path);
            ClickRow(picker.Contents.Source.Items[^1], 10);
            Assert.Empty(picker.SelectedEntries);

            // Cycle to single directory, then multiple directories. The child checkbox
            // chooses without entering the directory, even for consecutive clicks.
            Click(70, 20);
            Assert.False(picker.Options.AllowMultiple);
            Click(70, 20);
            Assert.True(picker.Options.AllowMultiple);
            var childRow = picker.Contents.Source.Items[^1];
            ClickRow(childRow, 10);
            Assert.Equal(child, Assert.Single(picker.SelectedEntries).Path);
            Assert.Equal(root, picker.Navigation.Current!.Path);
            ClickRow(childRow, 10);
            Assert.Empty(picker.SelectedEntries);
            Assert.Equal(root, picker.Navigation.Current!.Path);
            Assert.False(picker.IsBusy);
            ClickRow(picker.Contents.Source.Items[0], 10); // current directory "."
            Assert.Equal(root, Assert.Single(picker.SelectedEntries).Path);

            void Click(int x, int y)
            {
                session.Draw();
                session.PointerDown(x, y, CrystalMouseButton.Left);
                session.PointerUp(x, y, CrystalMouseButton.Left);
                session.Draw();
            }
            void ClickRow(ICrystalListItem row, float offset)
            {
                session.Draw();
                var allocation = picker.Contents.ItemBounds(row);
                var p = picker.Bounds.Location;
                var split = picker.Splitter.Bounds.Location;
                var list = picker.Contents.Bounds.Location;
                Click((int)(p.X + split.X + list.X + allocation.Left + offset),
                    (int)(p.Y + split.Y + list.Y + allocation.Top + 10));
            }
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void ShowcaseModifierClicksUseLiveSessionStateAndPreserveInspection()
    {
        string root = Directory.CreateTempSubdirectory("crystal-picker-modifier-").FullName;
        try
        {
            string child = Directory.CreateDirectory(Path.Combine(root, "child")).FullName;
            string[] files = Enumerable.Range(0, 4).Select(i => Path.Combine(root, $"sample{i}.png")).ToArray();
            foreach (string file in files) File.WriteAllText(file, "");
            using var panel = new ShowcasePanel(new CrystalPanelServices(), root);
            using var session = new CrystalPanelSession(panel, false, new() { HandleCommand = panel.Handle }, () => {}, _ => {});
            var picker = panel.FilePicker;
            session.Resize(1120, 760);
            for (int i = 0; i < 4; i++) Click(1000, 20);
            Wait(picker, () => !picker.IsBusy);
            Click(70, 20); // Open files
            Assert.True(picker.Options.AllowMultiple);

            // The row body (not the checkbox) inspects and anchors without choosing.
            Row(0);
            Assert.Empty(picker.SelectedEntries);
            Assert.Equal(files[0], picker.CurrentEntry!.Path);
            int notifications = 0;
            picker.SelectedEntriesChanged += () => notifications++;
            Modified(KeyCode.Shift_Right, () => Row(2));
            Assert.Equal(files[..3], Chosen());
            Assert.Equal(1, notifications);
            Modified(KeyCode.Shift_Left, () => Row(1)); // shrink the same range
            Assert.Equal(files[..2], Chosen());
            Assert.Equal(2, notifications);

            Modified(KeyCode.Control_Right, () => Row(3));
            Assert.Equal(new[] { files[0], files[1], files[3] }, Chosen());
            Modified(KeyCode.Control_Left, () => Row(3));
            Assert.Equal(files[..2], Chosen()); // Ctrl toggles off, and anchors
            session.KeyDown(KeyCode.Control_Left);
            session.KeyDown(KeyCode.Shift_Left);
            Row(2); // additive range from sample3 to sample2
            session.KeyUp(KeyCode.Shift_Left);
            session.KeyUp(KeyCode.Control_Left);
            Assert.Equal(files, Chosen());

            // After release, body click inspects but does not alter choice.
            Row(0);
            Assert.Equal(files, Chosen());
            Assert.Equal(files[0], picker.CurrentEntry!.Path);
            session.KeyDown(KeyCode.Control_Left);
            session.FocusLost();
            Row(2);
            Assert.Equal(files, Chosen());

            // Mixed eligibility; a range skips navigation-only ".." and includes ".".
            Click(70, 20); // single directories
            Click(70, 20); // multiple directories
            Click(70, 20); // mixed multiple
            picker.ClearChoices();
            Assert.True(picker.Options.AllowMultiple);
            var rows = picker.Contents.Source.Items;
            ClickRow(rows[0]);
            Modified(KeyCode.Shift_Left, () => ClickRow(rows[2]));
            Assert.Equal(new[] { root, child }, Chosen());
            Modified(KeyCode.Control_Left, () => { ClickRow(rows[2]); ClickRow(rows[2]); });
            Assert.Equal(new[] { root, child }, Chosen());
            Assert.Equal(root, picker.Navigation.Current!.Path);
            Assert.False(picker.IsBusy);

            string[] Chosen() => picker.SelectedEntries.Select(e => e.Path).ToArray();
            void Modified(KeyCode key, Action click)
            {
                session.KeyDown(key);
                try { click(); }
                finally { session.KeyUp(key); }
            }
            void Row(int i) => ClickRow(picker.Contents.Source.Items[^(4-i)]);
            void ClickRow(ICrystalListItem row)
            {
                session.Draw();
                var allocation = picker.Contents.ItemBounds(row);
                var p = picker.Bounds.Location;
                var split = picker.Splitter.Bounds.Location;
                var list = picker.Contents.Bounds.Location;
                Click((int)(p.X + split.X + list.X + allocation.Left + 40),
                    (int)(p.Y + split.Y + list.Y + allocation.Top + 10));
            }
            void Click(int x, int y)
            {
                session.Draw();
                session.PointerDown(x, y, CrystalMouseButton.Left);
                session.PointerUp(x, y, CrystalMouseButton.Left);
                session.Draw();
            }
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void SaveDraftSurvivesDirectorySelectionHistoryAndRefresh()
    {
        string root = Directory.CreateTempSubdirectory("crystal-picker-save-").FullName;
        try
        {
            string a = Directory.CreateDirectory(Path.Combine(root,"a")).FullName;
            string b = Directory.CreateDirectory(Path.Combine(root,"b")).FullName;
            File.WriteAllText(Path.Combine(root,"existing.json"),"{}");
            using var picker = new CrystalFilePicker(new AnsiSkiaRenderer(),root,new(FilePickerMode.Save,[".json"],".json"),
                fileSystem:new RootedFileSystem(root));
            picker.Filename = "initial";
            Wait(picker, () => !picker.IsBusy && picker.Tree.Source.Roots.Count == 1);
            Assert.Equal("initial",picker.Filename);
            Arrange();
            picker.Contents.CurrentItem = picker.Contents.Source.Items[^1];
            Assert.Equal("existing.json",picker.Filename);
            picker.Filename = "intended";
            picker.Contents.CurrentItem = picker.Contents.Source.Items[0];
            Assert.Equal("a",picker.CurrentEntry?.Name);
            Assert.Equal("intended",picker.Filename);
            picker.Contents.KeyDown(KeyCode.Enter,false,false);
            Check(a);
            Click(0); Check(root); // Back
            Click(1); Check(a);    // Forward
            Click(2); Check(root); // Up
            var treeRoot = picker.Tree.Source.Roots[0];
            picker.Tree.SetExpanded(treeRoot,true);
            picker.Tree.CurrentItem = picker.Tree.Source.GetChildren(treeRoot).Single(n=>n.Value.Path==b);
            Check(b);
            Click(3); Check(b);    // Refresh
            Click(5); Check(root); // Home
            picker.Navigate(Path.Combine(root,"missing"));
            Check(root);
            string? selected = null;
            picker.SelectionAccepted += value => selected = value;
            picker.Accept();
            Wait(picker, () => selected is not null);
            Assert.Equal(Path.Combine(root,"intended.json"),selected);
            Assert.False(File.Exists(selected));

            void Arrange() => picker.Bounds = new(0,0,800,400);
            void Click(int column)
            {
                Arrange();
                var point = new PointF(column*100+10,15);
                picker.PointerDown(point,CrystalMouseButton.Left);
                picker.PointerUp(point,CrystalMouseButton.Left);
                Assert.True(picker.IsBusy);
            }
            void Check(string directory)
            {
                Wait(picker, () => !picker.IsBusy);
                Assert.Equal(directory,picker.Navigation.Current!.Path);
                Assert.Equal("intended",picker.Filename);
            }
        }
        finally { Directory.Delete(root,true); }
    }

    [Fact]
    public void OpenDraftUsesPublishedDirectoryNotLocationEditorText()
    {
        string root = Directory.CreateTempSubdirectory("crystal-picker-open-").FullName;
        try
        {
            string child = Directory.CreateDirectory(Path.Combine(root,"child")).FullName;
            using var picker = new CrystalFilePicker(new AnsiSkiaRenderer(),root,new(FilePickerMode.Open),
                fileSystem:new RootedFileSystem(root));
            Wait(picker, () => !picker.IsBusy);
            picker.Filename = "previous.txt";
            EditLocation(child);
            picker.KeyDown(KeyCode.Enter,false,false);
            Wait(picker, () => !picker.IsBusy);
            Assert.Equal(child,picker.Navigation.Current!.Path);
            Assert.Equal("",picker.Filename);
            picker.Filename = "preserved.txt";
            EditLocation(Path.Combine(root,"uncommitted"));
            // Refresh must ignore that draft and leave the filename unchanged.
            Click(new PointF(310,15));
            Assert.True(picker.IsBusy);
            Wait(picker, () => !picker.IsBusy);
            Assert.Equal(child,picker.Navigation.Current!.Path);
            Assert.Equal("preserved.txt",picker.Filename);
            picker.Contents.CurrentItem = picker.Contents.Source.Items[0]; // parent
            Assert.Equal("",picker.Filename);

            void EditLocation(string text)
            {
                picker.Bounds = new(0,0,800,400);
                picker.SetFocus(true);
                Click(new PointF(200,45));
                Assert.IsType<CrystalTextEditor>(picker.FocusedLeaf).Text = text;
            }
            void Click(PointF point)
            {
                picker.PointerDown(point,CrystalMouseButton.Left);
                picker.PointerUp(point,CrystalMouseButton.Left);
            }
        }
        finally { Directory.Delete(root,true); }
    }

    [Fact]
    public void CurrentEntryObservesLogicalSelectionAndCoherentPublication()
    {
        string root = Directory.CreateTempSubdirectory("crystal-picker-entry-").FullName;
        try
        {
            string child = Directory.CreateDirectory(Path.Combine(root,"child")).FullName;
            string json = Path.Combine(root,"chosen.json"), text = Path.Combine(root,"other.txt");
            File.WriteAllText(json,"{}"); File.WriteAllText(text,"");
            using var picker = new CrystalFilePicker(new AnsiSkiaRenderer(),root,new(FilePickerMode.Open),
                fileSystem:new RootedFileSystem(root));
            Wait(picker, () => !picker.IsBusy);
            var seen = new List<FileSystemEntry?>();
            picker.CurrentEntryChanged += () =>
            {
                var entry = picker.CurrentEntry;
                if (entry is not null) Assert.Contains(picker.Contents.CurrentItem!,picker.Contents.Source.Items);
                seen.Add(entry);
            };
            Assert.Equal(0,picker.Contents.RealizedCount);
            picker.Contents.CurrentItem = picker.Contents.Source.Items[1];
            Assert.Equal(json,picker.CurrentEntry?.Path);
            Assert.Single(seen);
            Assert.Equal(0,picker.Contents.RealizedCount);
            picker.Bounds = new(0,0,800,400);
            picker.ShowTree = false;
            picker.Bounds = new(0,0,800,400);
            Assert.Equal(json,picker.CurrentEntry?.Path);
            Assert.Single(seen);
            picker.Contents.KeyDown(KeyCode.Down,false,false);
            Assert.Equal(text,picker.CurrentEntry?.Path);
            Assert.Equal(2,seen.Count);
            var row = picker.Contents.ItemBounds(picker.Contents.Source.Items[1]);
            var point = new PointF(row.Left+10,row.Top+10);
            picker.Contents.PointerDown(point,CrystalMouseButton.Left);
            picker.Contents.PointerUp(point,CrystalMouseButton.Left);
            Assert.Equal(json,picker.CurrentEntry?.Path);
            Assert.Equal(3,seen.Count);
            picker.Options = picker.Options with { Extensions = [".txt"] };
            Assert.Null(picker.CurrentEntry);
            Assert.Null(picker.Contents.CurrentItem);
            Assert.Equal(4,seen.Count);
            picker.Contents.CurrentItem = picker.Contents.Source.Items[^1];
            Assert.Equal(text,picker.CurrentEntry?.Path);
            picker.Navigate(root);
            Wait(picker, () => !picker.IsBusy);
            Assert.Equal(text,picker.CurrentEntry?.Path);
            Assert.Equal(5,seen.Count); // unchanged entry survived refresh
            // A worker can accept the target while the old contents are still published.
            picker.Navigate(child);
            Assert.True(SpinWait.SpinUntil(() => picker.Navigation.Current?.Path == child,TimeSpan.FromSeconds(30)));
            picker.ShowHidden = true;
            Assert.Equal(text,picker.CurrentEntry?.Path);
            Assert.Equal(5,seen.Count);
            Wait(picker, () => !picker.IsBusy);
            Assert.Null(picker.CurrentEntry);
            Assert.Null(picker.Contents.CurrentItem);
            Assert.Equal(6,seen.Count);
        }
        finally { Directory.Delete(root,true); }
    }

    [Fact]
    public void MultipleChoiceUsesLogicalRowsAndReconcilesNavigationAndPolicies()
    {
        string root = Directory.CreateTempSubdirectory("crystal-picker-multiple-").FullName;
        try
        {
            string child = Directory.CreateDirectory(Path.Combine(root, "child")).FullName;
            string a = Path.Combine(root, "a.png"), b = Path.Combine(root, "b.png"), c = Path.Combine(root, "c.txt");
            foreach (var path in new[] { a, b, c }) File.WriteAllText(path, "");
            var policy = new FileSelectionOptions(FilePickerMode.Open, [".png"])
                { AllowMultiple = true, EligibleEntries = FileEntryKind.File | FileEntryKind.Directory };
            using var picker = new CrystalFilePicker(new AnsiSkiaRenderer(), root, policy, new RootedFileSystem(root));
            Wait(picker, () => !picker.IsBusy);
            Assert.Equal(4, picker.Contents.Source.Items.Count); // ., child, a, b
            Assert.Equal(0, picker.Contents.RealizedCount);
            picker.Contents.CurrentItem = picker.Contents.Source.Items[2];
            Assert.Equal(a, picker.CurrentEntry?.Path);
            Assert.Empty(picker.SelectedEntries);
            Assert.Equal("", picker.Filename);
            picker.Bounds = new(0, 0, 800, 400);
            picker.Contents.SetFocus(true);
            picker.Contents.KeyDown(KeyCode.Space, false, false);
            Assert.Equal(a, Assert.Single(picker.SelectedEntries).Path);
            var row = picker.Contents.ItemBounds(picker.Contents.Source.Items[3]);
            Click(new(row.Left + 45, row.Top + 10));
            Assert.Equal(b, picker.CurrentEntry?.Path);
            Assert.Equal(a, Assert.Single(picker.SelectedEntries).Path);
            Click(new(row.Left + 10, row.Top + 10));
            Assert.Equal(new[] { a, b }, picker.SelectedEntries.Select(e => e.Path));
            Click(new(row.Left + 10, row.Top + 10));
            Assert.Equal(a, Assert.Single(picker.SelectedEntries).Path);
            Toggle("b.png");
            Assert.Equal(new[] { a, b }, picker.SelectedEntries.Select(e => e.Path));
            Toggle("b.png");
            Assert.Equal(a, Assert.Single(picker.SelectedEntries).Path);
            picker.Filename = "c.txt"; picker.CommitFilename(); Wait(picker, () => !picker.IsBusy);
            Assert.Equal("c.txt", picker.Filename);
            Assert.Equal(a, Assert.Single(picker.SelectedEntries).Path);
            string outside = Path.Combine(child, "outside.png"); File.WriteAllText(outside, "");
            picker.Filename = outside; picker.CommitFilename(); Wait(picker, () => !picker.IsBusy);
            Assert.Equal(outside, picker.Filename);
            Assert.Single(picker.SelectedEntries);
            Toggle(".");
            Assert.Equal(new[] { root, a }, picker.SelectedEntries.Select(e => e.Path));
            picker.SelectAll();
            Assert.Equal(new[] { root, child, a, b }, picker.SelectedEntries.Select(e => e.Path));
            picker.ShowTree = false;
            picker.Bounds = new(0,0,500,300);
            picker.Bounds = RectangleF.Empty;
            picker.Bounds = new(0,0,500,300);
            Assert.Equal(4, picker.SelectedEntries.Count);
            picker.Navigate("missing"); Wait(picker, () => !picker.IsBusy);
            Assert.Equal(4, picker.SelectedEntries.Count);
            File.Delete(b);
            picker.Navigate(root); Wait(picker, () => !picker.IsBusy);
            Assert.Equal(new[] { root, child, a }, picker.SelectedEntries.Select(e => e.Path));
            picker.Contents.CurrentItem = picker.Contents.Source.Items[1]; // child, already chosen
            picker.Options = policy with { AllowMultiple = false };
            Assert.Equal(child, Assert.Single(picker.SelectedEntries).Path);
            Assert.Equal("child", picker.Filename);
            picker.Options = policy;
            picker.SelectAll();
            Assert.Throws<ArgumentException>(() => picker.Options = policy with { Mode = FilePickerMode.Save });
            Assert.Equal(policy, picker.Options);
            picker.Options = policy with { EligibleEntries = FileEntryKind.File };
            Assert.Equal(a, Assert.Single(picker.SelectedEntries).Path);
            IReadOnlyList<string>? accepted = null;
            int singles = 0;
            picker.SelectionAccepted += _ => singles++;
            picker.SelectionsAccepted += paths => accepted = paths;
            picker.Accept(); Wait(picker, () => accepted is not null);
            Assert.Equal(new[] { a }, accepted);
            Assert.Equal(0, singles);
            picker.ClearChoices();
            Assert.Empty(picker.SelectedEntries);
            Assert.Single(accepted!);
            picker.SelectAll();
            picker.Navigate(child); Wait(picker, () => !picker.IsBusy);
            Assert.Empty(picker.SelectedEntries);
            Assert.Null(picker.CurrentEntry);

            void Click(PointF point)
            {
                picker.Contents.PointerDown(point, CrystalMouseButton.Left);
                picker.Contents.PointerUp(point, CrystalMouseButton.Left);
            }
            void Toggle(string value)
            {
                picker.Filename = value; picker.CommitFilename(); Wait(picker, () => !picker.IsBusy);
                Assert.Equal("", picker.Filename);
            }
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void DirectoryOnlyOffersCurrentAtRootAndPreservesSingleAcceptance()
    {
        string root = Directory.CreateTempSubdirectory("crystal-picker-directory-").FullName;
        try
        {
            string child = Directory.CreateDirectory(Path.Combine(root, "child")).FullName;
            File.WriteAllText(Path.Combine(root, "file.txt"), "");
            var policy = new FileSelectionOptions(FilePickerMode.Open) { EligibleEntries = FileEntryKind.Directory };
            using var picker = new CrystalFilePicker(new AnsiSkiaRenderer(), root, policy, new RootedFileSystem(root));
            Wait(picker, () => !picker.IsBusy);
            Assert.Equal(2, picker.Contents.Source.Items.Count);
            picker.ShowHidden = true;
            picker.ShowHidden = false;
            picker.Contents.CurrentItem = picker.Contents.Source.Items[0];
            Assert.Equal(".", picker.CurrentEntry?.Name);
            Assert.Equal(root, picker.CurrentEntry?.Path);
            string? accepted = null;
            picker.SelectionAccepted += path => accepted = path;
            picker.Accept(); Wait(picker, () => accepted is not null);
            Assert.Equal(root, accepted);
            picker.Contents.CurrentItem = picker.Contents.Source.Items[1];
            Assert.Equal("child", picker.Filename);
            accepted = null;
            picker.Accept(); Wait(picker, () => accepted is not null);
            Assert.Equal(child, accepted);
            picker.Navigate(child); Wait(picker, () => !picker.IsBusy);
            Assert.Equal(2, picker.Contents.Source.Items.Count);
            Assert.False(((ICrystalListSelectable)picker.Contents.Source.Items[1]).CanChoose);
            accepted = null;
            picker.Accept(); Wait(picker, () => accepted is not null);
            Assert.Equal(child, accepted);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void PendingCollectionAcceptanceCannotSurviveWithdrawalOrChoiceChange()
    {
        string root = Directory.CreateTempSubdirectory("crystal-picker-stale-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(root, "a.png"), "");
            using var picker = new CrystalFilePicker(new AnsiSkiaRenderer(), root,
                new(FilePickerMode.Open) { AllowMultiple = true }, new RootedFileSystem(root));
            picker.Bounds = new(0, 0, 600, 400);
            Wait(picker, () => !picker.IsBusy);
            picker.SelectAll();
            int callbacks = 0;
            picker.SelectionsAccepted += _ => callbacks++;
            // Publication is explicit in Poll, so these invalidations are deterministic even
            // when the background validation completes immediately.
            picker.Accept();
            picker.WithdrawPresentation();
            Wait(picker, () => !picker.IsBusy);
            Assert.Equal(0, callbacks);
            Assert.Single(picker.SelectedEntries);
            picker.Bounds = new(0, 0, 600, 400);
            picker.Accept();
            picker.ClearChoices();
            Wait(picker, () => !picker.IsBusy);
            Assert.Equal(0, callbacks);
            picker.SelectAll();
            picker.Accept();
            picker.KeyDown(KeyCode.Escape, false, false);
            Wait(picker, () => !picker.IsBusy);
            Assert.Equal(0, callbacks);
            picker.Accept();
            Wait(picker, () => callbacks == 1);
        }
        finally { Directory.Delete(root, true); }
    }

    private sealed class RootedFileSystem(string root) : IFileSystem
    {
        private readonly FileSystem actual = new();
        public StringComparer PathComparer => actual.PathComparer;
        public string HomeDirectory => root;
        public string ResolvePath(string path,string basis) => actual.ResolvePath(path,basis);
        public string? GetParent(string path) => PathComparer.Equals(path,root) ? null : actual.GetParent(path);
        public IReadOnlyList<string> GetRoots() => [root];
        public FileSystemEntry? GetEntry(string path) => actual.GetEntry(path);
        public IReadOnlyList<FileSystemEntry> ReadDirectory(string path,CancellationToken token=default) => actual.ReadDirectory(path,token);
    }

    private static void Wait(CrystalFilePicker picker, Func<bool> done)
    {
        Assert.True(SpinWait.SpinUntil(() => { picker.Poll(); return done(); },TimeSpan.FromSeconds(30)));
    }
}
