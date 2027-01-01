# Crystal application consumption audit — January 2027

This is a practical companion to [Crystal Object Experience](CrystalObjectExperience.md), not
a revision of its principles. The recommendation is to bind actual interaction targets,
supply contextual fulfillment where it is meaningful, and preserve the owner's semantic
and resource policies.

## Application inventory

| Application | Decision |
| --- | --- |
| [CrystalTextEditorDemo](../Project/CrystalCatalystLibrary.net/CrystalTextEditorDemo/README.md) | Direct editor binding, inherited text context, replacement withdrawal and paste safety. |
| [ConstructorTransformDemo](../Project/CrystalCatalystLibrary.net/ConstructorTransformDemo/README.md) | Direct editor presentations, inherited text context, retained transform and appearance delegates. |
| [CrystalTestExplorer](../Project/CrystalCatalystLibrary.net/CrystalTestExplorer/README.md) | Direct editors retained; shared text contexts, row-specific run/choice/identifier/CLI actions. |
| [CrystalListDemo](../Project/CrystalCatalystLibrary.net/CrystalListDemo/README.md) | Inherited contexts for borrowed and acquired editors; logical test actions independently of current inspection. |
| [CrystalClipboardDemo](../Project/CrystalCatalystLibrary.net/CrystalClipboardDemo/README.md) | Shared ordinary editor context, preserved explicit typed clipboard actions. |
| [CrystalSplitterDemo](../Project/CrystalCatalystLibrary.net/CrystalSplitterDemo/README.md) | Additional obsolete editor adapter removed; inherited context in editable and read-only panes. |
| SlideScramble | Retain the specialized filename editor and existing recording/challenge catalog workflow. It already registers the actual editor with its own interaction router, and session names are deliberately basenames, not arbitrary file paths. Its custom input, modal menu, and animation routing would need deliberate integration of contextual ownership rather than a new parallel popup. No session policy changes here. |
| CrystalUIShowcase | Retain its existing standard, specialized, read-only and declined context specimens, tree, picker and parameter editors. Use as the canonical comparison. |
| CrystalButtonDemo, CrystalToolBarDemo, CrystalCursorDemo, CrystalLayoutDemo | Preserve purpose-specific button, toolbar, cursor and layout specimens; no application text context requirement. |
| AudioStreamingDemo, TestWindow, MessageWindow, OpenGLCrystalTest (including Ribbon and Texture), SvgIconAnimation | Retain purpose-specific native, rendering and animation demonstrations; do not force adoption of higher-level panel or parameter contracts. |
| CrystalImageLab (NewLib) | Reference consumer already uses contextual and picker infrastructure. No coordinated application change needed here. |

## Constructive binding and lifetime

A compositor can retain a stable layout slot while replacing the presentation:

```csharp
host.ContextFallbackProvider = (target, position) =>
    target is CrystalTextEditor editor
        ? CrystalContextMenu.Text(editor, position, editor.Font)
        : null;

var presentation = CrystalPresentation.ForEditor(editor);
host.Bind(presentation.Layout, presentation.Draw, presentation.Target,
    presentation.Invalidation);
```

This leaves an editor free to specialize locally or decline inherited fulfillment
with `AllowContextFallback = false`. No global default has been installed. A host
can also supply object-specific menus for logical rows without affecting the editors
within them. The [contextual actions guide](../Project/CrystalCatalystLibrary.net/docs/CrystalContextualActions.md)
describes precedence and lifetimes.

When replacing a presentation, withdraw the old interaction (unbind or remove it
from its collection) before releasing owned resources. Do not retain a menu or
capture a disposable editor in an unrelated long-lived service. The popup validates
its route and lease before invocation; application actions validate current semantic
identity and conditions as well.

`CrystalTextEditor.FocusVersion` exposes a monotonic focus-transition revision
(previously tracked by several adapters). Capture it with text and caret/selection
before entering a potentially reentrant clipboard read; reject the result if the
destination, focus revision or snapshot changed. This is not a new focus manager or
a general version of the editor's semantic value. `CrystalList.ItemBounds(item)`
exposes the already-computed allocation in list-local viewport coordinates; offscreen
allocations may extend outside the viewport. It does not acquire a presentation and
returns empty if the item has no allocation. The row context can anchor a keyboard
request to that allocation after reveal.

## Future picker consumption (not implemented)

- **CrystalTestExplorer**: optional directory selection should return the accepted
  directory itself, preserve explicit path entry, and allow the application to
  validate the configured NewAge root (registration and dispatcher presence).
  Directory acceptance is not file Open or Save; no dummy filename.
- **CrystalImageLab**: optional multiple existing-file selection would allow batch
  image import into independent image tabs. Preserve explicit image eligibility,
  per-file errors, stable result order, and ownership. An individual SVG, palette
  or operation preset is still independently meaningful; single-selection remains
  the natural default. Directory selection may be useful for a future batch export
  target, but should not replace single PNG Save or weaken no-overwrite.
- **SlideScramble**: potential browse of a session or challenge is single-file
  acceptance, but would require deliberate catalog and destination decisions.
  Its existing recording destination is not a directory-picker workaround.
- **CrystalClipboardDemo**: a future file-list clipboard specimen could consume
  explicit multiple files; clipboard transport should not own selection semantics.

For multiple selection, distinguish current navigation/preview entry from chosen
entries and acceptance; specify behavior when filters or directories change, and
whether selection may span directories. Cancellation has no read/write side effects.
For directory selection, distinguish selecting an eligible directory from navigating
into it. Both are optional composer policies. Preserve existing single-file contracts.

## Findings for the customization audit

| Offering | Existing seam and next investigation |
| --- | --- |
| CrystalButton | `DrawFrame` replaces its default frame; `DrawDefaultFrame` is private. TestExplorer and ListDemo recreate a circle and focus outline. Investigate reusable default frame and geometry so layering marching ants does not duplicate interaction appearance. |
| CrystalTextEditor | Padding, colors, `DrawCaret` with insertion and line geometry, regional cursors and scrollbar style are useful. Background/frame drawing is built into OnDraw; examine a composition-friendly seam and explicit content/viewport geometry. |
| CrystalScrollBar | Style Draw receives track/thumb and interaction state. Examine optional default draw reuse and clipping, particularly in splitter specimens. |
| CrystalList | Frame, item background/decoration/overlay and unfulfilled drawing are separate. Selection is logical. ItemBounds now permits read-only allocation queries; review whether remaining default drawing and viewport geometry should be reusable. |
| CrystalTree | Existing disclosure and connector drawing, indentation and row coordinates preserve occurrence identity. Review default-decoration reuse, especially offscreen continuation and variable heights. |
| CrystalSplitter | DrawFrame, DrawDivider, public DividerBounds and style are useful; check layering rather than replacement and accessible separator geometry. |
| CrystalSlider | Existing style controls bounded projection appearance; investigate custom track/thumb drawing without changing authoritative values or extended-range indication. |
| CrystalTabs | Header style and background/overlay delegate to list; review tab border/close geometry, active vs focus distinction and default header reuse. |
| Context menus / popup | The composer can replace the menu and supply styles; investigate individual row/frame/default rendering and popup clipping/layout instead of redesigning the popup transport. |
| Invalidation and animation | Keep layout vs redraw distinct. Review efficient visual-only invalidation for animation; shutdown, withdrawal and resource ownership still apply. |

These are observations and questions for the next audit, not new styling contracts.
No Ion redesign, global context default, appearance framework or Factory required.

## Maintainer smoke (Wayland and Windows)

Build managed CrystalCatalystLibrary in the configured NewAge lane, then run the
registered tests. Native binaries must already match the workspace. No native change
or new manifest/native dependency is introduced.

1. TextEditorDemo: right-click inside and outside a selection; try Menu and Shift+F10.
   Test Cut/Copy/Paste/Delete/Select all and read-only Copy. F5 captures, F7 replaces;
   restored selection, scroll, wrapping, caret, padding and regional cursor should
   remain functional. Shift+F10 should open a menu, unmodified F10 changes cursors.
2. ConstructorTransformDemo: use delegated transforms, Unicode input and clipboard;
   verify direct focus in each pane, narrow/wide layout and context opening/dismissal.
3. TestExplorer: use workspace/search contexts and copy from details/output. Right-click
   an inventory label or use keyboard context on a focused row. Copy the dispatcher
   invocation and compare against the selected registration; choose/unchoose and run
   this suite; verify Run is disabled during an active operation or for ineligible
   tests. Change filters, configuration, refresh and close with a menu open.
4. ListDemo: open contexts in Borrowed and Editors. Withdraw a realized row by
   scrolling or switching scene; stale menu actions must not execute. Reacquire
   and check retained text and selection. Inventory: invoke on a test other than the
   previous current item, filter/reorder/remove, and inspect the chosen count.
5. ClipboardDemo: plain Unicode editing and typed JSON/markup/image operations;
   verify format-specific buttons still work independently of plain text context.
6. SplitterDemo: editable and read-only nested panes, divider changes, scenario and
   replacement changes with focus, context or pointer capture active.
7. Showcase: standard, specialized, read-only and declined contexts still behave
   independently; check the tree and file picker at narrow and wide layouts.
8. SlideScramble: existing filename editing, recording/playback, board and lens
   clipboard, animation and cancellation remain unchanged.

Headless tests cannot substitute for native focus, clipboard or menu smoke.
