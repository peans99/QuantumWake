# Dashboard identity

The dashboard's pages are styled by `web/app.css`. The shared header and
page framing use `web/console.css`, along with the Flight record on Now.

1.2.18 restyled every page as a charcoal "spacecraft console". Nicolas
preferred the previous pages and asked to keep the top menu with its
symbols, so 1.2.19 put the pages back and kept the header. The Flight record
uses session history for its chart and carries its mixed-case typography
into workspace headings. The existing cyan navigation and the ship wakes
remain part of that framing.

The chart groups recorded in-game time by the local day each session
started. The current day and the preceding days form a single view of your
recent record. A session spanning midnight belongs to its start day because
the summary carries one in-game duration for the session.

## What the header keeps

- A nameplate row (mark, name, live status, search) above the navigation row.
- The navigation symbols from `PAGE_GLYPHS` beside each menu name.
- A cyan mark under the page you are on, the same cyan as the pages. 1.2.19
  briefly kept 1.2.18's orange there; Nicolas asked for the cyan back. The
  header's other colours (warm-white type, slate rules) are scoped to
  `.topbar` so they stay in the header.
- In a narrow window the navigation wraps onto more lines instead of
  scrolling sideways, and `initNavigationMenuBounds` in `app.js` moves each
  dropdown so it stays inside the window. A scroller would cut the dropdowns
  off and hide keyboard-focused menu items.
- The header is two rows, so the flight line, the context rail and the Stream
  Deck summary stick under `--console-header` rather than app.css's fixed
  offsets. `syncNavigationHeader` measures the real height when the navigation
  wraps.

Everything is scoped to `body:not(.overlay)`: the in-game overlay and the
Cockpit HUD are not touched.

## Checking changes

Render the actual application with isolated data, following
`run-quantumwake`. Check a wide window and a narrow one (the navigation
wraps), open a menu with the keyboard, and check that the flight line sits
directly under the header rather than behind it.
