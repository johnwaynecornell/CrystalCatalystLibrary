# CrystalTabs

Public namespace `CrystalSkia.net`, assembly `CrystalSkia.net.dll`.
The control presents logical items, not application documents.

## Contracts and realization

- `ICrystalTabItem` is a persistent, reference-unique identity. Its
  `HeaderLayout` and `HeaderLayoutChanged` are logical and available even when
  invisible. Its independent Acquire/Release pairs supply headers and content.
- Both pairs use the existing CrystalSkia `CrystalPresentation` descriptor
  (layout, optional drawing delegate, interaction target, invalidation source).
  No control base class or new descriptor hierarchy is required.
- `CrystalTabItem` implements the contract with delegates; `Borrow` is convenient
  for author-owned presentations or layout hosts. Borrowing does not transfer
  disposal responsibility. The author must not bind the same interactive
  presentation simultaneously elsewhere.
- `ICrystalTabSource` provides ordered items and collection notifications;
  `CrystalTabSource` provides Add/Insert/Remove/Move/Clear with reference identity.
- `CrystalTabs.Host` is the bindable CrystalLayoutHost. Bind it as a child of
  an existing host, then dispose the tab control when finished.

The header strip adapts logical tabs into CrystalList items, using
LinearCollectionLayout for variable extent, visibility reconciliation, clipping,
scrollbar, nested input and layout/invalidation withdrawal. The selected content
is bound separately to a CrystalLayoutHost; inactive content is neither acquired
nor asked for layout. Selection repaint does not reconstruct surviving headers.
Withdrawal cancels interaction and unbinds invalidation before release.
The item decides whether release disposes a presentation or caches it.
Source membership and underlying author resources are not owned by CrystalTabs.

Acquisition failure is reported through PresentationFailed. A failed content
acquisition leaves the target selected with an empty body; Select again retries.
Failed headers use an empty fallback and retry on subsequent realization.
Successful acquisitions have matching releases during normal withdrawal and
shutdown. Application callbacks should be nonthrowing (in particular release and
notification handlers); layout suggestion/drawing must be free of collection
mutations, following existing CrystalLayout conventions. Source and selection
notifications during reconciliation queue another pass; they must converge.
All interactions and mutations are on the UI thread.

## Selection and layout policy

The first item is selected automatically; an existing selection remains by
reference across moves, additions and removal of other items. Removing the
selected item selects its successor at the old position, or the previous item
when the removed item was last. Empty means no selection. Select(item) requires
membership; SelectRelative(delta) wraps. Re-selecting the same successfully
realized item does not release/reacquire it.

Top, bottom, left and right use a single scrollable strip. HeaderExtent is
the desired **usable cross-axis extent** (height for top/bottom, width for
left/right), exclusive of CrystalList padding and scrollbar allowance.
Null uses 38 or 172 respectively. The list supplies its actual two-sided
padding and full possible scrollbar extent; the outer strip defaults to
54 or 188 pixels with the default style. The scrollbar itself is still
reserved and drawn only by CrystalList when needed. Budgeting for it keeps
fixed-size headers feasible and the content boundary stable when overflow
begins or ends. Without overflow the extra space is available to the headers.
Set HeaderExtent to a larger positive finite value for taller/wider fixed
headers; changing it or HeaderStyle padding invalidates parent layout.
The outer strip remains capped at half the available cross axis, so a small
window may still make fixed headers unfulfillable. Empty sources use no
strip; the remaining rectangle is negotiated with the selected content alone.
Selection and resizing reveal the selected header when space permits. Manual
scrolling can temporarily hide it. Header layouts may use different extents;
the author supplies meaningful partial offers for constrained space.
No wrapping, compression policy or overflow menu is provided.

The list routes nested controls before its own selection behavior. A passive
header selects on ordinary list selection input. For interactive composite
headers, the author explicitly wires selection affordances, so a close button
can request closing without selecting the tab. CrystalTabs does not remove a
document in response to a close request. The application owns that policy.
The list provides its normal focused navigation behavior; a consumer can
call SelectRelative for global shortcuts and implement its own close command. Switching content withdraws
its interaction state rather than transferring focus to an unrelated control.

HeaderStyle, ScrollBarStyle, DrawHeaderBackground and DrawHeaderOverlay use
existing CrystalList visual state (chosen, current/focus, hover), while
ContentBackground controls the separate body. Authors can acquire arbitrary
header compositions, such as a title button and an independent close button. Per-tab disabled selection is not implemented in this milestone.

## Construction

```csharp
var source = new CrystalTabSource();
using var tabs = new CrystalTabs(source);
// A consumer owns the borrowed CrystalLayoutHosts.
var item = CrystalTabItem.Borrow(header.Layout, header, content);
source.Add(item);
tabs.Select(item);
// Bind tabs.Host into a parent host, then unbind before disposing tabs.
```

See [CrystalUIShowcase](../CrystalUIShowcase/README.md) for complete acquired
header and content examples and live acquisition/release counters.
Persistent selection IDs and session serialization are consumer policy;
runtime reference identity must not be persisted as a collection index.
Future work may refine strip sizing, focus traversal and failure visualization.
