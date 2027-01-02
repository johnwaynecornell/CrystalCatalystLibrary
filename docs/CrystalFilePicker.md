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
Save preserves the filename draft through directory selection, navigation (including
history, parent, home and tree), refresh, and failed discovery; selecting a file can
populate it. Open clears the draft when moving to a different accepted directory
or selecting a directory, but not when refreshing the same accepted directory.
The editable location text is not used as directory identity.
Hide tree withdraws tree realization, retaining expansion, vertical and horizontal
scroll preferences and split ratio. Each pane independently reserves a horizontal
scrollbar when its logical labels (including the tree indentation) exceed the viewport.
Drag the thumb or use horizontal wheel input; in the focused tree Shift+Left/Right
scrolls horizontally without changing navigation, and in the contents list Left/Right
scrolls horizontally. Widening the pane clamps the scroll offset and removes an
unneeded track. Measurement does not acquire offscreen row presentations.
The contents list expands to the available width. Show hidden applies to both
contents and the directory tree (native hidden attributes and dot-prefixed names).
Explicitly navigated hidden directories and their ancestors remain visible in the tree
while they form the accepted path. Other hidden branches are withdrawn and rediscovered
on expansion when shown again; unaffected occurrences retain their identities. Escape cancels the picker when it receives navigation input.

The composer can configure Tree (connectors, disclosure, styles), Contents (styles),
Splitter (ratio and drawing), Options (mode, extension policy), ShowHidden and
ShowTree. Provide CreateEntryPresentation before initial discovery to replace content
rows with your own acquisition/release contracts. Default width measurement applies
to the built-in rows; a custom presentation composer may set the respective
`Tree.MinimumCrossExtent` and `Contents.MinimumCrossExtent` instead. The navigation object is exposed for
observation; issue requests through picker.Navigate rather than calling its navigation
object directly. Its worker may accept a snapshot before the picker publishes it;
the picker uses the last published snapshot when filtering or accepting.
EntryContextProvider can replace, delegate to StandardEntryContext,
or explicitly decline the contextual offering. Default actions are Open/Select,
Copy path, Copy name, Refresh. No destructive actions are supplied.
The underlying CrystalList gained opt-in plain-row activation and a logical row
context provider; embedded interactive content retains its authority.

## Observe semantic selection and compose a preview

`CurrentEntry` is the current logical contents entry, or null. It is independent
of graphical row realization, the tree's current node, the filename draft,
and `SelectionAccepted`. The synthetic parent row ("..") is a directory entry.
`CurrentEntryChanged` fires once when the semantic value changes (record equality),
after contents and selection publication on the owning UI thread. Mouse, keyboard
and programmatic `Contents.CurrentItem` changes share this route. Selection survives
same-directory refresh and filtering when the entry remains unchanged and eligible;
a different directory or removal of the entry withdraws it. Hiding the tree does
not withdraw contents selection. Read the property initially as well as subscribing;
unsubscribe when withdrawing your observer and cancel any preview work before disposal.

The Showcase displays current-entry information without reading a file. An
application can instead create its own preview beside the picker, using its own
decoder, scheduling and resource ownership policies. For example, the notification
can capture the entry and enqueue background work:

```csharp
picker.CurrentEntryChanged += OnEntryChanged;
OnEntryChanged();

void OnEntryChanged()
{
    // Composer-owned function: cancels/invalidates the previous request,
    // withdraws its preview, and schedules a fresh request only for files.
    RequestPreview(picker.CurrentEntry is { IsDirectory: false } file ? file.Path : null);
}
```

`RequestPreview` is application code, not a picker method. Assign a fresh generation
to every request, including null, and use cancellation where supported. Read and
decode off the UI thread, capture failures, and publish on the UI thread only
if the request still owns the latest generation and the observer has not been
withdrawn. Dispose rejected results and replaced preview resources. A file can
change while selected: request an explicit refresh if the preview needs to reflect
file content changes without a semantic entry change. Never treat a preview as
Open/Save acceptance.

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

## Selection semantics and composer authority

Navigation is the accepted directory snapshot; inspection is `CurrentEntry`;
choice is `SelectedEntries`; acceptance is an independently validated path
result. The picker owns its contents selection policy — compose with
`Contents.CurrentItem`, `Contents.ToggleChoose`, `SelectAll()` and
`ClearChoices()` rather than replacing `Contents.Selection`.

```csharp
var directoryPicker = new CrystalFilePicker(renderer, home,
    new(FilePickerMode.Open) { EligibleEntries = FileEntryKind.Directory });
directoryPicker.SelectionAccepted += path => OpenWorkspace(path);

var images = new CrystalFilePicker(renderer, home,
    new(FilePickerMode.Open, [".png", ".jpg"]) { AllowMultiple = true });
images.SelectionsAccepted += paths => ImportImages(paths);
```

Single selection retains the legacy path event, filename entry and Save
policy. Directory eligibility adds a synthetic `.` row (including at a
root); it represents the accepted directory, not an ordinary enumeration
entry. `..` is navigation-only. Double-click or Enter navigates child
directories; choose them by single-click in single mode or by checking
their choice indicator in multiple mode. A blank single-directory filename
with no chosen candidate means the current directory. Mixed and multiple
modes have no implicit current-directory acceptance.

Multiple Open uses the list's logical selection policy. Inspect by clicking
a row, or move with Up/Down; click the checkbox, press Space, use Select all
or Clear choices, or use contextual Choose/Unchoose. Ctrl-click either the
row body or checkbox to toggle an eligible item. Shift-click replaces choices
with the eligible inclusive range from the last unmodified or Ctrl-clicked
eligible row (or previous eligible current entry if no anchor exists).
Ctrl+Shift-click adds that range without withdrawing earlier choices. The
anchor uses logical identity and survives scrolling; ineligible rows are
skipped. Modified clicks never activate a directory. A filename commit
(Enter, or `CommitFilename()`) toggles an eligible *visible local row* and
clears the editor; invalid/ineligible input remains available to correct.
Other directories are not a selection basket. The main Open button accepts
the checked collection in display order and fires only the plural event.
It does not commit a pending filename draft. A custom contents presentation
in multiple mode should leave the first 20 pixels for the choice indicator.

Observe `SelectedEntriesChanged` independently of `CurrentEntryChanged`.
Choice is logical, independent of acquisition, scrolling or tree visibility.
Refresh retains surviving eligible paths; filtering/hidden changes withdraw
ineligible or removed paths; successful directory changes clear choices,
failed navigation retains them. Changing options rejects invalid combinations
before updating state and reconciles existing choices; reduction to single
choice prefers the current chosen item, then display order. Selection options
are semantic values; supply a new options record rather than mutating the
underlying extension collection. Use `WithdrawPresentation()` (also invoked
by assigning empty Bounds) when retaining a picker offscreen. Withdrawal,
cancellation, changed draft/choice/options/navigation, and disposal invalidate
pending acceptance; no native OS I/O interruption is promised. The owner
retains responsibility for actual I/O and format validation.

### Smoke: Wayland and Windows

Cycle the Showcase policies: Open file, Open files, Select directory, Select
directories, Select objects, Save file. Verify dot/root and parent rows,
checkbox and Space behavior, current entry separate from choice, Select all
and Clear, repeated filename toggling, invalid draft retention, failed and
successful navigation, refresh after removing a chosen entry, hidden toggle,
tree hide/show and both horizontal scrollbars. Narrow a multiple policy to
single and confirm the remaining choice. Accept and cancel; verify event
cardinality and deterministic display order. Scroll away from chosen rows
and return. Ctrl-click choices on the row body, Shift-click a range,
shrink the range, and Ctrl+Shift-click to add a range. Try a range across
the navigation-only parent row, and verify modifier release and focus loss.
Ctrl+A in either text editor remains a text shortcut.
