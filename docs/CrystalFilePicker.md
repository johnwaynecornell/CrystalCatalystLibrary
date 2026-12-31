# CrystalFilePicker — constructive navigation

CrystalFilePicker is an embedded `ICrystalSkia` and layout participant. It owns
a FileSystemNavigation, lazy directory forest, CrystalTree, CrystalList,
CrystalSplitter and text editors. It borrows IFileSystem and AnsiSkiaRenderer.
It has no knowledge of an application document or file format.

```csharp
using CrystalSkia.net;
using JWCEssentials.net.FileSystems;

var picker = new CrystalFilePicker(renderer, new FileSystem().HomeDirectory,
    new(FilePickerMode.Open, [".png", ".svg"]),
    copyText: services.WriteClipboard, readText: services.ReadClipboard);
picker.SelectionAccepted += path => OpenDocument(path);
picker.Cancelled += () => WithdrawPicker();
host.Bind(picker.Layout, picker);
// Include picker.Layout in the parent's layout plan.
// Withdraw interaction before disposing picker; renderer and services remain borrowed.
```

The picker polls its latest tasks on OnIdle; headless composers may call Poll on
the owning thread. Navigate, Go, Back, Forward, Up, Refresh and Home operate on
accepted directory semantics. The path field is an independent draft. The directory
tree discovers only expanded branches and the accepted ancestor chain. Actual roots
form a forest; Home is a shortcut and an explicitly accepted UNC root may join the
forest. Links/junctions are navigable explicitly but are not automatically expandable.
Discovery failure is reported rather than represented as an empty directory.
Collapse preserves discovered children. Refresh reconciles current-directory children;
lexical path identity retains unchanged occurrences. Failed discovery can be retried
by collapsing/re-expanding. This is not a filesystem watcher.

Contents rows show directories (including parent) independently of file filters.
Select a file to populate the filename; Enter or a double click on a plain list row
activates. Directory activation navigates; Open accepts eligible files, Save proposes
a destination without creating it. Edit filename or a full path, then Open/Save.
Hide tree withdraws tree realization, retaining expansion, scroll and split ratio.
The contents list expands to the available width. Show hidden applies to contents.
Tree discovery includes hidden directory ancestors so explicitly entered hidden paths
remain navigable. Escape cancels the picker when it receives navigation input.

The composer can configure Tree (connectors, disclosure, styles), Contents (styles),
Splitter (ratio and drawing), Options (mode, extension policy), ShowHidden and
ShowTree. Provide CreateEntryPresentation before initial discovery to replace content
rows with your own acquisition/release contracts. The navigation object is exposed for
observation; issue requests through picker.Navigate rather than calling its navigation
object directly. EntryContextProvider can replace, delegate to StandardEntryContext,
or explicitly decline the contextual offering. Default actions are Open/Select,
Copy path, Copy name, Refresh. No destructive actions are supplied.
The underlying CrystalList gained opt-in plain-row activation and a logical row
context provider; embedded interactive content retains its authority.

## Smoke: Wayland and Windows

In CrystalUIShowcase, cycle to the filesystem page. Navigate a directory with spaces
and Unicode, select a file, filter, toggle hidden, enter a missing location (accepted
location must remain), go Back/Forward and Refresh. Expand many directories, scroll
deeply, hide the tree, navigate and restore; contents remain usable and splitter
retains its ratio. Double click folders; use Enter, Tab and contextual copy.
Try a drive or explicit UNC location on Windows, a link cycle on Linux, and close
during pending discovery. Switch Open/Save and check that a proposed new path does
not create a file and an existing Save destination is rejected. Resize narrowly.
No native file-dialog dependency is required.

See [Crystal Object Experience](CrystalObjectExperience.md) and the CrystalTree
and CrystalList guides. Future stylization can improve the entry glyphs, filename
and type/filter labels, history button state and modal affordances. Directory
creation, destructive commands and a full filesystem watcher are deliberately deferred.
