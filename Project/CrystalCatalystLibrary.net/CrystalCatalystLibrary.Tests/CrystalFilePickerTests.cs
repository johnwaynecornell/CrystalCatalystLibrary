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
        Assert.True(SpinWait.SpinUntil(() => { picker.Poll(); return done(); },TimeSpan.FromSeconds(10)));
    }
}
