/* A panel's sums (1.4.88): the widgets in one Cockpit window, each in a box on
   a grid, and what becomes of the boxes when one is dropped, moved or sized.

   The grid is a share of the window, never pixels, so a window sized on the
   desk takes its widgets along. Shared by the page that draws a panel
   (display-panel.js) and the one that builds it (cockpit.js), so the two
   cannot disagree about where a thing is; the desktop app keeps the same rules
   for what it saves (PanelCells.cs), and a test holds the numbers equal.

   A cell is { widget, x, y, w, h }, in grid units. `widget` is a telemetry
   widget's plain id, or `key:` and a Stream Deck command's id for a key from
   the Actions page (1.4.89: "we need to bring the action button also to it",
   Nicolas, 2027-01-01). Any other id with a word in front is a later
   version's: kept with its place, and nothing here looks into one.
   No two cells overlap and none is in a panel twice, in and out of every
   function here. Each takes a
   list and answers with a new one, or null when what was asked cannot be done,
   which is how the page knows to say so. Needs display-core.js for the names. */
'use strict';
window.QwPanel = (() => {
  const GRID = { columns: 24, rows: 24, minW: 3, minH: 2 };
  const MOST = 48, MAX_ID = 128;
  const clamp = (n, low, high) => Math.min(high, Math.max(low, n));
  const overlap = (a, b) => a.x < b.x + b.w && b.x < a.x + a.w && a.y < b.y + b.h && b.y < a.y + a.h;
  const inside = (c, x, y) => x >= c.x && y >= c.y && x < c.x + c.w && y < c.y + c.h;
  const named = id => typeof id === 'string' && id.length > 0 && id.length <= MAX_ID && id !== 'full' && id !== 'panel' && !/[\u0000-\u001f\u007f-\u009f]/.test(id);
  /* A key's cell: `key:` and the command's id, as /api/streamdeck names it. */
  const KEY = 'key:';
  const keyOf = id => (typeof id === 'string' && id.startsWith(KEY) && id.length > KEY.length ? id.slice(KEY.length) : null);
  const keyId = command => KEY + command;
  /* What a key opens at: a finger's width and a little, as on the Actions page. */
  const KEY_SIZE = { w: 112, h: 92 };
  const kept = c => {
    const w = clamp(c.w, GRID.minW, GRID.columns), h = clamp(c.h, GRID.minH, GRID.rows);
    return { widget: c.widget, x: clamp(c.x, 0, GRID.columns - w), y: clamp(c.y, 0, GRID.rows - h), w, h };
  };

  /* A list from an address, an answer or a message: what does not fit is moved
     inside, what cannot be used is left out. */
  function tidy(list) {
    const out = [];
    for (const c of Array.isArray(list) ? list : []) {
      if (out.length === MOST) break;
      if (!c || !named(c.widget) || ![c.x, c.y, c.w, c.h].every(Number.isInteger) || out.some(o => o.widget === c.widget)) continue;
      const put = kept(c);
      if (!out.some(o => overlap(o, put))) out.push(put);
    }
    return out;
  }
  /* For an address and for comparing. An id may have anything in it, so all
     but the plain letters are written as ~ and their number. */
  const toText = cells => cells.map(c => [c.widget.replace(/[^A-Za-z0-9:-]/g, ch => `~${ch.charCodeAt(0).toString(16).padStart(4, '0')}`), c.x, c.y, c.w, c.h].join('.')).join('_');
  const fromText = text => tidy(String(text || '').split('_').map(part => {
    const [widget, ...n] = part.split('.');
    const [x, y, w, h] = n.map(v => (/^\d+$/.test(v) ? Number(v) : NaN));
    return { widget: widget.replace(/~([0-9a-f]{4})/g, (all, n) => String.fromCharCode(parseInt(n, 16))), x, y, w, h };
  }));

  /* A widget at the size it opens at in a window of its own, in a window of
     `size` CSS pixels. */
  function span(id, size) {
    const w = keyOf(id) ? KEY_SIZE : QwDisplay.widgetNamed(id) || { w: 120, h: 90 };
    return { w: clamp(Math.round(w.w * GRID.columns / size.w), GRID.minW, GRID.columns), h: clamp(Math.round(w.h * GRID.rows / size.h), GRID.minH, GRID.rows) };
  }

  const free = (cells, box) => !cells.some(c => overlap(c, box));
  /* The place nearest to the one asked for where a box of this size lies on
     nothing, or null. Every place is tried: there are under six hundred. */
  function nearest(cells, box) {
    let best = null, by = Infinity;
    for (let y = 0; y <= GRID.rows - box.h; y++) for (let x = 0; x <= GRID.columns - box.w; x++) {
      const d = (x - box.x) ** 2 + (y - box.y) ** 2;
      if (d < by && free(cells, { ...box, x, y })) { best = { ...box, x, y }; by = d; }
    }
    return best;
  }
  /* The largest free box, no larger than `most`, and where `at` is given with
     that spot in it. Looked for between the edges there are, since a box that
     could still grow is not the largest. */
  function room(cells, most, at = null) {
    let best = null, size = 0;
    for (const left of [0, ...cells.map(c => c.x + c.w)]) for (const right of [GRID.columns, ...cells.map(c => c.x)]) {
      if (right - left < GRID.minW || (at && (at.x < left || at.x >= right))) continue;
      const between = cells.filter(c => c.x < right && left < c.x + c.w);
      for (const top of [0, ...between.map(c => c.y + c.h)]) {
        const bottom = Math.min(GRID.rows, ...between.filter(c => c.y + c.h > top).map(c => c.y));
        if (bottom - top < GRID.minH || (at && (at.y < top || at.y >= bottom))) continue;
        const w = Math.min(most.w, right - left), h = Math.min(most.h, bottom - top);
        if (w * h <= size) continue;
        size = w * h;
        best = { x: at ? clamp(at.x - Math.floor(w / 2), left, right - w) : left, y: at ? clamp(at.y - Math.floor(h / 2), top, bottom - h) : top, w, h };
      }
    }
    return best;
  }
  /* A cell cut in two, the new widget in the half (x, y) is in: the way that
     leaves both readable, else across its longer side to the eye. Null when
     half of it would be too small either way. */
  function split(cells, at, widget, x, y, size) {
    const across = at.w * size.w / GRID.columns >= at.h * size.h / GRID.rows;
    let best = null, worst = Infinity;
    for (const wide of [across, !across]) {
      const whole = wide ? at.w : at.h, least = wide ? GRID.minW : GRID.minH;
      if (whole < 2 * least) continue;
      const half = Math.floor(whole / 2);
      const first = wide ? { ...at, w: half } : { ...at, h: half };
      const second = wide ? { ...at, x: at.x + half, w: whole - half } : { ...at, y: at.y + half, h: whole - half };
      const [mine, theirs] = inside(first, x, y) ? [first, second] : [second, first];
      const pair = [theirs, { ...mine, widget }], poor = tight(pair, size).length;
      if (poor >= worst) continue;
      worst = poor;
      best = [...cells.map(c => (c === at ? theirs : c)), pair[1]];
    }
    return best;
  }

  /* A new widget put down at (x, y), grid units from the corner: at its own
     size round that spot, smaller where there is less room, and on top of
     another widget in half of that one's place. A window of one widget is
     full, so without the last nothing could ever be added to it. */
  function drop(cells, widget, x, y, size) {
    if (!named(widget) || cells.length >= MOST || cells.some(c => c.widget === widget)) return null;
    x = clamp(Math.floor(x), 0, GRID.columns - 1); y = clamp(Math.floor(y), 0, GRID.rows - 1);
    const at = cells.find(c => inside(c, x, y));
    if (at) return split(cells, at, widget, x, y, size);
    const most = span(widget, size);
    const centred = kept({ widget, x: x - Math.floor(most.w / 2), y: y - Math.floor(most.h / 2), ...most });
    if (free(cells, centred)) return [...cells, centred];
    const box = room(cells, most, { x, y });
    return box ? [...cells, { widget, ...box }] : null;
  }
  /* The same with no spot named: the first place it fits, else the largest
     room there is, else half of the largest widget. */
  function add(cells, widget, size) {
    if (!named(widget) || cells.length >= MOST || cells.some(c => c.widget === widget)) return null;
    const most = span(widget, size);
    const spot = nearest(cells, { widget, x: 0, y: 0, ...most });
    if (spot) return [...cells, spot];
    const box = room(cells, most);
    if (box) return [...cells, { widget, ...box }];
    for (const c of [...cells].sort((a, b) => b.w * b.h - a.w * a.h)) {
      const cut = split(cells, c, widget, c.x + c.w - 1, c.y + c.h - 1, size);
      if (cut) return cut;
    }
    return null;
  }

  /* Moved to (x, y). Onto another widget, when `over` names the one under the
     pointer, the two change places, as two keys do on the Actions page. Merely
     touching one, it goes to the nearest place it fits, or stays. */
  function move(cells, widget, x, y, over = null) {
    const me = cells.find(c => c.widget === widget);
    if (!me) return null;
    const other = over && over !== widget ? cells.find(c => c.widget === over) : null;
    if (other) return cells.map(c => (c === me ? { ...other, widget } : c === other ? { ...me, widget: over } : c));
    const rest = cells.filter(c => c !== me);
    const put = kept({ ...me, x: Math.round(x), y: Math.round(y) });
    const spot = free(rest, put) ? put : nearest(rest, put);
    return spot ? cells.map(c => (c === me ? spot : c)) : null;
  }
  /* One step for the arrow keys: blocked by exactly one widget, past it by
     changing places; blocked by more, or at the edge, null. */
  const STEPS = { left: [-1, 0], right: [1, 0], up: [0, -1], down: [0, 1] };
  function step(cells, widget, way) {
    const me = cells.find(c => c.widget === widget), [dx, dy] = STEPS[way];
    if (!me) return null;
    const put = { ...me, x: me.x + dx, y: me.y + dy };
    if (put.x < 0 || put.y < 0 || put.x + put.w > GRID.columns || put.y + put.h > GRID.rows) return null;
    const hit = cells.filter(c => c !== me && overlap(c, put));
    if (!hit.length) return cells.map(c => (c === me ? put : c));
    return hit.length === 1 ? move(cells, widget, 0, 0, hit[0].widget) : null;
  }

  /* One edge to a grid line. The neighbours it runs into give way, down to
     their own least size and no further, so two that touch are sized by the
     line between them. `edge` is left, right, top or bottom. */
  function edgeTo(cells, widget, edge, line) {
    const me = cells.find(c => c.widget === widget);
    const [pos, len, cross, crossLen, all, least] = edge === 'left' || edge === 'right'
      ? ['x', 'w', 'y', 'h', GRID.columns, GRID.minW] : ['y', 'h', 'x', 'w', GRID.rows, GRID.minH];
    const far = edge === 'right' || edge === 'bottom';
    const beside = c => c !== me && c[cross] < me[cross] + me[crossLen] && me[cross] < c[cross] + c[crossLen]
      && (far ? c[pos] >= me[pos] + me[len] : c[pos] + c[len] <= me[pos]);
    /* A neighbour's own neighbours are not pushed in turn: one line moves
       under the hand, never the whole panel. */
    const to = far
      ? Math.min(all, Math.max(line, me[pos] + least), ...cells.filter(beside).map(c => c[pos] + c[len] - least))
      : Math.max(0, Math.min(line, me[pos] + me[len] - least), ...cells.filter(beside).map(c => c[pos] + least));
    return cells.map(c => {
      if (c === me) return far ? { ...c, [len]: to - c[pos] } : { ...c, [pos]: to, [len]: c[pos] + c[len] - to };
      if (!beside(c)) return c;
      if (far && c[pos] < to) return { ...c, [pos]: to, [len]: c[pos] + c[len] - to };
      if (!far && c[pos] + c[len] > to) return { ...c, [len]: to - c[pos] };
      return c;
    });
  }
  /* Sized by any of its edges: { right: 12, bottom: 9 }. Always from the list
     the drag began with, so a neighbour that gave way comes back with it. */
  function resize(cells, widget, edges) {
    if (!cells.some(c => c.widget === widget)) return null;
    for (const [edge, line] of Object.entries(edges)) cells = edgeTo(cells, widget, edge, Math.round(line));
    return cells;
  }
  const remove = (cells, widget) => cells.filter(c => c.widget !== widget);
  const same = (a, b) => toText(a || []) === toText(b || []);

  /* The widgets drawn smaller than they can be read at, in a window of this
     many CSS pixels: their own least window. They are still drawn whole. */
  const tight = (cells, size) => cells.filter(c => {
    const w = QwDisplay.widgetNamed(c.widget);
    return w && c.w * size.w / GRID.columns < w.minW - 1 || w && c.h * size.h / GRID.rows < w.minH - 1;
  }).map(c => c.widget);

  /* The one big cockpit as a panel: its readings about where it draws them,
     for a wide window, a tall one and a strip (WidgetSets.Apart, on the grid). */
  const WHOLE = {
    wide: 'head.0.0.14.4_contract.14.0.10.4_flight.0.4.8.8_quantum.0.12.8.5_picture.8.4.8.13_protection.16.4.8.13_gauges.0.17.24.4_alerts.0.21.24.3',
    tall: 'head.0.0.24.3_contract.0.3.24.3_picture.0.6.13.9_flight.13.6.11.5_protection.13.11.11.4_quantum.0.15.24.4_gauges.0.19.24.3_alerts.0.22.24.2',
    strip: 'head.0.0.9.6_flight.0.6.4.11_quantum.4.6.5.11_alerts.0.17.9.7_picture.9.0.6.24_contract.15.0.9.6_protection.15.6.9.11_gauges.15.17.9.7',
  };
  const whole = size => fromText(WHOLE[size.w / size.h >= 2.6 ? 'strip' : size.w / size.h < 1.1 ? 'tall' : 'wide']);

  /* Keys alone as a pad, for a folder put in a window at once: in rows, as
     wide as they are many, every key the same size and the window full. The
     window it wants is said with it, so a pad of four is not four keys the
     size of a hand. */
  function pad(commands) {
    const keys = [...new Set(commands)].slice(0, MOST), n = keys.length;
    if (!n) return { cells: [], width: 0, height: 0 };
    const columns = Math.min(n, 8, Math.ceil(Math.sqrt(n * 1.5))), rows = Math.ceil(n / columns);
    const w = Math.floor(GRID.columns / columns), h = Math.floor(GRID.rows / rows);
    return { cells: tidy(keys.map((id, i) => ({ widget: keyId(id), x: (i % columns) * w, y: Math.floor(i / columns) * h, w, h }))),
      width: Math.round(columns * KEY_SIZE.w * GRID.columns / (columns * w)), height: Math.round(rows * KEY_SIZE.h * GRID.rows / (rows * h)) };
  }

  return { GRID, MOST, KEY_SIZE, keyOf, keyId, pad, tidy, toText, fromText, span, drop, add, move, step, resize, remove, same, tight, whole, overlap };
})();
