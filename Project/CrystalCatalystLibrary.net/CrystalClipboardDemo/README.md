# Crystal Clipboard Demo

Typed clipboard workbench: discover advertised formats, read and offer typed text,
exchange images and exercise developer-defined MIME representations. Launch
`CrystalClipboardDemo` from a configured NewAge workspace after the managed build.

Ordinary right-click or Menu / Shift+F10 in text editors delegates to the same
standard editing commands as Ctrl+C, Ctrl+X and Ctrl+V. This plain-text interaction
is distinct from the visible typed Read and Write actions, which retain their
existing explicit format policies. Paste availability uses clipboard discovery;
a result returning after an intervening selection or focus change is discarded.

Smoke: exchange plain Unicode text, copy selected JSON as text, offer a typed
specimen through its explicit action, discover the offered formats and read it
back. Verify that ordinary paste is disabled for an image-only clipboard and that
the image exchange continues to work.

See [Crystal contextual actions](../docs/CrystalContextualActions.md).
