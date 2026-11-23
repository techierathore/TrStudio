# Vendored scripts

- `floating-ui.core.umd.min.js` — @floating-ui/core 1.5.0, MIT, from cdn.jsdelivr.net (23 Nov 2026).
- `floating-ui.dom.umd.min.js` — @floating-ui/dom 1.5.3, MIT, the version TrBlazeUI's positioning loads.

TrBlazeUI uses `window.FloatingUIDOM` when a page sets it, before trying its CDN. TrStudio sets it from
these files through `../zoom-aware-popups.js`, so the desktop app works offline and its popups land in
the right place under the Mac app's CSS zoom (owner run of 22 Nov 2026, point 4).
