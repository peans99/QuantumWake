/* The Cockpit page: the ship's own readings in windows, one big one or a
   widget each (docs/plan-display.md).

   Loaded before app.js, which opens this view while it is still running its
   own last line; nothing here runs until then, and $, el, tx and shownView
   are app.js's. The windows belong to the desktop app: this asks it what
   there is (/api/display/widgets), draws that, and sends what was pressed.
   Every answer is the whole state again, so there is nothing to keep in step
   by hand. */
'use strict';

const COCKPIT_EVERY = 1500;
const COCKPIT_OPACITIES = [100, 90, 75, 60, 45, 30];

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
  watcher: null, gallery: '',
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
  if (cockpit.asking) return;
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

/** A widget picked from the gallery, or shown where it is when it is already out. */
async function openCockpitWidget(id, another = false) {
  const out = cockpit.state.windows.filter((w) => w.widget === id && w.open);
  if (out.length && !another) {
    cockpit.selected = out[0].id;
    // One put away or waiting is not on the screen to be found.
    cockpit.note = out[0].status === 'showing' ? '' : cockpitWhy(out[0]);
    renderCockpit();
    $('#cockpit-now')?.scrollIntoView?.({ block: 'nearest', behavior: 'smooth' });
    return;
  }
  const before = new Set(cockpit.state.windows.map((w) => w.id));
  const done = await changeCockpit('/api/display/widgets', { body: { widget: id } });
  if (!done.ok) return;
  const made = done.state.windows.find((w) => w.widget === id && !before.has(w.id)) || done.state.windows.filter((w) => w.widget === id).pop();
  cockpit.selected = made?.id || null;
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
  const drawn = JSON.stringify([cockpit.state, cockpit.lost, cockpit.tablets?.here, cockpit.selected, cockpit.note, cockpit.replacing, cockpit.deleting, cockpit.screen]);
  if (drawn === cockpit.drawn) return;
  cockpit.drawn = drawn;

  const s = cockpit.state, app = cockpitInApp();
  $('#cockpit-note').textContent = cockpit.lost ? tx('No answer from Quantum Wake. Asking again.') : cockpit.note;
  $('#cockpit-note').hidden = !(cockpit.lost || cockpit.note);
  $('#cockpit-away').hidden = app || !s;
  if (!app && s) $('#cockpit-away').textContent = cockpit.tablets?.here === false
    ? tx('The Cockpit’s windows are on the PC, and only the PC can change them. A widget picked here opens on this screen, in a tab of its own.')
    : tx('Windows that stay on top of the game need the desktop app: this dashboard is served without it. Run QuantumWake.exe to get them. In the browser each widget opens in a tab of its own.');
  for (const id of ['#cockpit-shape', '#cockpit-sets']) $(id).hidden = !app;
  $('#cockpit-now').hidden = !app || s.fresh || !s.windows.length;
  if (app) {
    renderCockpitSwitches(s);
    renderCockpitShape(s);
    if (!$('#cockpit-now').hidden) { renderCockpitDesk(s); renderCockpitWindows(s); }
    renderCockpitSets(s);
  } else {
    fillCockpit('#cockpit-switches');
    $('#cockpit-state').textContent = '';
  }
  renderCockpitGallery(app);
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

/* The two ways to have it, as two pictures of the same readings. Plain boxes:
   what differs is the windows, and that has to be seen from across the room. */
const COCKPIT_ZONES = [['head', 'Headline'], ['contract', 'Contract'], ['flight', 'Speed'], ['picture', 'Ship'], ['protection', 'Shields'], ['gauges', 'Gauges'], ['alerts', 'Lights']];
function cockpitPicture(shape) {
  const picture = el('span', `cockpit-picture ${shape}`);
  picture.setAttribute('aria-hidden', 'true');
  for (const [id, name] of COCKPIT_ZONES) picture.append(el('i', id, tx(name)));
  return picture;
}
function renderCockpitShape(s) {
  $('#cockpit-shape-title').textContent = s.fresh ? tx('How do you want your Cockpit?') : tx('One big, or separate');
  const card = (shape, name, about) => {
    const on = s.shape === shape;
    const button = cockpitButton(null, `shape-${shape}`, async () => {
      const done = await changeCockpit('/api/display/shape', { body: { shape } });
      if (done.ok) { cockpit.selected = null; renderCockpit(); }
    }, `cockpit-shape-card ${shape}${s.fresh && shape === 'separate' ? ' suggested' : ''}`);
    button.setAttribute('aria-pressed', String(on));
    const words = el('span', 'cockpit-shape-words');
    const title = el('b', null, name);
    if (on || (s.fresh && shape === 'separate')) title.append(el('em', null, on ? tx('This is how it is now') : tx('Suggested')));
    words.append(title, el('span', null, about));
    button.append(cockpitPicture(shape), words);
    return button;
  };
  fillCockpit('#cockpit-shape-cards',
    card('separate', tx('Separate widgets'), s.shape === 'one' ? tx('Breaks the big window apart where it stands: each reading in a small window you can move, size and close.')
      : tx('Each reading in a small window of its own. Move them, size them, close the ones you do not need, add others.')),
    card('one', tx('One big cockpit'), s.shape === 'separate' ? tx('Gathers them into one window that lays itself out by its shape.')
      : tx('Everything in one window that lays itself out by its shape.')));
  $('#cockpit-shape-note').textContent = s.fresh ? tx('It opens on your second monitor when there is one. You can change your mind at any time.')
    : s.shape === 'one' ? tx('Which readings it shows when flying, fighting, landing or on foot is set in the big window itself: the ⚙ in its lower right corner, while it is not pinned.')
      : tx('Each way keeps its own arrangement, so you can go back and forth.');
}

/* The monitors as they stand on the desk, with the windows on them. */
function renderCockpitDesk(s) {
  const pinned = s.windows.filter((w) => w.pinned).length;
  const line = $('#cockpit-pins');
  line.classList.toggle('pinned', pinned > 0);
  fillCockpit('#cockpit-pins',
    el('span', null, !s.visible ? tx('The Cockpit is off. These are the windows it opens with.')
      : pinned ? (pinned === s.windows.length ? (pinned === 1 ? tx('Pinned: clicks go through it to the game, so the mouse cannot take hold of it.') : tx('Pinned: clicks go through to the game, so the mouse cannot take hold of them.')) : tx('{n} of {all} are pinned: clicks go through those to the game, so the mouse cannot take hold of them.', { n: pinned, all: s.windows.length }))
        : s.shape === 'one' && s.windows.length === 1 && !s.windows[0].seeThrough ? tx('Move it by its title bar and size it by its edges. Pin it when it is in place, so clicks reach the game.')
          : tx('Put the mouse on a widget and a strip comes up to drag it by, with a corner to size it. Pin them when they are in place, so clicks reach the game.')),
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
    return at(node, m.x + w.x, m.y + w.y, w.width, w.height);
  });
  fillCockpit('#cockpit-desk', ...screens, ...windows);
}

function selectCockpit(id) {
  cockpit.selected = cockpit.selected === id ? null : id;
  cockpit.note = '';
  renderCockpit();
}

function renderCockpitWindows(s) {
  fillCockpit('#cockpit-windows', ...s.windows.map((w) => {
    const open = w.id === cockpit.selected;
    const item = el('li', open ? 'open' : null);
    const head = cockpitButton(null, `window-${w.id}`, () => selectCockpit(w.id), 'cockpit-window');
    head.setAttribute('aria-expanded', String(open));
    head.append(el('b', null, tx(w.name)), el('span', null, w.place));
    // The app's own word, as in the tray; "closed" of all of them is only the Cockpit being off.
    if (w.status !== 'showing' && s.visible) head.append(el('em', null, tx(w.status)));
    if (w.pinned) head.append(el('em', 'pin', tx('pinned')));
    item.append(head);
    if (open) item.append(cockpitControls(s, w));
    return item;
  }));
}

function cockpitControls(s, w) {
  const box = el('div', 'cockpit-controls');
  const row = (name, control, about) => {
    const line = el('div', 'cockpit-control');
    line.append(el('span', 'cockpit-control-name', name), control, el('span', 'cockpit-control-about', about));
    box.append(line);
  };
  const tick = (key, on, change) => {
    const input = el('input');
    input.type = 'checkbox'; input.checked = on; input.dataset.cockpit = `${key}-${w.id}`;
    input.setAttribute('aria-label', key);
    input.addEventListener('change', () => cockpitWindow(w.id, change(input.checked)));
    return input;
  };
  const pick = (key, value, options, change) => {
    const select = el('select', 'select');
    select.dataset.cockpit = `${key}-${w.id}`;
    for (const [v, text] of options) { const o = el('option', null, text); o.value = String(v); if (String(v) === String(value)) o.selected = true; select.append(o); }
    select.value = String(value);
    select.setAttribute('aria-label', key);
    select.addEventListener('change', () => cockpitWindow(w.id, change(select.value)));
    return select;
  };
  const why = cockpitWhy(w);
  if (why) box.append(el('p', 'cockpit-why', why));

  const seg = el('span', 'seg');
  for (const [clear, text] of [[false, tx('Solid')], [true, tx('See-through')]]) {
    const button = cockpitButton(text, `clear-${clear}-${w.id}`, () => { if (w.seeThrough !== clear) return cockpitWindow(w.id, { seeThrough: clear }); }, w.seeThrough === clear ? 'active' : '');
    button.setAttribute('aria-pressed', String(w.seeThrough === clear));
    seg.append(button);
  }
  row(tx('Background'), seg, tx('See-through has the game showing between the readings.'));
  row(tx('Pinned'), tick('pinned', w.pinned, (pinned) => ({ pinned })), tx('Clicks go through it to the game. It cannot be moved until it is unpinned.'));
  const opacities = COCKPIT_OPACITIES.includes(w.opacity) ? COCKPIT_OPACITIES : [w.opacity, ...COCKPIT_OPACITIES].sort((a, b) => b - a);
  row(tx('Opacity'), pick('opacity', w.opacity, opacities.map((n) => [n, `${n}%`]), (v) => ({ opacity: Number(v) })), w.pinned ? tx('How much of it shows.') : tx('How much of it shows once it is pinned.'));
  if (w.widget !== 'full') row(tx('Only when it has something to show'), tick('only', w.onlyWhenActive, (onlyWhenActive) => ({ onlyWhenActive })), tx('Out of the way until then: no jump, no contract, no lamp lit.'));
  if (w.widget === 'full' || w.widget === 'picture') row(tx('Still'), tick('still', w.still, (still) => ({ still })), tx('Only the readings move. The ship’s streaks and engine glow take about a quarter of one processor core while it flies.'));
  if (s.screens.length > 1) row(tx('Screen'), pick('screen', w.monitor, s.screens.map((m) => [m.id, cockpitScreenName(m)]), (monitor) => ({ monitor })), tx('Moves it to the same place on another monitor.'));
  box.append(cockpitButton(tx('Close it'), `close-${w.id}`, () => { cockpit.selected = null; return changeCockpit(`/api/display/widgets/${encodeURIComponent(w.id)}`, { method: 'DELETE' }); }, 'ghost danger'));
  return box;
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
  }), !s.layouts.length && el('span', 'muted', tx('None yet. Put some widgets out and save them under a name, or start from one of these.')));
  $('#cockpit-save').hidden = !s.windows.length || s.fresh;

  const pick = $('#cockpit-screen');
  pick.replaceChildren(...[['', tx('The screen each is meant for')], ...s.screens.map((m) => [m.id, cockpitScreenName(m)])].map(([value, text]) => {
    const option = el('option', null, text); option.value = value; return option;
  }));
  if (!s.screens.some((m) => m.id === cockpit.screen)) cockpit.screen = '';
  pick.value = cockpit.screen;
  $('#cockpit-screen-pick').hidden = s.screens.length < 2;

  fillCockpit('#cockpit-starters', ...s.starters.map((starter) => {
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

/* The names, sizes and words are the widget page's own table. Whole cockpit
   included only without the app: with it, that is the switch on top. */
const cockpitKinds = (app) => QwDisplay.WIDGETS.filter((w) => !app || w.id !== 'full');
const cockpitPage = (id) => (id === 'full' ? 'display.html' : `display.html?widget=${id}`);

/* Cards are made once and kept: they hold the pictures, and a picture is a
   page that would load again. What changes on them is the last line. */
function renderCockpitGallery(app) {
  const box = $('#cockpit-gallery');
  const made = app ? 'app' : 'browser';
  $('#cockpit-gallery-title').textContent = !app ? tx('Widgets') : cockpit.state.fresh ? tx('Or start with a single widget') : cockpit.state.shape === 'one' ? tx('Add a widget beside it') : tx('Add a widget');
  if (cockpit.gallery !== made) {
    cockpit.gallery = made;
    box.replaceChildren(...cockpitKinds(app).map((w) => cockpitCard(w, app)));
    watchCockpitPreviews();
  }
  if (!app) return;
  for (const card of box.children) {
    const out = cockpit.state.windows.filter((w) => w.widget === card.dataset.widget && w.open);
    card.classList.toggle('out', out.length > 0);
    card.cockpitOpen.textContent = out.length ? (out.length > 1 ? tx('{n} open', { n: out.length }) : out[0].status === 'showing' ? tx('Open · {place}', { place: out[0].place }) : `${tx('Open')} · ${tx(out[0].status)}`) : tx('Open it');
    card.cockpitMore.hidden = !out.length;
  }
}

function cockpitCard(w, app) {
  const card = el('div', 'cockpit-card');
  card.dataset.widget = w.id;
  const main = app ? cockpitButton(null, `open-${w.id}`, () => openCockpitWidget(w.id), 'cockpit-card-main') : el('a', 'cockpit-card-main');
  if (!app) { main.href = cockpitPage(w.id); main.target = '_blank'; main.rel = 'noopener'; }
  const stage = el('span', 'cockpit-stage');
  stage.setAttribute('aria-hidden', 'true');
  if (w.id === 'full') stage.append(cockpitPicture('one'));
  else {
    // The window's shape, inside the card's picture.
    const scale = Math.min(1, 232 / w.w, 132 / w.h);
    const frame = el('span', 'cockpit-preview');
    frame.style.width = `${Math.round(w.w * scale)}px`; frame.style.height = `${Math.round(w.h * scale)}px`;
    stage.append(frame);
    card.cockpitFrame = frame;
  }
  const words = el('span', 'cockpit-card-words');
  const open = el('em', null, app ? tx('Open it') : tx('Open in a tab'));
  words.append(el('b', null, tx(w.name)), el('span', null, tx(w.about)), open);
  main.append(stage, words);
  card.append(main);
  card.cockpitOpen = open;
  if (app) {
    const more = cockpitButton(tx('Open another'), `more-${w.id}`, () => openCockpitWidget(w.id, true), 'ghost tiny cockpit-more');
    more.hidden = true;
    card.cockpitMore = more;
    card.append(more);
  }
  if (card.cockpitFrame) {
    const live = () => liveCockpitPreview(card, w.id);
    main.addEventListener('mouseenter', live);
    main.addEventListener('focus', live);
    main.addEventListener('mouseleave', () => exampleCockpitPreview(card));
    main.addEventListener('blur', () => exampleCockpitPreview(card));
  }
  return card;
}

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
  for (const card of $('#cockpit-gallery').children) if (card.cockpitFrame && !card.cockpitFrame.childElementCount) cockpit.watcher.observe(card);
}
function drawCockpitPreview(card) {
  cockpit.watcher?.unobserve(card);
  if (!card.cockpitFrame.childElementCount) card.cockpitFrame.append(cockpitFramePage(card.dataset.widget, '&example=1'));
}
function showCockpitPreviews(wanted) {
  if (wanted) { if (!cockpit.watcher) watchCockpitPreviews(); return; }
  cockpit.watcher?.disconnect();
  cockpit.watcher = null;
  // A tab merely hidden keeps its pictures; they do nothing. Another view is another matter.
  for (const card of $('#cockpit-gallery')?.children || []) { exampleCockpitPreview(card); if (shownView !== 'cockpit') card.cockpitFrame?.replaceChildren(); }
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
