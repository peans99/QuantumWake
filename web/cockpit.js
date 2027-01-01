/* The Cockpit page: the ship's own readings in windows, and the bench they are
   built on (docs/plan-display.md): a window on a canvas, the widgets beside it
   to drag in, and what else can be set about it. The sums of a drag are
   panel-core.js's; the picture on the canvas is the window's own page.

   Loaded before app.js, which opens this view while it is still running its
   own last line; nothing here runs until then, and $, el, tx and shownView
   are app.js's. The windows belong to the desktop app: this asks it what
   there is (/api/display/widgets), draws that, and sends what was pressed.
   Every answer is the whole state again, so there is nothing to keep in step
   by hand. */
'use strict';

const COCKPIT_EVERY = 1500;
/* The canvas at most, in pixels; a window smaller than that is shown larger, so there is something to take hold of. */
const COCKPIT_CANVAS_HIGH = 520, COCKPIT_CANVAS_ZOOM = 2.5;

const cockpit = {
  state: null, drawn: '', lost: false,
  // Whether this browser is on the PC the windows are on; null until asked.
  tablets: null,
  timer: null, asking: false,
  selected: null,
  note: '',
  // Waiting for a second press: a starter that would replace a layout, a layout to delete.
  replacing: null, deleting: null,
  screen: '',
  watcher: null, gallery: '', palette: null,
  // The bench: the widget picked on the canvas, the one picked up beside it to
  // be put down, and what the pointer has hold of.
  cell: null, armed: null, drag: null, dropped: false, sliding: false,
  // Arrangements on their way to the app, by window, and the ones before them.
  pending: new Map(), sending: false, undo: new Map(),
  // The canvas's page, and what it has been told.
  canvas: null,
  // The shelf beside the canvas: readings or keys, and for keys the Stream
  // Deck's commands by folder, the folder on show and what is being looked for.
  shelf: 'readings', keys: null, keysAsking: false, keysFailed: false, keyFolder: '', keyFind: '', keyShelf: null,
};

/** The windows can be changed from here: the desktop app is behind this page, and on this PC. */
const cockpitInApp = () => !!cockpit.state?.available && cockpit.tablets?.here !== false;

/* ---------- asking ---------- */

async function loadCockpit() {
  cockpit.note = ''; cockpit.replacing = null; cockpit.deleting = null;
  const [state, tablets] = await Promise.all([
    getJson('/api/display/widgets').catch(() => null),
    cockpit.tablets || getJson('/api/tablets').catch(() => null),
  ]);
  cockpit.tablets = tablets;
  takeCockpit(state);
  followCockpit();
  // Not waited for: the windows are drawn without the keys' names, and again with them.
  loadCockpitKeys();
}

/* The keys there are to put in a window (1.4.89): the Stream Deck's commands,
   as the Actions page has them, by the deck folder each is in. Asked once a
   visit; a binding changed in the game is picked up by the window itself. */
async function loadCockpitKeys() {
  if (cockpit.keys || cockpit.keysAsking) return;
  cockpit.keysAsking = true;
  try {
    const data = actionsPressable(await getJson('/api/streamdeck'));
    if (Array.isArray(data?.commands)) cockpit.keys = cockpitKeyFolders(data);
  } catch { /* said on the shelf */ }
  cockpit.keysAsking = false;
  cockpit.keysFailed = !cockpit.keys;
  renderCockpit();
}
function cockpitKeyFolders(data) {
  const titles = new Map((data.groups || []).map((g) => [g.name, g.title || g.name]));
  // The deck's own keys; the live readings among them are the widgets' business here.
  const presets = data.commands.filter((c) => c.preset && !c.live && c.action);
  const folders = [...new Set(presets.map((c) => c.group))].map((id) => ({ id, title: titles.get(id) || id, commands: presets.filter((c) => c.group === id) }));
  return { commands: data.commands, byId: new Map(data.commands.map((c) => [c.id, c])), folders };
}

/* The tray, the hotkey and a widget's own handle change the windows too, and
   nothing is pushed: so asked again, while anyone is looking. A page with no
   app behind it has nothing that could change. One timer, for one page. */
function followCockpit() {
  const wanted = shownView === 'cockpit' && !document.hidden && (cockpitInApp() || cockpit.lost);
  if (wanted && !cockpit.timer) cockpit.timer = setInterval(askCockpit, COCKPIT_EVERY);
  if (!wanted && cockpit.timer) { clearInterval(cockpit.timer); cockpit.timer = null; }
  showCockpitPreviews(shownView === 'cockpit' && !document.hidden);
}

async function askCockpit() {
  // Not under the pilot's hand: an answer draws the page again.
  if (cockpit.asking || cockpit.drag || cockpit.sliding) return;
  cockpit.asking = true;
  try { takeCockpit(await getJson('/api/display/widgets').catch(() => null)); } finally { cockpit.asking = false; }
}

/** Keeps an answer and draws it when it says something new; null is no answer, and what was there stands. */
function takeCockpit(state) {
  cockpit.lost = !state;
  if (state) cockpit.state = state;
  renderCockpit();
}

/** Sends one change. The answer is the new state; a refusal is said in the app's words. */
async function changeCockpit(url, { method = 'POST', body } = {}) {
  cockpit.note = '';
  let answer = null, response = null;
  try {
    response = await fetch(url, { method, ...(body ? { headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) } : {}) });
    answer = await response.json().catch(() => null);
  } catch { /* said below */ }
  if (response?.ok) {
    if (answer?.windows) takeCockpit(answer); else await askCockpit();
    return { ok: true, state: cockpit.state };
  }
  if (!answer?.taken) cockpit.note = answer?.message || tx('Quantum Wake did not answer. Is it still running?');
  renderCockpit();
  return { ok: false, taken: !!answer?.taken };
}

const cockpitWindow = (id, change) => changeCockpit(`/api/display/widgets/${encodeURIComponent(id)}`, { body: change });

/** A new window with what is asked for in it, and that one picked. */
async function openCockpitWindow(body) {
  const before = new Set((cockpit.state?.windows || []).map((w) => w.id));
  const done = await changeCockpit('/api/display/widgets', { body });
  if (!done.ok) return;
  const made = done.state.windows.find((w) => !before.has(w.id)) || done.state.windows.at(-1);
  pickCockpitWindow(made?.id || null);
  cockpit.note = made ? tx('{widget} is open on {place}.', { widget: tx(made.name), place: made.place }) : '';
  renderCockpit();
}

async function applyCockpitStarter(starter, replace) {
  if (starter.taken && !replace) { cockpit.replacing = starter.id; renderCockpit(); return; }
  const body = { id: starter.id, replace: !!replace };
  if (cockpit.screen) body.monitor = cockpit.screen;
  const done = await changeCockpit('/api/display/window-layouts/starter', { body });
  // Saved from somewhere else since this page last asked.
  cockpit.replacing = done.taken ? starter.id : null;
  if (done.ok) {
    cockpit.selected = null;
    const waiting = done.state.windows.filter((w) => w.status === 'waiting').length;
    cockpit.note = waiting === done.state.windows.length ? tx('{name} is on. Its widgets come up when they have something to show; unpin them to see and place them now.', { name: tx(starter.name) })
      : waiting ? tx('{name} is on. {n} of its widgets come up when they have something to show.', { name: tx(starter.name), n: waiting }) : tx('{name} is on.', { name: tx(starter.name) });
  }
  renderCockpit();
}

/* ---------- words ---------- */

/** Why a window is not on the screen, or empty when it is. The status words are the app's, so the tray says the same. */
function cockpitWhy(w) {
  if (w.status === 'waiting') return tx('{widget} is waiting for something to show, and comes up by itself. Untick “Only when it has something to show” to see it now.', { widget: tx(w.name) });
  if (w.status === 'put away') return tx('{widget} is put away with the others. Bring back shows them all.', { widget: tx(w.name) });
  if (w.status === 'closed') return cockpit.state.visible ? tx('{widget} closed by itself: its page stopped. Turning the Cockpit off and on opens it again.', { widget: tx(w.name) }) : '';
  return '';
}

function cockpitSentence(s) {
  if (!s.visible) return s.windows.length ? tx('Off. Turning it on brings back “{layout}”.', { layout: s.layout }) : tx('Off.');
  if (s.hidden) return s.hotkey ? tx('Put away for now. {keys} brings it back.', { keys: s.hotkey }) : tx('Put away for now.');
  const waiting = s.windows.filter((w) => w.status === 'waiting').length;
  const windows = s.windows.length === 1 ? tx('On · 1 window') : tx('On · {n} windows', { n: s.windows.length });
  return waiting ? windows + ' · ' + tx('{n} waiting for something to show', { n: waiting }) : windows;
}

/* ---------- drawing ---------- */

/** Redraws a box and gives the focus back to the control that had it: every press here is answered with a redraw. */
function fillCockpit(selector, ...nodes) {
  const box = $(selector);
  if (!box) return;
  const had = document.activeElement?.dataset?.cockpit;
  box.replaceChildren(...nodes.filter(Boolean));
  if (had) box.querySelector(`[data-cockpit="${had}"]`)?.focus();
}

function cockpitButton(text, key, act, className = 'ghost') {
  const button = el('button', className, text);
  button.type = 'button';
  button.dataset.cockpit = key;
  button.addEventListener('click', act);
  return button;
}

function renderCockpit() {
  if (!$('#view-cockpit')) return;
  const s = cockpit.state, app = cockpitInApp();
  // One window is always on the bench, while there is one.
  if (app && !s.windows.some((w) => w.id === cockpit.selected)) pickCockpitWindow(s.windows[0]?.id || null);
  const drawn = JSON.stringify([s, cockpit.lost, cockpit.tablets?.here, cockpit.selected, cockpit.note, cockpit.replacing, cockpit.deleting, cockpit.screen,
    cockpit.cell, cockpit.armed, [...cockpit.pending], cockpit.undo.get(cockpit.selected)?.length, cockpitStageWidth(),
    cockpit.shelf, !!cockpit.keys, cockpit.keysFailed, cockpit.keyFolder, cockpit.keyFind]);
  if (drawn === cockpit.drawn) return;
  cockpit.drawn = drawn;

  $('#cockpit-note').textContent = cockpit.lost ? tx('No answer from Quantum Wake. Asking again.') : cockpit.note;
  $('#cockpit-note').hidden = !(cockpit.lost || cockpit.note);
  $('#cockpit-away').hidden = app || !s;
  if (!app && s) $('#cockpit-away').textContent = cockpit.tablets?.here === false
    ? tx('The Cockpit’s windows are on the PC, and only the PC can change them. A widget picked here opens on this screen, in a tab of its own.')
    : tx('Windows that stay on top of the game need the desktop app, and so does building them: this dashboard is served without it. Run QuantumWake.exe to get them. In the browser each widget opens in a tab of its own.');
  $('#cockpit-build').hidden = $('#cockpit-sets').hidden = !app;
  $('#cockpit-now').hidden = !app || s.fresh || !s.windows.length;
  $('#cockpit-widgets').hidden = app;
  if (app) {
    renderCockpitSwitches(s);
    renderCockpitBench(s);
    if (!$('#cockpit-now').hidden) renderCockpitDesk(s);
    renderCockpitSets(s);
  } else {
    fillCockpit('#cockpit-switches');
    $('#cockpit-state').textContent = '';
    renderCockpitGallery(s);
  }
  renderCockpitTablet();
}

function renderCockpitSwitches(s) {
  $('#cockpit-state').textContent = s.fresh ? '' : cockpitSentence(s);
  if (s.fresh) { fillCockpit('#cockpit-switches'); return; }
  const away = s.visible && cockpitButton(s.hidden ? tx('Bring back') : tx('Hide all for now'), 'hide', () => changeCockpit(`/api/display/hide?hidden=${!s.hidden}`));
  if (away && s.hotkey) away.append(el('kbd', null, s.hotkey));
  fillCockpit('#cockpit-switches', away,
    cockpitButton(s.visible ? tx('Turn the Cockpit off') : tx('Turn the Cockpit on'), 'power',
      () => changeCockpit(`/api/display?visible=${!s.visible}`), s.visible ? 'ghost on' : 'primary'));
}

/* The one big cockpit as a picture. Plain boxes: it is laid out by its window's shape, so no one drawing would be it. */
const COCKPIT_ZONES = [['head', 'Headline'], ['contract', 'Contract'], ['flight', 'Speed'], ['picture', 'Ship'], ['protection', 'Shields'], ['gauges', 'Gauges'], ['alerts', 'Lights']];
function cockpitPicture() {
  const picture = el('span', 'cockpit-picture');
  picture.setAttribute('aria-hidden', 'true');
  for (const [id, name] of COCKPIT_ZONES) picture.append(el('i', id, tx(name)));
  return picture;
}
/* The monitors as they stand on the desk, with the windows on them. */
function renderCockpitDesk(s) {
  const pinned = s.windows.filter((w) => w.pinned).length;
  const line = $('#cockpit-pins');
  line.classList.toggle('pinned', pinned > 0);
  fillCockpit('#cockpit-pins',
    el('span', null, !s.visible ? tx('The Cockpit is off. These are the windows it opens with.')
      : pinned ? (pinned === s.windows.length ? (pinned === 1 ? tx('Pinned: clicks go through it to the game, so the mouse cannot take hold of it.') : tx('Pinned: clicks go through to the game, so the mouse cannot take hold of them.')) : tx('{n} of {all} are pinned: clicks go through those to the game, so the mouse cannot take hold of them.', { n: pinned, all: s.windows.length }))
        : s.windows.length === 1 && s.windows[0].widget === 'full' && !s.windows[0].seeThrough ? tx('Move it by its title bar and size it by its edges. Pin it when it is in place, so clicks reach the game.')
          : tx('Put the mouse on a window and a strip comes up to drag it by, with a corner to size it. Pin them when they are in place, so clicks reach the game.')),
    s.visible && pinned > 0 && cockpitButton(s.windows.length === 1 ? tx('Unpin it, to move it') : tx('Unpin all, to move them'), 'unpin', () => changeCockpit('/api/display/pin?pinned=false'), 'primary'),
    s.visible && pinned < s.windows.length && cockpitButton(s.windows.length === 1 ? tx('Pin it') : tx('Pin all'), 'pin', () => changeCockpit('/api/display/pin?pinned=true')));

  const left = Math.min(...s.screens.map((m) => m.x)), top = Math.min(...s.screens.map((m) => m.y));
  const wide = Math.max(...s.screens.map((m) => m.x + m.width)) - left, high = Math.max(...s.screens.map((m) => m.y + m.height)) - top;
  const at = (node, x, y, w, h) => {
    node.style.left = `${(x - left) / wide * 100}%`; node.style.top = `${(y - top) / high * 100}%`;
    node.style.width = `${w / wide * 100}%`; node.style.height = `${h / high * 100}%`;
    return node;
  };
  const desk = $('#cockpit-desk');
  desk.style.aspectRatio = `${wide} / ${high}`;
  // Never so tall that the list beside it is pushed off the screen.
  desk.style.maxWidth = `${Math.round(340 * wide / high)}px`;
  const screens = s.screens.map((m) => {
    const node = at(el('span', 'cockpit-screen'), m.x, m.y, m.width, m.height);
    node.append(el('small', null, m.primary ? tx('Screen {n} · main', { n: m.number }) : tx('Screen {n}', { n: m.number })));
    return node;
  });
  // Large ones first, so a small one lying on one can still be picked.
  const windows = [...s.windows].sort((a, b) => b.width * b.height - a.width * a.height).map((w) => {
    const m = s.screens.find((x) => x.id === w.monitor) || s.screens[0];
    const node = cockpitButton(null, `desk-${w.id}`, () => selectCockpit(w.id),
      `cockpit-rect${w.id === cockpit.selected ? ' selected' : ''}${w.status === 'showing' ? '' : ' away'}${w.seeThrough ? ' clear' : ''}`);
    node.title = `${tx(w.name)} · ${w.place}`;
    node.setAttribute('aria-label', node.title);
    node.append(el('span', null, tx(w.name)));
    // What is where in it, so two panels can be told apart.
    for (const c of w.cells || []) {
      const mark = el('i');
      mark.style.left = `${c.x / 0.24}%`; mark.style.top = `${c.y / 0.24}%`; mark.style.width = `${c.w / 0.24}%`; mark.style.height = `${c.h / 0.24}%`;
      node.prepend(mark);
    }
    return at(node, m.x + w.x, m.y + w.y, w.width, w.height);
  });
  fillCockpit('#cockpit-desk', ...screens, ...windows);
}

/** Onto the bench with it. */
function pickCockpitWindow(id) {
  if (id !== cockpit.selected) { cockpit.cell = null; cockpit.armed = null; cockpit.deleting = null; }
  cockpit.selected = id;
}
function selectCockpit(id, show = true) {
  pickCockpitWindow(id);
  cockpit.note = '';
  renderCockpit();
  if (show) $('#cockpit-build')?.scrollIntoView?.({ block: 'nearest', behavior: 'smooth' });
}

/* ---------- the bench: one window, and the widgets to put in it ----------
   "A bit like the action page we can drag and build" (Nicolas, 2026-12-31).
   What is asked of the app is the window's whole arrangement, when the pointer
   is let go; while it is down, only the canvas is told. */

/** What a window holds: the app's answer, unless a newer one is on its way there. Null for the one big cockpit, which has no arrangement. */
function cockpitCells(w) {
  if (cockpit.pending.has(w.id)) return cockpit.pending.get(w.id);
  if (w.cells) return w.cells;
  return w.widget === 'full' ? null : [{ widget: w.widget, x: 0, y: 0, w: QwPanel.GRID.columns, h: QwPanel.GRID.rows }];
}
const cockpitPicked = () => cockpit.state?.windows.find((w) => w.id === cockpit.selected) || null;
/** Its size as its page sees it: a monitor at 150% makes the same widgets of half as many pixels again. */
function cockpitSize(w) {
  const scale = cockpit.state.screens.find((m) => m.id === w.monitor)?.scale || 1;
  return { w: w.width / scale, h: w.height / scale };
}
const cockpitStageWidth = () => $('#cockpit-stand')?.clientWidth || 900;
/** A command's name on one line. The game's own text for some has a written-out \n in it, which is no line break here. */
const cockpitKeyLabel = (c) => (c ? c.label.replace(/\\n|\s+/g, ' ').trim() : '');
/** What a thing in a window is called: a reading by its name, a key by its command's, or by the game's word for it until the list is in. */
const widgetName = (id) => {
  const key = QwPanel.keyOf(id);
  if (!key) return tx(QwDisplay.widgetNamed(id)?.name || id);
  return cockpitKeyLabel(cockpit.keys?.byId.get(key)) || key.split('/').pop().replace(/[_.]+/g, ' ');
};
/** A window for one thing alone: a reading has a window of its own kind, a key is a panel of one. */
const cockpitAlone = (id) => (QwPanel.keyOf(id) ? cockpitPad([QwPanel.keyOf(id)]) : { widget: id });
/** Keys as a window of their own, at a size that makes each a finger wide on the screen it goes to. */
function cockpitPad(commands) {
  const pad = QwPanel.pad(commands), on = cockpitPicked()?.monitor;
  const scale = cockpit.state.screens.find((m) => m.id === on)?.scale || 1;
  return { cells: pad.cells, width: Math.round(pad.width * scale), height: Math.round(pad.height * scale), ...(on ? { monitor: on } : {}) };
}

/* Sent one at a time and only the last of each window: the app saves every one
   it is given, and the arrow keys make ten in a second. */
async function sendCockpitCells() {
  if (cockpit.sending) return;
  cockpit.sending = true;
  try {
    while (cockpit.pending.size) {
      const [id, cells] = [...cockpit.pending][0];
      await cockpitWindow(id, { cells });
      if (cockpit.pending.get(id) === cells) cockpit.pending.delete(id);
    }
  } finally { cockpit.sending = false; }
  renderCockpit();
}
/** A change to what the window on the bench holds, or the reason there is none. */
function arrangeCockpit(cells, refusal = '', undoing = false) {
  const w = cockpitPicked(), before = w && cockpitCells(w);
  cockpit.note = cells ? '' : refusal;
  if (cells && before && !QwPanel.same(cells, before)) {
    if (!undoing) cockpit.undo.set(w.id, [...(cockpit.undo.get(w.id) || []), before].slice(-40));
    cockpit.pending.set(w.id, cells);
    renderCockpit();
    return sendCockpitCells();
  }
  renderCockpit();
}
const noRoom = (id) => tx('There is no room for {widget} there. Make something smaller first, or take it out.', { widget: widgetName(id) });

function addCockpitWidget(id) {
  const w = cockpitPicked(), cells = w && cockpitCells(w);
  cockpit.armed = null;
  if (!cells) return openCockpitWindow(cockpitAlone(id));
  cockpit.cell = id;
  return arrangeCockpit(QwPanel.add(cells, id, cockpitSize(w)), noRoom(id));
}
function takeCockpitWidget(id) {
  cockpit.cell = null;
  return arrangeCockpit(QwPanel.remove(cockpitCells(cockpitPicked()), id));
}
/** A card beside the canvas pressed: found when it is in the window, else picked up to be put down. */
function pressCockpitWidget(id) {
  if (cockpit.dropped) { cockpit.dropped = false; return; }
  const cells = cockpitPicked() && cockpitCells(cockpitPicked());
  if (!cells) return openCockpitWindow(cockpitAlone(id));
  cockpit.note = '';
  if (cells.some((c) => c.widget === id)) { cockpit.cell = id; cockpit.armed = null; } else { cockpit.armed = cockpit.armed === id ? null : id; cockpit.cell = null; }
  renderCockpit();
}

/** Where on the grid a pointer is, and whether it is off the canvas altogether. */
function cockpitSpot(event) {
  const box = $('#cockpit-canvas').getBoundingClientRect(), { columns, rows } = QwPanel.GRID;
  const [dx, dy] = [event.clientX - box.left, event.clientY - box.top];
  return { x: dx / box.width * columns, y: dy / box.height * rows, in: dx >= 0 && dy >= 0 && dx < box.width && dy < box.height,
    off: dx < -24 || dy < -24 || dx > box.width + 24 || dy > box.height + 24 };
}
/** The canvas pressed: an armed widget put down, a widget picked, or the picked one brought to an empty spot. */
function pressCockpitCanvas(event, id = null) {
  if (cockpit.dropped) { cockpit.dropped = false; return; }
  const w = cockpitPicked(), cells = w && cockpitCells(w), spot = cockpitSpot(event);
  if (!cells) return;
  if (cockpit.armed) {
    const armed = cockpit.armed;
    cockpit.armed = null;
    cockpit.cell = armed;
    return arrangeCockpit(QwPanel.drop(cells, armed, spot.x, spot.y, cockpitSize(w)), noRoom(armed));
  }
  const held = cells.find((c) => c.widget === cockpit.cell);
  if (!id && held) return arrangeCockpit(QwPanel.move(cells, held.widget, spot.x - held.w / 2, spot.y - held.h / 2));
  cockpit.cell = id;
  cockpit.note = '';
  renderCockpit();
}

/* ---------- the pointer ----------
   Pointer events, so a finger, a pen and a mouse are one path. As on the
   Actions page, the mouse lifts a thing once it has moved a few pixels, and a
   finger has to rest on it first, or the page could not be scrolled past it.
   What is picked already, and an edge, a finger has at once. */
function grabCockpit(event, kind, widget, edges = null) {
  const w = cockpitPicked(), cells = w && cockpitCells(w);
  if (event.button > 0 || cockpit.drag || (!cells && kind !== 'new')) return;
  if (kind === 'new' && (!cells || cells.some((c) => c.widget === widget))) return;
  event.stopPropagation?.();
  cockpit.dropped = false;
  const drag = cockpit.drag = { kind, widget, edges, id: event.pointerId, x: event.clientX, y: event.clientY, from: cockpitSpot(event), cells, result: null, size: cockpitSize(w),
    lifted: false, slow: event.pointerType === 'touch' && kind !== 'size' && cockpit.cell !== widget, timer: 0, ghost: null };
  if (drag.slow) drag.timer = setTimeout(() => { if (cockpit.drag === drag) liftCockpit(); }, ACTIONS_LIFT_MS);
}
function liftCockpit() {
  const drag = cockpit.drag;
  drag.lifted = true;
  cockpit.armed = null;
  $('#cockpit-bench').classList.add('dragging');
  if (drag.kind === 'new') {
    drag.ghost = el('div', 'cockpit-ghost', widgetName(drag.widget));
    drag.ghost.setAttribute('aria-hidden', 'true');
    document.body.append(drag.ghost);
  } else cockpit.cell = drag.widget;
  paintCockpitCells(drag.cells);
}
/** What the window would hold if the pointer were let go here. */
function cockpitUnder(drag, spot) {
  const me = drag.cells.find((c) => c.widget === drag.widget);
  const dx = spot.x - drag.from.x, dy = spot.y - drag.from.y;
  if (drag.kind === 'new') return spot.in ? QwPanel.drop(drag.cells, drag.widget, spot.x, spot.y, drag.size) : null;
  if (drag.kind === 'size') return QwPanel.resize(drag.cells, drag.widget, Object.fromEntries(drag.edges.map((edge) => [edge,
    edge === 'left' ? me.x + dx : edge === 'right' ? me.x + me.w + dx : edge === 'top' ? me.y + dy : me.y + me.h + dy])));
  if (spot.off) return QwPanel.remove(drag.cells, drag.widget);
  const over = drag.cells.find((c) => spot.x >= c.x && spot.x < c.x + c.w && spot.y >= c.y && spot.y < c.y + c.h);
  return QwPanel.move(drag.cells, drag.widget, me.x + dx, me.y + dy, over?.widget);
}
function dragCockpit(event) {
  const drag = cockpit.drag;
  if (!drag || event.pointerId !== drag.id) return;
  if (!drag.lifted) {
    const moved = Math.hypot(event.clientX - drag.x, event.clientY - drag.y);
    // A finger that moves before it has rested is scrolling the page.
    if (drag.slow) { if (moved > 10) endCockpitDrag(); return; }
    if (moved < 5) return;
    liftCockpit();
  }
  event.preventDefault?.();
  const spot = cockpitSpot(event);
  drag.result = cockpitUnder(drag, spot);
  if (drag.ghost) {
    drag.ghost.style.transform = `translate(${Math.round(event.clientX + 14)}px, ${Math.round(event.clientY + 10)}px)`;
    drag.ghost.classList.toggle('no', spot.in && !drag.result);
    // In the window it is on the canvas already, where it will be.
    drag.ghost.hidden = !!drag.result;
  }
  const shown = drag.result || drag.cells;
  paintCockpitCells(shown);
  tellCockpitCanvas(shown);
}
function endCockpitDrag() {
  const drag = cockpit.drag;
  if (!drag) return null;
  clearTimeout(drag.timer);
  drag.ghost?.remove();
  $('#cockpit-bench').classList.remove('dragging');
  cockpit.drag = null;
  // Painted and told since the page was last drawn.
  if (drag.lifted) cockpit.drawn = '';
  return drag;
}
function dropCockpit(event) {
  if (!cockpit.drag || event.pointerId !== cockpit.drag.id) return;
  const spot = cockpitSpot(event), drag = endCockpitDrag();
  // Not lifted: a press, and the click that follows does it.
  if (!drag.lifted) return;
  cockpit.dropped = true;
  setTimeout(() => { cockpit.dropped = false; }, 0);
  const kept = (drag.result || drag.cells).some((c) => c.widget === drag.widget);
  cockpit.cell = kept ? drag.widget : null;
  return arrangeCockpit(drag.result || (drag.kind === 'new' && !spot.in ? drag.cells : null), noRoom(drag.widget));
}
/* Everything a drag does, the keys do: the arrows move the picked widget, with
   Shift they size it, Delete takes it out. */
function cockpitKey(event, id) {
  const cells = cockpitCells(cockpitPicked());
  const way = { ArrowLeft: 'left', ArrowRight: 'right', ArrowUp: 'up', ArrowDown: 'down' }[event.key];
  if (way) { event.preventDefault?.(); cockpit.cell = id; return event.shiftKey ? sizeCockpitWidget(id, way) : arrangeCockpit(QwPanel.step(cells, id, way), ''); }
  if (event.key === 'Delete' || event.key === 'Backspace') { event.preventDefault?.(); return takeCockpitWidget(id); }
  if (event.key === 'Escape') { cockpit.cell = null; renderCockpit(); }
  if (event.key === 'Enter' || event.key === ' ') { event.preventDefault?.(); cockpit.cell = id; renderCockpit(); }
}
/** One step wider, narrower, taller or shorter: its right or lower edge, or the other where that one is at the end. */
function sizeCockpitWidget(id, way) {
  const cells = cockpitCells(cockpitPicked()), me = cells.find((c) => c.widget === id);
  const across = way === 'left' || way === 'right', by = way === 'right' || way === 'down' ? 1 : -1;
  const end = across ? me.x + me.w : me.y + me.h;
  const first = QwPanel.resize(cells, id, across ? { right: end + by } : { bottom: end + by });
  return arrangeCockpit(QwPanel.same(first, cells) ? QwPanel.resize(cells, id, across ? { left: me.x - by } : { top: me.y - by }) : first);
}

/* ---------- drawing the bench ---------- */
function renderCockpitBench(s) {
  const w = cockpitPicked(), cells = w && cockpitCells(w);
  $('#cockpit-build-title').textContent = s.fresh ? tx('How do you want your Cockpit?') : tx('Your windows');
  $('#cockpit-build-about').textContent = s.fresh ? tx('Build it yourself: open a window and drag in the readings you want, as many windows as you like. Or start from a ready-made one below and change it. It opens on your second monitor when there is one.')
    : tx('Pick a window to change what is in it and how it looks. Changes are on your screen at once and kept in the layout “{layout}”. Each window is a browser process of its own, some 40 MB, or 65 MB see-through; several widgets in one window cost one.', { layout: s.layout });
  fillCockpit('#cockpit-strip', ...s.windows.map((one) => {
    const tab = cockpitButton(null, `window-${one.id}`, () => selectCockpit(one.id, false), 'cockpit-tab');
    tab.setAttribute('aria-pressed', String(one.id === cockpit.selected));
    tab.append(el('b', null, tx(one.name)), el('span', null, one.place));
    // The app's own word, as in the tray; "closed" of all of them is only the Cockpit being off.
    if (one.status !== 'showing' && s.visible) tab.append(el('em', null, tx(one.status)));
    if (one.pinned) tab.append(el('em', 'pin', tx('pinned')));
    return tab;
  }), cockpitButton(tx('+ New window'), 'new-window', () => openCockpitWindow({ cells: [] }), s.fresh ? 'primary' : 'ghost'));
  $('#cockpit-bench').hidden = !w;
  if (!w) { dropCockpitCanvas(); return; }
  renderCockpitPalette(cells);
  $('#cockpit-stand').hidden = !cells;
  $('#cockpit-whole').hidden = !!cells;
  if (cells) drawCockpitCanvas(w, cells); else { dropCockpitCanvas(); renderCockpitWhole(w); }
  renderCockpitTools(w, cells);
  fillCockpit('#cockpit-controls', ...cockpitControls(s, w, cells));
}

/* What can be put in a window, by kind: the readings here, each with its
   picture, and the Actions page's keys on a shelf of their own beside them
   (renderCockpitKeys), since there are hundreds and they are looked for by
   name. A piece has the id its cell will have, a name, a sentence and the size
   it likes; a group says whether its pieces can have a window of their own. */
const cockpitGroups = () => [
  { id: 'readings', name: tx('Readings'), alone: true, pieces: QwDisplay.WIDGETS.filter((w) => w.id !== 'full') },
];

/* Made once and kept, as the gallery's cards are: they hold the pictures. */
function renderCockpitPalette(cells) {
  const box = $('#cockpit-palette');
  if (!cockpit.palette) {
    const groups = cockpitGroups();
    cockpit.palette = groups.flatMap((group) => group.pieces.map((w) => {
      const card = el('div', 'cockpit-piece');
      card.dataset.widget = w.id;
      const main = cockpitButton(null, `piece-${w.id}`, () => pressCockpitWidget(w.id), 'cockpit-piece-main');
      main.title = tx(w.about);
      const there = el('em');
      main.append(cockpitStage(card, w, 156, 74), el('b', null, tx(w.name)), there);
      main.addEventListener('pointerdown', (event) => grabCockpit(event, 'new', w.id));
      const alone = cockpitButton(tx('Own window'), `alone-${w.id}`, () => openCockpitWindow({ widget: w.id }), 'ghost tiny');
      alone.title = tx('Opens {widget} in a small window of its own', { widget: tx(w.name) });
      card.append(main, ...(group.alone ? [alone] : []));
      card.cockpitIn = there;
      card.cockpitMain = main;
      card.cockpitGroup = group.id;
      return card;
    }));
    const sections = groups.map((group) => {
      const section = el('section', 'cockpit-group');
      section.setAttribute('aria-label', group.name);
      // A heading over the only one would head nothing.
      if (groups.length > 1) section.append(el('h4', null, group.name));
      section.append(...cockpit.palette.filter((card) => card.cockpitGroup === group.id));
      return section;
    });
    // Readings or keys, one shelf at a time: fourteen pictures would bury the keys under them.
    const pick = el('div', 'seg cockpit-shelf');
    const shelves = [['readings', tx('Readings')], ['keys', tx('Keys')]].map(([id, text]) => {
      const button = cockpitButton(text, `shelf-${id}`, () => { cockpit.shelf = id; cockpit.armed = null; renderCockpit(); }, '');
      pick.append(button);
      return [id, button];
    });
    cockpit.keyShelf = { ...cockpitKeyShelf(), sections, shelves };
    box.replaceChildren(pick, ...sections, cockpit.keyShelf.box);
    watchCockpitPreviews();
  }
  for (const [id, button] of cockpit.keyShelf.shelves) {
    button.className = cockpit.shelf === id ? 'active' : '';
    button.setAttribute('aria-pressed', String(cockpit.shelf === id));
  }
  for (const section of cockpit.keyShelf.sections) section.hidden = cockpit.shelf !== 'readings';
  cockpit.keyShelf.box.hidden = cockpit.shelf !== 'keys';
  renderCockpitKeys(cells);
  for (const card of cockpit.palette) {
    const there = !!cells?.some((c) => c.widget === card.dataset.widget);
    card.classList.toggle('in', there);
    card.classList.toggle('armed', cockpit.armed === card.dataset.widget);
    card.cockpitMain.setAttribute('aria-pressed', String(cockpit.armed === card.dataset.widget));
    card.cockpitIn.textContent = there ? tx('In this window') : '';
  }
}

/* ---------- the keys' shelf (1.4.89) ----------
   "We need to bring the action button also to it ... drag widget button
   resize them" (Nicolas, 2027-01-01). The Stream Deck's folders, one at a
   time, or every action the game has by a word of its name; a key is picked
   up and put down as a reading is, and is a cell like any other from there.
   The box to type in is made once and kept: redrawn, it would lose the word
   half typed. */
function cockpitKeyShelf() {
  const box = el('section', 'cockpit-group cockpit-keys');
  box.setAttribute('aria-label', tx('Keys'));
  const find = el('input', 'search');
  find.type = 'search';
  find.placeholder = tx('Search every action…');
  find.dataset.cockpit = 'key-find';
  find.setAttribute('aria-label', tx('Search every action'));
  find.setAttribute('autocomplete', 'off');
  find.addEventListener('input', () => { cockpit.keyFind = find.value; renderCockpit(); });
  const folder = el('select', 'select');
  folder.dataset.cockpit = 'key-folder';
  folder.setAttribute('aria-label', tx('Stream Deck folder'));
  folder.addEventListener('change', () => { cockpit.keyFolder = folder.value; renderCockpit(); });
  const list = el('div', 'cockpit-keylist'), foot = el('div', 'cockpit-keys-foot');
  box.append(find, folder, list, foot);
  return { box, find, folder, list, foot, folders: null };
}
function renderCockpitKeys(cells) {
  const shelf = cockpit.keyShelf, keys = cockpit.keys;
  if (cockpit.shelf !== 'keys') return;
  shelf.find.hidden = shelf.folder.hidden = !keys;
  if (!keys) {
    shelf.list.replaceChildren(el('p', 'muted', cockpit.keysFailed ? tx('The key bindings could not be read. Open the game once so it writes them, then come back.') : tx('Reading your key bindings…')));
    shelf.foot.replaceChildren();
    return;
  }
  if (shelf.folders !== keys.folders) {
    shelf.folders = keys.folders;
    shelf.folder.replaceChildren(...keys.folders.map((f) => { const option = el('option', null, `${f.title} · ${f.commands.length}`); option.value = f.id; return option; }));
  }
  if (!keys.folders.some((f) => f.id === cockpit.keyFolder)) cockpit.keyFolder = keys.folders[0]?.id || '';
  shelf.folder.value = cockpit.keyFolder;
  const query = cockpit.keyFind.trim();
  // A word looks through every action the game has, whatever folder is on show.
  shelf.folder.disabled = !!query;
  const folder = keys.folders.find((f) => f.id === cockpit.keyFolder);
  const found = query ? actionsFound(query, keys, []) : folder?.commands || [];
  const there = new Set((cells || []).map((c) => c.widget));
  const pieces = found.map((c) => {
    const id = QwPanel.keyId(c.id), name = cockpitKeyLabel(c);
    const piece = cockpitButton(null, `piece-${id}`, () => pressCockpitWidget(id), `cockpit-keypiece${there.has(id) ? ' in' : ''}${cockpit.armed === id ? ' armed' : ''}${c.problem ? ' unbound' : ''}`);
    piece.dataset.widget = id;
    piece.title = c.problem ? `${name} · ${tx(c.problem)}` : c.key ? `${name} · ${tx('Key {key}', { key: QWDeckArt.prettyKey(c.key) })}` : `${name} · ${tx('Run by the game')}`;
    piece.setAttribute('aria-pressed', String(cockpit.armed === id));
    piece.append(deckIcon(c.appearance || { icon: 'command', color: '#a6bad0' }), el('b', null, name),
      // Which of them a click on this PC can press is worth knowing before a window is built of them.
      el('em', null, there.has(id) ? tx('In this window') : c.problem ? tx('no key') : [query ? c.group : '', c.game ? '' : tx('by your key')].filter(Boolean).join(' · ')));
    piece.addEventListener('pointerdown', (event) => grabCockpit(event, 'new', id));
    return piece;
  });
  shelf.list.replaceChildren(...(pieces.length ? pieces : [el('p', 'muted', query ? tx('Nothing matches. Try a word from the game’s own name for it.') : tx('No keys in this folder.'))]));
  const all = !query && folder?.commands.length > 1 && cockpitButton(tx('All {n} as a new window', { n: Math.min(folder.commands.length, QwPanel.MOST) }), 'key-pad',
    () => openCockpitWindow(cockpitPad(folder.commands.map((c) => c.id))), 'ghost tiny');
  if (all) all.title = tx('Opens a window with every key of {folder} in rows. Move and size them from there.', { folder: folder.title });
  shelf.foot.replaceChildren(...[all].filter(Boolean));
}

/* The canvas is the window's own page at the window's own size, drawn smaller
   or larger as a whole: letters come out as small against their boxes as they
   will on the screen. Example readings, since few pilots build one in a jump
   with a lock on. The boxes to take hold of lie over it. */
function drawCockpitCanvas(w, cells) {
  const size = cockpitSize(w), page = `display.html?widget=panel&example=1&still=1${w.seeThrough ? '&clear=1' : ''}`;
  const zoom = Math.min(cockpitStageWidth() / size.w, COCKPIT_CANVAS_HIGH / size.h, COCKPIT_CANVAS_ZOOM);
  const box = $('#cockpit-canvas');
  box.style.width = `${Math.round(size.w * zoom)}px`;
  box.style.height = `${Math.round(size.h * zoom)}px`;
  if (cockpit.canvas?.page !== page) {
    const frame = el('iframe');
    const canvas = cockpit.canvas = { page, frame, ready: false, told: '', want: cells };
    frame.src = `${page}&cells=${QwPanel.toText(cells)}`;
    frame.tabIndex = -1;
    frame.title = '';
    frame.setAttribute('aria-hidden', 'true');
    // Whatever changed while it loaded.
    frame.addEventListener('load', () => { canvas.ready = true; tellCockpitCanvas(canvas.want); });
    $('#cockpit-canvas-page').replaceChildren(frame);
  }
  const { frame } = cockpit.canvas;
  frame.style.width = `${Math.round(size.w)}px`;
  frame.style.height = `${Math.round(size.h)}px`;
  frame.style.transform = `scale(${zoom.toFixed(4)})`;
  frame.style.opacity = String(w.opacity / 100);
  paintCockpitCells(cells);
  tellCockpitCanvas(cells);
  fillCockpit('#cockpit-empty', !cells.length && el('span', null, tx('An empty window. Drag readings and keys in, or')),
    !cells.length && cockpitButton(tx('fill it with a whole cockpit'), 'fill', () => arrangeCockpit(QwPanel.whole(size)), 'primary'));
  $('#cockpit-empty').hidden = cells.length > 0;
}
function tellCockpitCanvas(cells) {
  const canvas = cockpit.canvas;
  if (!canvas) return;
  canvas.want = cells;
  const text = QwPanel.toText(cells);
  if (!canvas.ready || canvas.told === text) return;
  canvas.told = text;
  canvas.frame.contentWindow?.postMessage({ type: 'qw-cells', cells }, location.origin);
}
function dropCockpitCanvas() {
  cockpit.canvas = null;
  $('#cockpit-canvas-page')?.replaceChildren();
}
/* Kept from one painting to the next: a finger's drag ends when the thing it
   began on is taken out of the page. */
const COCKPIT_EDGES = [['top'], ['bottom'], ['left'], ['right'], ['top', 'left'], ['top', 'right'], ['bottom', 'left'], ['bottom', 'right']];
function paintCockpitCells(cells) {
  const box = $('#cockpit-cells'), { columns, rows } = QwPanel.GRID;
  const there = new Map([...box.children].map((node) => [node.dataset.widget, node]));
  const small = QwPanel.tight(cells, cockpitSize(cockpitPicked()));
  for (const c of cells) {
    let node = there.get(c.widget);
    if (!node) box.append(node = cockpitCell(c.widget));
    there.delete(c.widget);
    node.style.left = `${c.x / columns * 100}%`; node.style.top = `${c.y / rows * 100}%`;
    node.style.width = `${c.w / columns * 100}%`; node.style.height = `${c.h / rows * 100}%`;
    node.className = `cockpit-cell${cockpit.cell === c.widget ? ' selected' : ''}${small.includes(c.widget) ? ' tight' : ''}`;
    // A key is called by the game's word for it until the list of them is in.
    const name = widgetName(c.widget);
    if (node.cockpitNamed !== name) {
      node.cockpitNamed = name;
      node.setAttribute('aria-label', name);
      node.cockpitLabel.textContent = name;
      node.cockpitOut.setAttribute('aria-label', tx('Take {widget} out', { widget: name }));
    }
    node.setAttribute('aria-pressed', String(cockpit.cell === c.widget));
  }
  for (const [id, node] of there) { if (cockpit.drag?.widget === id) node.className = 'cockpit-cell going'; else node.remove(); }
}
function cockpitCell(id) {
  const node = el('div');
  node.dataset.widget = id;
  node.dataset.cockpit = `cell-${id}`;
  node.tabIndex = 0;
  node.setAttribute('role', 'button');
  const out = node.cockpitOut = cockpitButton('×', `out-${id}`, (event) => { event.stopPropagation(); return takeCockpitWidget(id); }, 'cockpit-out');
  out.addEventListener('pointerdown', (event) => event.stopPropagation());
  out.addEventListener('keydown', (event) => event.stopPropagation());
  node.append(node.cockpitLabel = el('span'), ...COCKPIT_EDGES.map((edges) => {
    const edge = el('i', edges.join(' '));
    edge.addEventListener('pointerdown', (event) => grabCockpit(event, 'size', id, edges));
    return edge;
  }), out);
  node.addEventListener('pointerdown', (event) => grabCockpit(event, 'move', id));
  node.addEventListener('click', (event) => { event.stopPropagation(); return pressCockpitCanvas(event, id); });
  node.addEventListener('keydown', (event) => cockpitKey(event, id));
  return node;
}

/** Under the canvas: what to do next, and for the widget picked the buttons that do what a drag does. */
function renderCockpitTools(w, cells) {
  const nodes = [];
  if (cells) {
    const picked = cells.find((c) => c.widget === cockpit.cell);
    const tool = (text, label, key, act) => { const b = cockpitButton(text, key, act, 'ghost tiny'); b.setAttribute('aria-label', label); b.title = label; return b; };
    if (cockpit.armed) {
      nodes.push(el('span', null, tx('{widget}: click where it goes on the canvas, or', { widget: widgetName(cockpit.armed) })),
        cockpitButton(tx('put it where there is room'), 'armed-add', () => addCockpitWidget(cockpit.armed), 'primary'),
        cockpitButton(tx('Never mind'), 'armed-off', () => { cockpit.armed = null; renderCockpit(); }));
    } else if (picked) {
      const id = picked.widget, move = (way) => () => arrangeCockpit(QwPanel.step(cells, id, way), '');
      nodes.push(el('b', null, widgetName(id)),
        ...[['◀', tx('Move left'), 'left'], ['▲', tx('Move up'), 'up'], ['▼', tx('Move down'), 'down'], ['▶', tx('Move right'), 'right']].map(([text, label, way]) => tool(text, label, `move-${way}`, move(way))),
        ...[[tx('Wider'), 'right'], [tx('Narrower'), 'left'], [tx('Taller'), 'down'], [tx('Shorter'), 'up']].map(([text, way]) => tool(text, text, `size-${way}`, () => sizeCockpitWidget(id, way))),
        cockpitButton(tx('Take it out'), 'take-out', () => takeCockpitWidget(id), 'ghost tiny danger'));
    } else nodes.push(el('span', null, cells.length ? tx('Drag a reading or a key in from the list. Drag one here to move it, by an edge to size it, off the window to take it out. Dropped on another it takes half of its place, and two in the window change places.')
      : tx('Drag a reading or a key in from the list, or click one and then click where it goes.')));
    if (cockpit.undo.get(w.id)?.length) nodes.push(cockpitButton(tx('Undo'), 'undo', () => {
      const past = cockpit.undo.get(w.id), before = past.pop();
      cockpit.cell = null;
      return arrangeCockpit(before, '', true);
    }, 'ghost tiny'));
  }
  fillCockpit('#cockpit-tools', ...nodes);
  const small = cells ? QwPanel.tight(cells, cockpitSize(w)) : [];
  $('#cockpit-tight').hidden = !small.length;
  $('#cockpit-tight').textContent = small.length ? tx('Hard to read at this size: {widgets}. Give it more room, or make the window larger on your screen.', { widgets: small.map(widgetName).join(', ') }) : '';
}

/* The one big cockpit has no arrangement to show: it makes its own, and
   another for every shape and situation. It can be made into one that has. */
function renderCockpitWhole(w) {
  const words = el('div', 'cockpit-whole-words');
  words.append(el('b', null, tx('This one arranges itself')),
    el('p', null, tx('It lays its readings out by its shape and changes them when you fight, land or walk. Which readings it shows is set in the window itself: the ⚙ in its lower right corner, while it is not pinned.')),
    el('p', null, tx('Made into a window you can arrange, it starts with the same readings in the same places, and then stays as you leave it: it no longer changes by itself, and on foot the ship’s readings say that you are not in one.')));
  const row = el('div', 'cockpit-whole-do');
  row.append(cockpitButton(tx('Make it one I can arrange'), 'whole-panel', () => cockpitWindow(w.id, { cells: QwPanel.whole(cockpitSize(w)) }), 'primary'),
    cockpitButton(tx('Break it into separate windows'), 'whole-apart', () => changeCockpit('/api/display/shape', { body: { shape: 'separate' } })));
  words.append(row);
  fillCockpit('#cockpit-whole', cockpitPicture(), words);
}

function cockpitControls(s, w, cells) {
  const nodes = [];
  const row = (name, control, about) => {
    const line = el('div', 'cockpit-control');
    line.append(el('span', 'cockpit-control-name', name), control, el('span', 'cockpit-control-about', about));
    nodes.push(line);
  };
  const tick = (key, name, on, change) => {
    const input = el('input');
    input.type = 'checkbox'; input.checked = on; input.dataset.cockpit = `${key}-${w.id}`;
    input.setAttribute('aria-label', name);
    input.addEventListener('change', () => cockpitWindow(w.id, change(input.checked)));
    return input;
  };
  const head = el('div', 'cockpit-controls-head');
  head.append(el('b', null, tx(w.name)), el('span', null, w.place));
  nodes.push(head);
  const why = cockpitWhy(w);
  if (why) nodes.push(el('p', 'cockpit-why', why));

  const seg = el('span', 'seg');
  for (const [clear, text] of [[false, tx('Solid')], [true, tx('See-through')]]) {
    const button = cockpitButton(text, `clear-${clear}-${w.id}`, () => { if (w.seeThrough !== clear) return cockpitWindow(w.id, { seeThrough: clear }); }, w.seeThrough === clear ? 'active' : '');
    button.setAttribute('aria-pressed', String(w.seeThrough === clear));
    seg.append(button);
  }
  row(tx('Background'), seg, tx('See-through has the game showing between the readings, and takes a little more of the processor.'));
  const slide = el('span', 'cockpit-slide'), range = el('input'), said = el('output', null, `${w.opacity}%`);
  range.type = 'range'; range.min = '20'; range.max = '100'; range.step = '5'; range.value = String(w.opacity);
  range.dataset.cockpit = `opacity-${w.id}`;
  range.setAttribute('aria-label', tx('Opacity'));
  // Seen on the canvas as it slides, and sent when it is let go.
  range.addEventListener('input', () => { cockpit.sliding = true; said.textContent = `${range.value}%`; if (cockpit.canvas) cockpit.canvas.frame.style.opacity = String(range.value / 100); });
  range.addEventListener('change', () => { cockpit.sliding = false; cockpit.drawn = ''; return cockpitWindow(w.id, { opacity: Number(range.value) }); });
  slide.append(range, said);
  row(tx('Opacity'), slide, w.pinned ? tx('How much of all of it shows.') : tx('How much of all of it shows, once it is pinned.'));
  const keyed = !!cells?.some((c) => QwPanel.keyOf(c.widget));
  row(tx('Pinned'), tick('pinned', tx('Pinned'), w.pinned, (pinned) => ({ pinned })), keyed ? tx('Over the game and held where it is. Its keys still take a click or a touch, so clicks do not go through this one. It cannot be moved until it is unpinned.')
    : tx('Over the game, and clicks go through it to the game. It cannot be moved until it is unpinned.'));
  if (w.widget !== 'full') row(tx('Only when it has something to show'), tick('only', tx('Only when it has something to show'), w.onlyWhenActive, (onlyWhenActive) => ({ onlyWhenActive })),
    (keyed ? tx('A window with keys in it stays up whatever the readings say: a key is there to be pressed.') : cells?.length > 1 ? tx('Out of the way until one of its widgets has: a jump, a lit lamp. The headline and the map always have.') : tx('Out of the way until then: no jump, no contract, no lamp lit.')));
  if (!cells || cells.some((c) => c.widget === 'picture')) row(tx('Still'), tick('still', tx('Still'), w.still, (still) => ({ still })), tx('Only the readings move. The ship’s streaks and engine glow take about a quarter of one processor core while it flies.'));
  if (s.screens.length > 1) {
    const select = el('select', 'select');
    select.dataset.cockpit = `screen-${w.id}`;
    for (const m of s.screens) { const o = el('option', null, cockpitScreenName(m)); o.value = m.id; if (m.id === w.monitor) o.selected = true; select.append(o); }
    select.value = w.monitor;
    select.setAttribute('aria-label', tx('Screen'));
    select.addEventListener('change', () => cockpitWindow(w.id, { monitor: select.value }));
    row(tx('Screen'), select, tx('Moves it to the same place on another monitor.'));
  }
  // Said where the keys are built, not found out in a fight.
  if (keyed) nodes.push(el('p', 'cockpit-control-about', tx('About its keys: one the game runs itself works from this window. One that needs your keyboard binding is only taken while Star Citizen is the window in front, and a click or touch on this window takes the front, so that key says it was not pressed. On a tablet every key works.')));
  const last = s.windows.length === 1, sure = cockpit.deleting === `window ${w.id}`;
  const end = el('div', 'cockpit-controls-end');
  // Unpinned, or the copy would lie where the mouse cannot get it.
  if (cells) end.append(cockpitButton(tx('Duplicate'), `copy-${w.id}`, () => openCockpitWindow({ widget: w.cells ? 'panel' : w.widget, ...(w.cells ? { cells } : {}),
    seeThrough: w.seeThrough, opacity: w.opacity, onlyWhenActive: w.onlyWhenActive, still: w.still, monitor: w.monitor, width: w.width, height: w.height })));
  end.append(cockpitButton(sure ? tx('Yes, delete it') : tx('Delete'), `close-${w.id}`, () => {
    // One widget is opened again in a click; an arrangement is not.
    if (!sure && cells?.length > 1 && !last) { cockpit.deleting = `window ${w.id}`; renderCockpit(); return; }
    cockpit.deleting = null;
    return changeCockpit(`/api/display/widgets/${encodeURIComponent(w.id)}`, { method: 'DELETE' });
  }, 'ghost danger'));
  nodes.push(end);
  if (last) nodes.push(el('p', 'cockpit-control-about', tx('The only window of this layout is not lost: the Cockpit is turned off and keeps it.')));
  return nodes;
}

/* On the document, since a drag leaves whatever it began on. */
function wireCockpitBench() {
  document.addEventListener('pointermove', dragCockpit);
  document.addEventListener('pointerup', dropCockpit);
  document.addEventListener('pointercancel', (event) => { if (cockpit.drag?.id === event.pointerId) { const drag = endCockpitDrag(); if (drag.lifted) renderCockpit(); } });
  document.addEventListener('keydown', (event) => { if (event.key === 'Escape' && cockpit.drag) { endCockpitDrag(); renderCockpit(); } });
  $('#cockpit-canvas')?.addEventListener('click', (event) => pressCockpitCanvas(event));
  // Once a thing is lifted the finger is carrying it, not scrolling the page.
  $('#cockpit-bench')?.addEventListener('touchmove', (event) => { if (cockpit.drag?.lifted) event.preventDefault(); }, { passive: false });
  // A finger resting on a widget would otherwise open the browser's own menu.
  $('#cockpit-bench')?.addEventListener('contextmenu', (event) => event.preventDefault());
  window.addEventListener('resize', () => { if (shownView === 'cockpit') renderCockpit(); });
}


const cockpitScreenName = (m) => tx('Screen {n} · {w} × {h}', { n: m.number, w: m.width, h: m.height }) + (m.primary ? ' · ' + tx('main') : '');

/* The pilot's own layouts and the ready-made ones. */
function renderCockpitSets(s) {
  fillCockpit('#cockpit-layouts', ...s.layouts.map((l) => {
    const chip = el('span', `cockpit-layout${l.current ? ' current' : ''}`);
    const wear = cockpitButton(l.name, `wear-${l.name}`, () => { if (!l.current || !s.visible) { cockpit.selected = null; return changeCockpit('/api/display/window-layouts/switch', { body: { name: l.name } }); } });
    wear.setAttribute('aria-pressed', String(l.current));
    wear.append(el('small', null, String(l.windows)));
    chip.append(wear);
    if (s.layouts.length > 1) {
      const sure = cockpit.deleting === l.name;
      const drop = cockpitButton(sure ? tx('Delete it?') : '×', `drop-${l.name}`, () => {
        if (!sure) { cockpit.deleting = l.name; renderCockpit(); return; }
        cockpit.deleting = null;
        return changeCockpit('/api/display/window-layouts/delete', { body: { name: l.name } });
      }, sure ? 'ghost danger' : 'ghost');
      drop.setAttribute('aria-label', tx('Delete {name}', { name: l.name }));
      chip.append(drop);
    }
    return chip;
  }), !s.layouts.length && el('span', 'muted', tx('None yet. Open a window and save it under a name, or start from one of these.')));
  $('#cockpit-save').hidden = !s.windows.length || s.fresh;

  const pick = $('#cockpit-screen');
  pick.replaceChildren(...[['', tx('The screen each is meant for')], ...s.screens.map((m) => [m.id, cockpitScreenName(m)])].map(([value, text]) => {
    const option = el('option', null, text); option.value = value; return option;
  }));
  if (!s.screens.some((m) => m.id === cockpit.screen)) cockpit.screen = '';
  pick.value = cockpit.screen;
  $('#cockpit-screen-pick').hidden = s.screens.length < 2;

  // The one that is no arrangement at all: it lays itself out, and is told here from the ones that can be changed.
  const one = el('div', 'cockpit-starter');
  one.append(cockpitPicture(), el('b', null, tx('One big cockpit')), el('span', null, tx('Every reading in one window that lays itself out by its shape and by what you are doing: flying, fighting, landing, on foot. It cannot be arranged, but it can be turned into a window that can.')),
    s.shape === 'one' ? el('em', null, tx('This is how it is now')) : cockpitButton(tx('Use it'), 'shape-one', async () => {
      const done = await changeCockpit('/api/display/shape', { body: { shape: 'one' } });
      if (done.ok) { pickCockpitWindow(done.state.windows.find((w) => w.widget === 'full')?.id || null); renderCockpit(); }
    }));
  fillCockpit('#cockpit-starters', one, ...s.starters.map((starter) => {
    const card = el('div', 'cockpit-starter');
    const picture = el('span', `cockpit-starter-picture${starter.seeThrough ? ' clear' : ''}`);
    picture.setAttribute('aria-hidden', 'true');
    for (const p of starter.pieces) {
      const node = el('i');
      node.style.left = `${p.x / 19.2}%`; node.style.top = `${p.y / 10.8}%`; node.style.width = `${p.width / 19.2}%`; node.style.height = `${p.height / 10.8}%`;
      picture.append(node);
    }
    card.append(picture, el('b', null, tx(starter.name)), el('span', null, tx(starter.about)));
    if (cockpit.replacing === starter.id) {
      const ask = el('div', 'cockpit-ask');
      ask.append(el('span', null, tx('You have a layout called {name}. Start it over?', { name: starter.name })),
        cockpitButton(tx('Start it over'), `replace-${starter.id}`, () => applyCockpitStarter(starter, true), 'ghost danger'),
        cockpitButton(tx('Put mine on'), `mine-${starter.id}`, () => { cockpit.replacing = null; return changeCockpit('/api/display/window-layouts/switch', { body: { name: starter.name } }); }),
        cockpitButton(tx('Leave it'), `leave-${starter.id}`, () => { cockpit.replacing = null; renderCockpit(); }));
      card.append(ask);
    } else card.append(cockpitButton(tx('Use it'), `starter-${starter.id}`, () => applyCockpitStarter(starter, false)));
    return card;
  }));
}

/* ---------- the gallery ---------- */

/* The names, sizes and words are the widget page's own table. */
const cockpitPage = (id) => (id === 'full' ? 'display.html' : `display.html?widget=${id}`);

/* Without the app, or on a tablet: every widget as a link, and the windows
   there are on the PC, which this screen can show as well. Cards are made once
   and kept: they hold the pictures, and a picture is a page that would load
   again. */
function renderCockpitGallery(state) {
  const yours = state?.windows || [];
  fillCockpit('#cockpit-yours', yours.length && el('span', null, tx('Your windows, on this screen:')), ...yours.map((w) => {
    const link = el('a', 'ghost', tx(w.name));
    link.href = w.cells ? `display.html?widget=panel&key=${encodeURIComponent(w.id)}` : cockpitPage(w.widget);
    link.target = '_blank'; link.rel = 'noopener';
    return link;
  }));
  $('#cockpit-yours').hidden = !yours.length;
  if (cockpit.gallery) return;
  cockpit.gallery = 'browser';
  $('#cockpit-gallery').replaceChildren(...QwDisplay.WIDGETS.map(cockpitCard));
  watchCockpitPreviews();
}

/** A widget's picture, in the shape of its window, inside a box of this size. */
function cockpitStage(card, w, wide, high) {
  const stage = el('span', 'cockpit-stage');
  stage.setAttribute('aria-hidden', 'true');
  if (w.id === 'full') { stage.append(cockpitPicture()); return stage; }
  const scale = Math.min(1, wide / w.w, high / w.h);
  const frame = el('span', 'cockpit-preview');
  frame.style.width = `${Math.round(w.w * scale)}px`; frame.style.height = `${Math.round(w.h * scale)}px`;
  stage.append(frame);
  card.cockpitFrame = frame;
  // The map's names have a least size, and at a fifth of its window they lie over each other.
  card.cockpitZoom = { w: w.w, h: w.h, scale };
  return stage;
}

function cockpitCard(w) {
  const card = el('div', 'cockpit-card');
  card.dataset.widget = w.id;
  const main = el('a', 'cockpit-card-main');
  main.href = cockpitPage(w.id); main.target = '_blank'; main.rel = 'noopener';
  const words = el('span', 'cockpit-card-words');
  words.append(el('b', null, tx(w.name)), el('span', null, tx(w.about)), el('em', null, tx('Open in a tab')));
  main.append(cockpitStage(card, w, 232, 132), words);
  card.append(main);
  if (card.cockpitFrame) {
    main.addEventListener('mouseenter', () => liveCockpitPreview(card, w.id));
    main.addEventListener('focus', () => liveCockpitPreview(card, w.id));
    main.addEventListener('mouseleave', () => exampleCockpitPreview(card));
    main.addEventListener('blur', () => exampleCockpitPreview(card));
  }
  return card;
}
const cockpitCards = () => [...($('#cockpit-gallery')?.children || []), ...(cockpit.palette || [])].filter((card) => card.cockpitFrame);

/* The pictures. Each is the widget's own page drawn once from example
   readings: it asks the app for nothing afterwards, so fourteen of them cost
   their loading and no more. They are made as they come into view and dropped
   when the page is left. With the mouse on one, while the game is running, it
   is drawn from the pilot's own readings instead. */
function cockpitFramePage(id, how) {
  const frame = el('iframe');
  frame.src = `display.html?widget=${id}&still=1${how}`;
  frame.tabIndex = -1;
  frame.title = '';
  return frame;
}
function watchCockpitPreviews() {
  cockpit.watcher?.disconnect();
  cockpit.watcher = null;
  if (typeof IntersectionObserver !== 'function' || shownView !== 'cockpit') return;
  cockpit.watcher = new IntersectionObserver((seen) => {
    for (const one of seen) if (one.isIntersecting) drawCockpitPreview(one.target);
  }, { rootMargin: '200px' });
  for (const card of cockpitCards()) if (!card.cockpitFrame.childElementCount) cockpit.watcher.observe(card);
}
function drawCockpitPreview(card) {
  cockpit.watcher?.unobserve(card);
  if (card.cockpitFrame.childElementCount) return;
  const frame = cockpitFramePage(card.dataset.widget, '&example=1'), { w, h, scale } = card.cockpitZoom;
  Object.assign(frame.style, { width: `${w}px`, height: `${h}px`, transform: `scale(${scale.toFixed(4)})` });
  card.cockpitFrame.append(frame);
}
function showCockpitPreviews(wanted) {
  // The canvas went with the page, and has to be asked for again.
  if (wanted) { if (!cockpit.watcher) watchCockpitPreviews(); if (!cockpit.canvas && cockpit.state) { cockpit.drawn = ''; renderCockpit(); } return; }
  cockpit.watcher?.disconnect();
  cockpit.watcher = null;
  // A tab merely hidden keeps its pictures; they do nothing. Another view is another matter.
  for (const card of cockpitCards()) { exampleCockpitPreview(card); if (shownView !== 'cockpit') card.cockpitFrame.replaceChildren(); }
  if (shownView !== 'cockpit') dropCockpitCanvas();
}
function liveCockpitPreview(card, id) {
  if (card.cockpitLive || !nowState || gameClosed(nowState) || !card.cockpitFrame.childElementCount) return;
  const frame = card.cockpitLive = cockpitFramePage(id, '&key=preview');
  frame.className = 'live';
  const readings = (tries) => {
    if (card.cockpitLive !== frame) return;
    // Shown only once it has something: a card is no place to read that there is no jump on.
    if (frame.contentDocument?.querySelector?.('#display')?.dataset.says === 'shown') { card.classList.add('living'); return; }
    if (tries > 0) setTimeout(() => readings(tries - 1), 300);
  };
  frame.addEventListener('load', () => readings(12));
  card.cockpitFrame.append(frame);
}
function exampleCockpitPreview(card) {
  card.cockpitLive?.remove();
  card.cockpitLive = null;
  card.classList.remove('living');
}

function renderCockpitTablet() {
  const line = $('#cockpit-tablet');
  const t = cockpit.tablets;
  if (!t || t.here === false) { line.textContent = ''; return; }
  line.textContent = t.listening && t.addresses?.length
    ? tx('On a tablet or phone: {addresses}', { addresses: t.addresses.map((a) => a.replace(/\/$/, '') + '/#cockpit').join(tx(' or ')) })
    : tx('For a tablet or phone, tick Let devices on this network open Quantum Wake on Actions → Tablets and phones first.');
}

/* Called by app.js once $ is there. */
function wireCockpit() {
  wireCockpitBench();
  $('#cockpit-screen')?.addEventListener('change', (event) => { cockpit.screen = event.target.value; });
  $('#cockpit-save')?.addEventListener('submit', async (event) => {
    event.preventDefault();
    const name = $('#cockpit-name').value.trim();
    if (!name) return;
    const taken = cockpit.state.layouts.some((l) => l.name.toLowerCase() === name.toLowerCase());
    const button = $('#cockpit-save-go');
    if (taken && button.dataset.sure !== name) {
      button.dataset.sure = name;
      button.textContent = tx('Replace {name}', { name });
      return;
    }
    const done = await changeCockpit('/api/display/window-layouts/save', { body: { name } });
    delete button.dataset.sure;
    button.textContent = tx('Save');
    if (!done.ok) return;
    $('#cockpit-name').value = '';
    cockpit.note = tx('Saved as {name}. Changes from here on are kept in it.', { name });
    renderCockpit();
  });
  $('#cockpit-name')?.addEventListener('input', () => { const button = $('#cockpit-save-go'); delete button.dataset.sure; button.textContent = tx('Save'); });
  document.addEventListener?.('visibilitychange', () => {
    if (shownView !== 'cockpit') return;
    if (!document.hidden && cockpitInApp()) askCockpit();
    followCockpit();
  });
}
