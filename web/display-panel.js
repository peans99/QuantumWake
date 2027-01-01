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
   at every step of a drag, and a page that loaded each time could not be.

   Keys stand among them (1.4.89): a cell named `key:` and a Stream Deck
   command is a button, drawn and pressed as the Actions page does it. A key
   is one element, so it needs no shadow root and none of a widget's state. */
'use strict';
const qwp = { on: false, cells: [], template: null, style: '', box: null, fixed: false, have: false, heard: 0, missing: false, example: false };
const widgetCells = () => qwp.cells.filter(c => !c.key);
const keyCells = () => qwp.cells.filter(c => c.key);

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
const shownWidgets = () => (qwp.on ? widgetCells().map(c => c.own.id) : [qww.id]);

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
  if (!cell.key) inCell(cell, () => {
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
    if (!cell) { const made = QwPanel.keyOf(box.widget) ? makeKeyCell(box) : makeCell(box); qwp.box.append(made.host); return made; }
    old.delete(box.widget);
    cell.box = box;
    placeCell(cell);
    return cell;
  });
  for (const gone of old.values()) dropCell(gone);
  refit3d();
  if (qwp.example) {
    if (cells.some(c => c.widget === 'map')) loadMapData().then(renderPanel);
    // A picture still has the keys' names and icons to fetch, once.
    askKeys().then(asked => { if (asked) renderPanel(); });
  } else askWidget();
  renderPanel();
}

/* ---------- drawing ---------- */
function renderPanel() {
  const now = Date.now();
  const shared = qwp.example ? null : frameModel(now);
  const keys = keyCells();
  const frames = widgetCells().map(cell => [cell, inCell(cell, () => {
    const frame = widgetFrame(now, shared);
    qww.step = QwDisplay.widgetStep(qww.step, frame.says, now);
    qww.jumping = !!frame.jump && frame.jump.phase !== 'idle';
    return frame;
  })]);
  qww.jumping = qwp.cells.some(c => c.own.jumping);
  // The window is worth having up while anything in it is. An empty one is
  // being built, and one that went away could not be. What is no telemetry
  // has no quiet moment to hide in: a key is there to be pressed.
  tellHost('panel', !qwp.cells.length || keys.length > 0 || frames.some(([cell, f]) => cell.own.step.active || f.says.kind === 'unknown'));
  if (document.hidden) return;
  const any = frames.some(([, f]) => f.says.kind === 'shown');
  // The same from every one of them is the panel's to say, in the middle.
  const lines = new Set(frames.map(([, f]) => f.says.line));
  // Not across keys: they are there to be pressed whatever the readings say.
  const all = !any && !keys.length && frames.length > 1 && lines.size === 1 ? [...lines][0] : null;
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
  for (const [key, said] of qwk.said) if (now - said.at >= KEY_SAYS_MS) qwk.said.delete(key);
  for (const cell of keys) drawKey(cell, now);
  // Why the last press did not go, in a sentence: a key has room for two words.
  const refused = [...qwk.said.values()].filter(s => now - s.at < KEY_SAYS_MS).sort((a, b) => b.at - a.at)[0];
  qwp.says.hidden = !refused;
  qwp.says.textContent = refused ? refused.line : '';
}

/* ---------- keys (1.4.89) ----------
   "We need to bring the action button also to it" (Nicolas, 2027-01-01). The
   commands, their pictures and their lamps are the Stream Deck's, as on the
   Actions page (/api/streamdeck, /api/streamdeck/state), and a press is the
   same press (/api/game/press): by the game where it can, else the pilot's
   key, which Windows only takes while the game is the window in front. A
   click on a window of this PC takes the front, so such a key says that it was
   not pressed and why; a touch on a tablet leaves the game where it was.

   The list is asked for once and again every few minutes, for a binding
   changed meanwhile; the lamps once a second, and not at all while nobody can
   see them, since a key never has to bring its window back. */
const KEYS_STATE_MS = 1000, KEYS_LIST_MS = 300000, KEYS_RETRY_MS = 5000, KEY_SAYS_MS = 5000, KEY_TOKEN = 'qw-tablet-token';
const KEY_LOOK = { icon: 'command', color: '#a6bad0' };
const qwk = { list: false, byId: new Map(), listAt: 0, state: null, stateAt: 0, busy: false, pressing: new Set(), said: new Map() };

function makeKeyCell(box) {
  const host = dEl('div', 'panel-cell key');
  const button = dEl('button', 'panel-key');
  button.type = 'button';
  const icon = dEl('span', 'panel-key-icon'), name = dEl('b'), word = dEl('small');
  icon.setAttribute('aria-hidden', 'true');
  button.append(icon, name, word);
  host.append(button);
  const cell = { box, host, key: QwPanel.keyOf(box.widget), button, icon, name, word, drawn: '', own: { id: box.widget } };
  button.addEventListener('click', () => pressKey(cell));
  placeCell(cell);
  return cell;
}

/* A command picked from the whole catalogue presses its own action; only a
   preset or a live key names another one (actionsPressable, app.js). */
function takeKeyList(data) {
  if (!Array.isArray(data?.commands)) return;
  qwk.list = true;
  qwk.byId = new Map(data.commands.map(c => [c.id, c.action || c.preset || c.live ? c : { ...c, action: c.id }]));
}
async function askKeys(now = Date.now()) {
  if (!keyCells().length || qwk.busy || (document.hidden && qwk.list)) return false;
  const list = now - qwk.listAt > (qwk.list ? KEYS_LIST_MS : KEYS_RETRY_MS);
  const state = !qwp.example && now - qwk.stateAt > KEYS_STATE_MS - 60;
  if (!list && !state) return false;
  qwk.busy = true;
  try {
    // The pictures are the deck's own drawings, served with its plugin.
    if (!window.QWDeckArt) await loadScript('/api/streamdeck/art.js').catch(() => {});
    if (list) { qwk.listAt = now; try { takeKeyList(await getJson('/api/streamdeck', 8000)); } catch { /* asked again shortly */ } }
    if (state) { qwk.stateAt = now; try { qwk.state = await getJson('/api/streamdeck/state', 4000); } catch { qwk.state = null; } }
  } finally { qwk.busy = false; }
  return true;
}

const keyLabel = (cell, c) => (c ? c.label.replace(/\\n|\s+/g, ' ').trim() : cell.key.split('/').pop().replace(/[_.]+/g, ' '));
function drawKey(cell, now) {
  const c = qwk.byId.get(cell.key) || null;
  const said = qwk.said.get(cell.key);
  const refused = said && now - said.at < KEY_SAYS_MS ? said : null;
  const lamp = (!qwp.example && c?.action && qwk.state?.lit?.[c.action]) || null;
  const held = !!c && (c.hold > 0 || c.holdFor > 0 || c.activation === 'delayed_press');
  const pressing = qwk.pressing.has(cell.key);
  // Gone from the game, or never in it: said once the list is in, not before.
  const gone = !c && qwk.list;
  const dead = gone || !!c?.problem || (!!c && !c.action);
  const word = refused ? refused.word : gone ? sayd('not in this game') : c?.problem ? sayd('no key') : lamp ? sayd(lamp === 'moving' ? 'moving' : lamp) : held ? sayd('hold') : '';
  const look = c?.appearance || KEY_LOOK;
  const label = keyLabel(cell, c);
  const drawn = JSON.stringify([label, word, lamp, !!refused, dead, held, pressing, look, !!window.QWDeckArt]);
  if (drawn === cell.drawn) return;
  cell.drawn = drawn;
  cell.button.className = `panel-key${lamp ? ` lamp-${lamp}` : ''}${dead ? ' unbound' : ''}${held ? ' held' : ''}${pressing ? ' pressing' : ''}${refused ? ' refused' : ''}`;
  // Not `disabled`: a dead key that is touched says why, where a disabled one says nothing.
  cell.button.setAttribute('aria-disabled', String(dead));
  cell.button.title = refused ? refused.line : gone ? sayd('This version of the game has no such action.') : c?.problem ? sayd(c.problem)
    : c?.key && window.QWDeckArt ? sayd('Key {key}', { key: QWDeckArt.prettyKey(c.key) }) : c ? sayd('Run by the game') : '';
  cell.name.textContent = label;
  cell.word.textContent = word;
  cell.word.hidden = !word;
  cell.icon.style.color = look.color;
  if (window.QWDeckArt) cell.icon.innerHTML = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">' + (QWDeckArt.icons[look.icon] || QWDeckArt.icons.command) + '</svg>';
}

/* One touch, one press. Only a press that did not go is said. */
async function pressKey(cell) {
  // A picture on the Cockpit page presses nothing.
  if (qwp.example || qwk.pressing.has(cell.key)) return;
  const c = qwk.byId.get(cell.key) || null;
  const label = keyLabel(cell, c);
  const say = (word, why) => qwk.said.set(cell.key, { word, line: sayd('{label} was not pressed: {why}', { label, why }), at: Date.now() });
  if (!c || c.problem || !c.action) {
    if (qwk.list) say(c ? sayd('no key') : sayd('not in this game'), c ? sayd(c.problem || 'it names no game action') : sayd('this version of the game has no such action'));
    renderPanel();
    return;
  }
  qwk.pressing.add(cell.key);
  qwk.said.delete(cell.key);
  renderPanel();
  try {
    const headers = { 'Content-Type': 'application/json' };
    let token = null;
    try { token = localStorage.getItem(KEY_TOKEN); } catch { /* none */ }
    if (token) headers['X-Quantumwake-Tablet'] = token;
    const response = await fetch('/api/game/press', { method: 'POST', headers, body: JSON.stringify({ id: c.action }) });
    // Off the PC only a paired device may press (LanGuard), and the pairing is the Actions page's.
    if (response.status === 403) say(sayd('not paired'), sayd('this device is not paired with the PC. Pair it on the Actions page, under Tablets and phones'));
    else {
      const answer = await response.json().catch(() => ({}));
      if (!answer.sent) say(answer.word || sayd('not pressed'), answer.why || answer.message || sayd('the game did not take it'));
    }
  } catch { say(sayd('no answer'), sayd('Quantum Wake did not answer')); }
  qwk.pressing.delete(cell.key);
  // The lamp it lit is wanted now, not in a second.
  qwk.stateAt = 0;
  renderPanel();
  askWidget();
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
  qwp.says = dEl('p');
  qwp.says.id = 'panel-says';
  qwp.says.setAttribute('role', 'status');
  qwp.says.hidden = true;
  qwp.box.append(qwp.words, qwp.says);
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
