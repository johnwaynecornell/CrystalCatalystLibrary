# Crystal control extensibility

`CrystalButton` borrows its `CrystalText` and `CrystalImage`. Its constructors establish the available content kinds, and its propositions offer text, image, or combined presentations. `DrawFrame` replaces the frame in the coordinate system of `Bounds`. The button isolates canvas changes made by the delegate. It exposes enabled, hovered, pressed, and keyboard-focus state, so the delegate can draw a circular selector while the existing input router uses the rectangular bounds.

Application state remains authoritative for toggles, play/pause, visibility, lock and exclusive selection. Keep a refresh method callable from both command activation and external state changes. That method can assign `CrystalImage.Image`, update `CrystalText.Text`, or call `CrystalButton.RequestRedraw()` when a frame delegate reads application state. `BoundVar<T>` is optional. Selection groups and per-application activation decisions can stay in the panel.

A same-dimension image replacement preserves its proposition and arranged bounds. Changes to dimensions, scale, text, padding, spacing, or renderer font overrides still expire propositions. Button frame colors, radius, stroke thickness, frame delegate replacement, and enabled state request repaint. Enabled state also affects eligibility through the existing interaction machinery, and cursor providers use their existing cursor notification path. Hosts forward layout and redraw signals through nested bindings using [ICrystalInvalidation](CrystalInvalidation.md). A panel session observes those root signals alongside the panel's own application notifications. A layout notification schedules both negotiation and repaint.

An owned `CrystalImage` disposes its previous image on replacement and the current image on disposal. A borrowing image leaves both with the caller. Keep reusable state icons under the caller's ownership. A button detaches its content subscriptions on disposal, and a host detaches subscriptions on unbind and disposal. Renderer-backed text manages its own glyph context. When supplied a glyph context, text follows its explicit ownership argument. Keep callers' borrowed resources alive until detached.

Custom frame drawing does not add layout-aware button content. For a custom composition with its own proportions, use a layout participant and a host drawing/input binding. The toolbar can compose those hosts alongside ordinary buttons. Generalized button content, persistent button selection, and finer glyph metric versus paint invalidation can be revisited with a concrete consumer.

A future factory or design tool can use the existing constructors, properties, style records, and delegates. A construction method should describe which resources it creates and owns. Preview and source generation should preserve composition order, style overrides, and the boundary between application state and drawing callbacks. Application delegates will need an authoring convention for readable generated source.

Elements with meaningful presentation state can implement the optional
[Crystal state persistence capability](CrystalStatePersist.md).

[CrystalSplitter](CrystalSplitter.md) composes two borrowed panes with
[SplitLayout](SplitLayout.md), custom drawing, and independent divider state.

See [Crystal customization](CrystalCustomization.md) for public authoring APIs and
[Crystal authoring direction](CrystalAuthoringVision.md) for future factories and metadata.
