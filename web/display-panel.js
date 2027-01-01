/* Several widgets in one window (1.4.88): /display.html?widget=panel.
   "We should be able to use that page to build an overlay we like ... a bit
   like the action page we can drag and build" (Nicolas, 2026-12-31). Loaded
   between display-widget.js, whose widgets these are, and display.js.

   One document and one set of requests for all of them, not a frame each:
   eight frames would be eight times the page, and eight times the asking. The
   widgets were written for a page of their own and find their parts by id,
   and two of them would find each other's. So each has the display's markup to
   itself in a shadow root, where ids and styles are its own, and $d looks in
   the one being drawn (inCell). Nothing in a widget knows that it has
   neighbours.

   What is in the panel comes from the address (`cells`, as QwPanel writes it:
   a picture on the Cockpit page, a bookmark), or from the app by the window's
   key. After that it changes in place, told by the desktop app or the page
   round it, and only what changed is made again: a panel being built is changed
   at every step of a drag, and a page that loaded each time could not be. */
'use strict';
const qwp = { on: false, cells: [], template: null, style: '', box: null, fixed: false, have: false, heard: 0, missing: false, example: false };

/* A widget's own half of the page's state, in place of the page's while it is
   being drawn. */
const CELL_KEEPS = ['id', 'step', 'layout', 'fit', 'fitKey', 'shrink', 'jumping', 'room'];
function inCell(cell, draw) {
  const was = Object.fromEntries(CELL_KEEPS.map(k => [k, qww[k]]));
  const [scope, drawn, nodes] = [qwScope, qwd.drawn, qwd.alertNodes];
  Object.assign(qww, cell.own);
  qwScope = cell.root; qwd.drawn = cell.drawn; qwd.alertNodes = cell.alertNodes;
  try { return draw(cell); } finally {
    cell.own = Object.fromEntries(CELL_KEEPS.map(k => [k, qww[k]]));
    Object.assign(qww, was);
    qwScope = scope; qwd.drawn = drawn; qwd.alertNodes = nodes;
  }
}

/* What the app is asked for: what any of them needs, as often as the one that
   needs it most. */
const shownWidgets = () => (qwp.on ? qwp.cells.map(c => c.own.id) : [qww.id]);

/* ---------- what is in it ---------- */
function cellRoom(cell) {
  const { columns, rows } = QwPanel.GRID;
  return [window.innerWidth * cell.box.w / columns, window.innerHeight * cell.box.h / rows];
}
function placeCell(cell) {
  const { columns, rows } = QwPanel.GRID, { x, y, w, h } = cell.box;
  for (const [side, share] of [['left', x / columns], ['top', y / rows], ['width', w / columns], ['height', h / rows]]) cell.host.style[side] = `${share * 100}%`;
  cell.own.room = cellRoom(cell);
}
function makeCell(box) {
  const host = dEl('div', 'panel-cell');
  const root = host.attachShadow({ mode: 'open' });
  const style = dEl('style', null, qwp.style);
  const within = dEl('div', `in-panel widget${qwd.settings.clear ? ' clear' : ''}`);
  const display = qwp.template.cloneNode(true);
  within.append(display);
  root.append(style, within);
  display.dataset.widget = box.widget;
  const cell = { box, host, root, drawn: {}, alertNodes: new Map(), own: { id: box.widget, step: null, layout: '', fit: null, fitKey: '', shrink: 1, jumping: false, room: null } };
  placeCell(cell);
  return cell;
}
/* The ship's 3D model and the map hold a graphics context each, which a
   browser keeps few of, and one cannot be handed to another place. */
function dropCell(cell) {
  inCell(cell, () => {
    if (cell.own.id === 'picture' && model3d) drop3d();
    if (cell.own.id === 'map') {
      mapw.view?.dispose();
      Object.assign(mapw, { view: null, mounting: false, drawnScene: null, liveKey: '', framed: false });
    }
  });
  cell.host.remove();
}
async function setCells(list) {
  const turn = ++qwp.heard;
  const cells = QwPanel.tidy(list);
  if (cells.some(c => c.widget === 'map') && !window.QwMapScene) {
    await loadScript('map-scene.js');
    // Changed again while that came.
    if (turn !== qwp.heard) return;
  }
  qwp.have = true;
  qwp.missing = false;
  const old = new Map(qwp.cells.map(c => [c.own.id, c]));
  qwp.cells = cells.map(box => {
    const cell = old.get(box.widget);
    if (!cell) { const made = makeCell(box); qwp.box.append(made.host); return made; }
    old.delete(box.widget);
    cell.box = box;
    placeCell(cell);
    return cell;
  });
  for (const gone of old.values()) dropCell(gone);
  refit3d();
  if (qwp.example) { if (cells.some(c => c.widget === 'map')) loadMapData().then(renderPanel); } else askWidget();
  renderPanel();
}

/* ---------- drawing ---------- */
function renderPanel() {
  const now = Date.now();
  const shared = qwp.example ? null : frameModel(now);
  const frames = qwp.cells.map(cell => [cell, inCell(cell, () => {
    const frame = widgetFrame(now, shared);
    qww.step = QwDisplay.widgetStep(qww.step, frame.says, now);
    qww.jumping = !!frame.jump && frame.jump.phase !== 'idle';
    return frame;
  })]);
  qww.jumping = qwp.cells.some(c => c.own.jumping);
  // The window is worth having up while anything in it is. An empty one is
  // being built, and one that went away could not be. What is no telemetry
  // has no quiet moment to hide in: a key is there to be pressed.
  tellHost('panel', !qwp.cells.length || frames.some(([cell, f]) => cell.own.step.active || f.says.kind === 'unknown'));
  if (document.hidden) return;
  const any = frames.some(([, f]) => f.says.kind === 'shown');
  // The same from every one of them is the panel's to say, in the middle.
  const lines = new Set(frames.map(([, f]) => f.says.line));
  const all = !any && frames.length > 1 && lines.size === 1 ? [...lines][0] : null;
  const said = new Set();
  // The largest first, so that a sentence said once is said where it is read.
  for (const [cell, frame] of [...frames].sort(([a], [b]) => b.box.w * b.box.h - a.box.w * a.box.h)) {
    const { kind, line } = frame.says;
    /* Three widgets saying the game is closed is one thing said eight times.
       And over the game, a place with nothing in it is left to the game. */
    const quiet = !!all || (!!line && said.has(line)) || (qwd.settings.clear && any && kind === 'nothing');
    if (line) said.add(line);
    cell.host.classList.toggle('quiet', quiet);
    if (!quiet) inCell(cell, () => drawWidget(frame, now));
  }
  const words = qwp.cells.length ? all : qwp.missing ? sayd('This window is not in the layout that is on now.')
    : qwp.have ? sayd('Nothing in this window yet. Put widgets in it on the Cockpit page.') : sayd('Connecting to Quantum Wake…');
  qwp.words.hidden = !words;
  qwp.words.textContent = words || '';
}

/* ---------- starting ---------- */
/* The stylesheets as text, for the shadow roots: a <link> in each would leave
   a widget unstyled until it came, and it is measured as soon as it is drawn. */
function pageStyles() {
  return [...(document.styleSheets || [])].flatMap(sheet => { try { return [...sheet.cssRules].map(rule => rule.cssText); } catch { return []; } }).join('\n');
}
/* Asked of the app once in its own window, which is told of changes after
   that, and every few seconds in a browser or on a tablet, which is not. */
const PANEL_ASKS_MS = 3000;
async function findCells() {
  if (document.hidden && qwp.have) return;
  const turn = qwp.heard;
  let answer = null;
  try { answer = await getJson('/api/display/widgets', 4000); } catch { return; }
  // Told meanwhile, and that is the newer word.
  if (turn !== qwp.heard) return;
  const mine = (answer?.windows || []).find(w => w.id === qww.key);
  if (!mine) { qwp.missing = !!answer; if (!qwp.cells.length) renderPanel(); return; }
  const cells = mine.cells || [{ widget: mine.widget, x: 0, y: 0, w: QwPanel.GRID.columns, h: QwPanel.GRID.rows }];
  if (!qwp.have || qwp.missing || !QwPanel.same(QwPanel.tidy(cells), qwp.cells.map(c => c.box))) await setCells(cells);
}
function hearCells(data) {
  if (data?.type === 'qw-cells') setCells(data.cells);
}
async function bootPanel() {
  const url = new URLSearchParams(location.search);
  qwp.on = true;
  qww.id = 'panel';
  qww.key = url.get('key') || '';
  qww.opened = Date.now();
  qwp.example = qww.example = url.get('example') === '1';
  document.title = `Quantum Wake · ${sayd('Panel')}`;
  document.documentElement.classList.add('panel');
  makeWidgetNodes();
  $d('settings-open').hidden = true;
  const display = $d('display');
  display.dataset.shape = qwd.shape = 'widget';
  qwp.template = display.cloneNode(true);
  qwp.style = pageStyles();
  qwp.box = dEl('main');
  qwp.box.id = 'panel';
  qwp.words = dEl('p');
  qwp.words.id = 'panel-words';
  qwp.words.setAttribute('role', 'status');
  qwp.box.append(qwp.words);
  display.remove();
  document.body.append(qwp.box);
  renderPanel();

  window.chrome?.webview?.addEventListener?.('message', event => hearCells(event.data));
  // The Cockpit page, with this page in a frame as its canvas; nobody else.
  window.addEventListener('message', event => { if (event.origin === location.origin && event.source === window.parent) hearCells(event.data); });
  window.addEventListener('resize', () => { qwp.cells.forEach(placeCell); renderPanel(); refit3d(); });
  if (url.has('cells')) await setCells(QwPanel.fromText(url.get('cells')));
  else if (qwp.example) { qwp.have = true; renderPanel(); }
  else {
    findCells();
    setInterval(() => { if (!qwp.have || !inHost()) findCells(); }, PANEL_ASKS_MS);
  }
  if (qwp.example) return;
  document.addEventListener('visibilitychange', watchHidden);
  if (document.hidden) watchHidden();
  setInterval(() => { if (!document.hidden) askWidget(); }, 500);
}
