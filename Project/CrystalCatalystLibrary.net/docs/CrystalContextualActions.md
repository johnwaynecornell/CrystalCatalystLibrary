# Crystal contextual actions

A practical exercise of [Crystal Object Experience](../../../docs/CrystalObjectExperience.md):
capabilities are offered, authority is delegated, composition determines behavior.

## Construction

A text editor needs no menu service and defaults to no contextual presentation.
The composer can attach one using a local callback. The renderer owns its cached font;
the menu borrows it and any optional glyph images.

```csharp
var editor = new CrystalTextEditor(RectangleF.Empty, renderer);
var font = renderer.GetFont(renderer.GetTypeface(renderer.FontFamily), 14, false, false);

// Supply existing application clipboard policy.
editor.WriteClipboardText = services.WriteClipboard;
if (services.ReadClipboard is { } read)
    editor.RequestClipboardText = () =>
    {
        if (editor.IsFocused && read() is { } value)
            editor.Paste(value.Replace("\r", "").Replace("\n", "").Replace("\0", ""));
    };
editor.ClipboardTextAvailable = () =>
    CrystalContextMenu.HasPlainText(services.DiscoverClipboardFormats());

// Standard offering.
editor.ContextMenuProvider = (field, location) =>
    CrystalContextMenu.Text(field, location, font);

// Specialize without changing the editor or standard capabilities.
editor.ContextMenuProvider = (field, location) =>
    CrystalContextMenu.Create(location ?? new PointF(0, field.Bounds.Height),
        "Text tools", CrystalContextMenu.TextActions(field).Concat(
            [new CrystalContextAction("Insert title", () => field.Paste("NewAge"),
                () => !field.IsReadOnly) { SeparatorBefore = true }]),
        font, new CrystalCommandMenuStyle { Highlight = SKColors.Teal });

// Decline, including when replacing a previously supplied offering.
editor.ContextMenuProvider = null;
```

In a multiline composer, preserve line breaks in the paste policy. The
existing Paste/TextInput methods validate editor text. A format listing is
only a hint, not validation of clipboard bytes; null means the discovery
service was unavailable, not necessarily an empty clipboard.

For direct construction, a request can specify any ICrystalSkia presentation,
not just the command menu. Use the passed popup host to accept or cancel it.

```csharp
editor.ContextMenuProvider = (field, point) =>
    new CrystalContextRequest(point ?? new PointF(0, field.Bounds.Height), popup =>
    {
        var content = new CrystalTextPopup("Composer-defined content", renderer,
            buttons: [new("Close", popup.Cancel)]);
        return new CrystalContextPresentation(content);
    });
```

CrystalContextAction contains the label, action, live availability predicate,
optional shortcut description, borrowed glyph image, and separator hint. The
menu builds a snapshot of available actions at invocation. Activation rechecks
the predicate, dismisses first, then calls the same editing or semantic operation
used elsewhere. The disabled presentation is not the only enforcement of
read-only state or validation. The caller owns the action policy. No undo or
redo is manufactured.

The existing CrystalCommandMenu remains usable independently. Its optional
style controls background, border, highlight, disabled and shortcut colors,
row/header dimensions, padding, radius and glyph dimensions. The supplied
font controls face and size. Optional glyph images may be borrowed from
existing realizations; keep them alive until dismissal.

## Routing, position and lifetime

ICrystalContextTarget is an optional local routing capability, not a universal
object/action interface. A point is local to the target; null means keyboard
invocation on the focused route. CrystalLayoutHost and CrystalList reuse
their existing hit-testing, clipping, focus and active/realized target paths.
The most specific target wins. A layout host can supply its own
ContextMenuProvider as a fallback when a child declines. Splitters and tabs
continue through their existing hosts. A composer-owned popup wrapper can
forward the request through CrystalPopupHost.GetContextRequest with its
coordinate conversion, as with ordinary input.

CrystalPanelWindow uses one CrystalContextualPopup per managed session.
Right-click constructs on press, with no competing underlying press or release;
Menu and Shift+F10 request the focused element. The invoking editor gains
focus but right-click deliberately preserves both selection and caret, inside
**and outside** its selection. No semantic edit or draft commit is initiated.
The keyboard anchor is the editor's lower-left edge. The menu owns subsequent
pointer and keyboard routing (arrows, Enter, Escape). An outside press or
second right-click dismisses without clicking through. A subsequent gesture
can invoke a different target. Window resize, layout invalidation and focus
loss dismiss the presentation instead of moving stale geometry. In constrained
surfaces the menu scales uniformly and clamps to the available bounds.

The invoking focus path stays in place while the overlay has input authority.
This preserves focus-dependent clipboard callbacks and selection. The
underlying application accelerators do not receive menu keys or text while
the overlay is open. Focus loss still follows the normal window policy.
Manual hosts can use the public CrystalContextualPopup and translate request
anchors to their containing surface; forward modal input before underlying
dispatch, refresh on layout changes, and close on focus loss/teardown.

A request carries a deferred creation callback and optional validity predicate;
the routing path extends that predicate with active child/realization membership
and bounds. Before each input, draw and idle it is revalidated. A removed or
disabled target cannot have its stale action invoked; the overlay withdraws
on layout invalidation or at the next reconciliation after a list realization
changes. CrystalContextPresentation.Release is optional and runs once
after the popup removes its content from interaction. Supply it for owned
content or acquired resources; borrowed fonts, glyphs and semantic objects are
not disposed by the popup. A constructor that fails before returning its lease
must clean up its own resources. Dispose the overlay before disposing its
composer-owned resources. No persistent menu instances or global registry are
required. A custom popup is responsible for measuring/reflowing its own content
if its allocated bounds differ from its natural size.

## Showcase specimen

![Headless Crystal UI Showcase with selected text and the standard attached contextual menu](images/CrystalContextShowcase.png)

The snapshot is rendered by the managed Showcase regression test (1120 × 760),
rather than captured from a native window. To reproduce it, set
CRYSTAL_CONTEXT_SCREENSHOT to a writable PNG path and run the
ShowcaseContextPageDrawsAtWideAndConstrainedSizes test.

## Smoke (Wayland and Windows)

- Showcase: switch page twice; select text and right-click inside/outside it.
  Copy, cut, paste, delete and select-all agree with Ctrl shortcuts. Test an
  image-only clipboard and a readable Unicode text clipboard. Read-only can
  copy but not mutate. The specialized menu adds a command and different
  colors; the fourth editor deliberately has none.
- Menu key and Shift+F10, arrow navigation, Enter, Escape, outside-click,
  repeated invocation, window-edge placement and resize with the menu open.
- Switch pages/close while open; verify no stale invocation or exceptions.
- Open ImageLab, try path fields, typography/SVG text and numeric drafts; open
  the palette menu on its strip, and a document header menu.
- See the ImageLab README for validated interchange and discard scenarios.

Automated tests exercise managed input, focus, release, action state,
realization withdrawal, placement and headless drawing. Native interactive
verification on both platforms remains a separate maintainer smoke.
