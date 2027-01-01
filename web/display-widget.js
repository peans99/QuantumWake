/* One module of the cockpit display alone in a small window (1.4.84):
   /display.html?widget=<id>. Loaded before display.js, which starts the page
   and hands over here when the address asks for a widget. The models are
   display-core.js's and each module is drawn by the function the whole
   display draws it with; what is here is the window: which module, how large
   (QwDisplay.widgetFit), how little to ask the app for (FEEDS), and telling
   the desktop app whether there is anything to show.

   Only the quantum widget and the map have drawings of their own, because
   the whole display has neither: its quantum module is three lines under
   the speed. */
'use strict';
const qww = {
  id: null, key: '',
  step: null, posted: null,
  asked: { now: 0, telemetry: 0, live: 0 }, busy: {}, okAt: 0, opened: 0,
  layout: '', fit: null, fitKey: '', shrink: 1,
  /* Drawn once from example readings (&example=1), for the Cockpit page's
     pictures: nothing is asked for after that but the map's places. */
  example: false,
  beat: null,
  map: null,
  // The box it has in a panel, in pixels; null for one with the window to itself.
  room: null,
};
/* The widget the address asks for: null for the whole display, which is what
   no word and `full` both mean. */
function widgetAsked() {
  const id = new URLSearchParams(location.search).get('widget');
  return !id || id === 'full' ? null : id;
}
const inHost = () => typeof window.chrome?.webview?.postMessage === 'function';
/* To the desktop app, when the page is in one of its windows, and only when
   the answer changes. */
function tellHost(widget, active) {
  const key = `${widget}|${active}`;
  if (qww.posted === key) return;
  qww.posted = key;
  if (inHost()) window.chrome.webview.postMessage({ type: 'qw-widget', widget, active });
}

/* ---------- what the widget is showing ---------- */
const WIDGET_REGION = { head: 'head', contract: 'head', flight: 'left', protection: 'right', suit: 'right', gauges: 'gauges', alerts: 'alerts', picture: 'ship-cell',
  target: 'extra', guns: 'extra', power: 'extra', quantum: 'widget-quantum', map: 'widget-map' };
/* The region and its parts, everything else hidden. The vitals are the one
   module in two regions, which the whole display puts either side of you. */
function showRegions(id, line) {
  const on = new Set(line ? [] : id === 'body' ? ['left', 'right'] : [WIDGET_REGION[id]]);
  for (const node of [...Object.values(REGION_NODES), 'widget-quantum', 'widget-map']) $d(node).hidden = !on.has(node);
  $d('headline').hidden = id !== 'head';
  if (id !== 'contract') $d('contract').hidden = true;
  const message = $d('message');
  message.hidden = !line;
  if (line && message.textContent !== line) message.textContent = line;
}

function widgetFrame(now, shared = null) {
  if (qww.example) return exampleFrame(now);
  const { m, telemetry } = shared || frameModel(now);
  const id = qww.id;
  const quantum = id === 'quantum' || id === 'map' ? QwMfd.instrument('quantum', telemetry, null, null, now) : null;
  const jump = quantum?.kind === 'quantum' ? quantum : null;
  const map = id === 'map' && window.QwMapScene ? mapFrame(jump) : null;
  const lost = qww.okAt ? now - qww.okAt > STREAM_SILENT_MS : now - qww.opened > STREAM_SILENT_MS;
  const says = QwDisplay.widgetSays(id, { m, state: qwd.state, reading: qwd.reading, readAt: qwd.readAt, live: qwd.live, quantum: jump, map, lost, now });
  return { m, telemetry, jump, map, says };
}

function exampleFrame(now) {
  const ex = QwDisplay.widgetExample(qww.id, now);
  qwd.state = ex.state;
  const m = QwDisplay.model({ state: ex.state, telemetry: ex.reading, flight: ex.flight, look: 'still', now, live: ex.live, trail: ex.trail, gunNames: qwd.gunNames });
  const says = QwDisplay.widgetNamed(qww.id) ? { kind: 'shown', line: null } : QwDisplay.widgetSays(qww.id, { m });
  return { m, telemetry: null, jump: ex.jump, map: qww.id === 'map' ? mapFrame(ex.jump) : null, says };
}

/* How many things there are to place, for the arrangement (widgetBoxes). */
function widgetParts(id, m) {
  if (m.mode === 'ship' && id === 'flight') return m.fly.height ? 3 : 1;
  if (m.mode === 'foot' && id === 'body') return Math.max(bodyLeft(m.body).length, bodyRight(m.body).length) * 2;
  if (id === 'gauges') return gaugeList(m).length;
  if (id === 'guns') { const n = m.guns?.guns?.length || 0; return Math.min(6, n) + (n > 6 ? 1 : 0); }
  if (id === 'power') return m.power?.pips ? 2 : 1;
  return 1;
}

function drawWidgetModule(id, m, jump, map) {
  switch (id) {
    case 'head': case 'contract': drawHead(m); break;
    case 'flight': if (changed('flight', { ...m.fly, alerts: null })) $d('left').replaceChildren(...flightColumn(m.fly, new Set(['flight']))); break;
    case 'protection': if (changed('protection', [m.fly.shields, m.fly.hull, m.fly.counts])) $d('right').replaceChildren(...protectionColumn(m.fly)); break;
    case 'body': if (changed('body', m.body)) { $d('left').replaceChildren(...bodyLeft(m.body)); $d('right').replaceChildren(...bodyRight(m.body)); } break;
    case 'suit': if (changed('suit', m.suit)) $d('right').replaceChildren(...suitReading(m.suit)); break;
    case 'gauges': drawGauges(m); break;
    case 'alerts': drawAlerts(m); break;
    case 'picture': drawShip(m); break;
    case 'target': case 'guns': case 'power': drawCards(m, [id]); break;
    case 'quantum': drawQuantumCard(QwDisplay.quantumCard(jump, m.fly)); break;
    case 'map': drawMapCard(map); break;
  }
}

function renderWidget() {
  if (qwp.on) return renderPanel();
  const now = Date.now();
  const frame = widgetFrame(now);
  qww.step = QwDisplay.widgetStep(qww.step, frame.says, now);
  qww.jumping = !!frame.jump && frame.jump.phase !== 'idle';
  // Said even while the window is hidden: that is how it comes back.
  tellHost(qww.id, qww.step.active);
  if (!document.hidden) drawWidget(frame, now);
}
function drawWidget({ m, telemetry, jump, map, says }) {
  const id = qww.id;
  const root = $d('display');
  root.dataset.mode = m.mode;
  root.dataset.view = m.mode === 'ship' ? m.fly.view : '';
  root.dataset.says = says.kind;
  root.classList.toggle('still', stillNow());
  fitWidget(id, says.line ? null : m, says.line);
  if (!says.line) drawWidgetModule(id, m, jump, map);
  // After the drawing: drawHead shows the contract whenever one is tracked,
  // and the headline's window is not the place for it.
  showRegions(id, says.line);
  if (id === 'guns' && !says.line && !qww.example) askGunNames(QwMfd.weaponNamesWanted(telemetry));
  keepInside();
}

/* The unit and the arrangement, set only when they change. A sentence gets a
   box of its own: it is read once, not at a glance. */
function fitWidget(id, m, line) {
  const [w, h] = qww.room || [window.innerWidth, window.innerHeight];
  const fit = line ? { layout: 'line', u: Math.min(w / 34, h / 9, Math.sqrt(w * h / 700)) } : QwDisplay.widgetFit(id, w, h, widgetParts(id, m));
  const key = JSON.stringify([w, h, fit]);
  if (key === qww.fitKey) return;
  qww.fitKey = key;
  qww.fit = fit;
  qww.shrink = 1;
  const root = $d('display');
  root.dataset.layout = fit.layout;
  if (fit.cols) root.style.setProperty('--cols', String(fit.cols));
  root.style.setProperty('--u', `${fit.u.toFixed(3)}px`);
  // A lamp row with other slots, or a figure sized for another window.
  qwd.drawn.alerts = null;
}
/* The boxes allow for the longest reading seen, and a game string is never
   trusted to be the longest: what still spills makes the unit smaller, for
   as long as the window and the arrangement stand, so a figure losing a
   digit does not make the whole widget breathe. */
function keepInside() {
  const root = $d('display');
  for (let i = 0; i < 3 && (root.scrollWidth > root.clientWidth + 1 || root.scrollHeight > root.clientHeight + 1); i++) {
    qww.shrink *= Math.max(.5, Math.min(root.clientWidth / root.scrollWidth, root.clientHeight / root.scrollHeight)) * .99;
    root.style.setProperty('--u', `${(qww.fit.u * qww.shrink).toFixed(3)}px`);
  }
}

/* ---------- the quantum widget ----------
   Where from, where to, the ship on a bar between them where the distance
   covered puts it, and the time to go as the largest thing in the window.
   HTML rather than the MFD's 400-unit drawing, so a long strip and a tall
   window each get an arrangement and a long name gets the width there is. */
function drawQuantumCard(q) {
  if (!q || !changed('quantum', q)) return;
  const box = $d('widget-quantum');
  box.dataset.phase = q.phase;
  const end = (cls, caption, name, dim) => {
    const node = dEl('div', 'q-end ' + cls);
    node.append(dEl('span', 'label', caption), dEl('b', dim ? 'unnamed' : null, name));
    return node;
  };
  const ends = dEl('div', 'q-ends');
  if (q.from) ends.append(end('from', q.idle ? sayd('Last from') : sayd('From'), q.from), dEl('i', 'q-arrow', '→'), end('to', q.idle ? sayd('Last to') : sayd('To'), q.to, !q.toNamed));
  const way = dEl('div', 'q-way');
  if (q.bars) for (const b of q.bars) {
    const row = dEl('div', 'q-ready');
    row.append(dEl('span', 'label', b.name), quantumBar(b.p / 100, false), dEl('b', null, `${b.p}%`));
    way.append(row);
  } else if (!q.idle) {
    // A jump given up has no last distance to set against the whole: no bar.
    if (q.progress !== null) way.append(quantumBar(q.progress, true));
    const figures = dEl('div', 'q-figures');
    if (q.left) figures.append(dEl('b', null, sayd('{d} left', { d: q.left })));
    if (q.total) figures.append(dEl('span', null, q.left ? sayd('of {d}', { d: q.total }) : q.total));
    if (q.progress !== null && q.phase === 'travelling') figures.append(dEl('span', 'q-share', `${Math.round(q.progress * 100)}%`));
    way.append(figures);
  }
  const foot = dEl('div', 'q-foot');
  const clock = dEl('div', 'q-clock ' + q.tone);
  clock.append(dEl('b', null, q.big));
  if (q.small) clock.append(dEl('small', null, q.small));
  foot.append(clock);
  if (q.fuel) {
    const fuel = dEl('div', 'q-fuel' + (q.fuel.warn ? ' warn' : ''));
    const head = dEl('span', 'label', sayd('Quantum fuel'));
    head.append(dEl('b', null, q.fuel.text));
    fuel.append(head, quantumBar(q.fuel.ratio, false));
    foot.append(fuel);
  }
  box.replaceChildren(...[ends, way, foot].filter(n => n.childElementCount));
}
function quantumBar(share, ship) {
  const bar = dEl('div', 'q-bar' + (ship ? ' trip' : ''));
  const p = Math.max(0, Math.min(1, share || 0)) * 100;
  const fill = dEl('i', 'fill');
  fill.style.width = `${p.toFixed(1)}%`;
  bar.append(fill);
  if (ship) { const craft = dEl('i', 'craft'); craft.style.left = `${p.toFixed(1)}%`; bar.append(craft); }
  return bar;
}

/* ---------- the map widget ----------
   map3d.js, as the Map page draws it, fed by map-scene.js instead of the
   dashboard. It draws when something it shows has changed and not otherwise:
   there is no loop and no turning by itself, so a map standing beside the
   game takes nothing from the graphics card, and one in a jump draws twice
   a second. The data behind it (/api/map) is asked for once, and again when
   the place has moved to a system it has nothing for. */
const MAP_FPS = 30;
const mapw = { data: null, print: '', asked: 0, scene: null, drawnScene: null, view: null, mounting: false, failed: null, told: null, logged: null, system: null, liveKey: '', framed: false, before: null, own: false };
function mapFrame(jump) {
  const state = qwd.state;
  const active = jump && jump.phase !== 'idle' ? jump : null;
  // Aligning in open space names no system: the one on show stands.
  const system = QwMapScene.systemOf(state, active) || (active ? mapw.system : null);
  if (!system) return null;
  const atlas = mapw.data?.nodes || [];
  // The last place the game itself named, for open space, until the log names another.
  if ((state?.locationId || null) !== mapw.logged) { mapw.logged = state?.locationId || null; mapw.told = null; }
  mapw.told = QwMapScene.toldPlace(state, atlas) || mapw.told;
  if (mapw.data && mapw.scene?.system !== system) mapw.scene = QwMapScene.model(mapw.data, system, { density: 'quiet' });
  mapw.system = system;
  const scene = mapw.scene;
  const here = QwMapScene.here(state, atlas, scene, mapw.told);
  const line = QwMapScene.jumpLine(active, scene, here?.spot);
  const card = active ? {
    kicker: { aligning: sayd('Aligning for'), travelling: sayd('In quantum to'), arrived: sayd('Arrived at'), stopped: sayd('Dropped out short of') }[active.phase],
    title: active.to || sayd('A place the game did not name'),
    clock: active.phase === 'travelling' ? active.eta || '—' : active.phase === 'aligning' ? sayd('CAL {n}%', { n: active.calibration }) : null,
    note: [active.left && sayd('{d} left', { d: active.left }), active.took && sayd('Jump took {t}', { t: active.took }), line.note].filter(Boolean).join(' · ') || null,
  } : { kicker: here?.last ? sayd('Now in') : sayd('You are at'), title: here?.title || system, clock: null, note: here?.note || (scene ? sayd('No place named yet') : null) };
  // In a jump the ship on the line is the pilot, and the place it left is
  // not where they are, whatever the last answer still says.
  const travelling = active?.phase === 'travelling';
  const spot = !here?.spot || (travelling && line.travel) ? null : travelling ? { ...here.spot, label: sayd('LAST KNOWN PLACE') } : here.spot;
  return { system, scene, here: spot, travel: line.travel, card, phase: active?.phase || 'idle' };
}
function drawMapCard(map) {
  if (!map) return;
  if (changed('mapCard', [map.card, map.phase])) {
    const c = map.card;
    const head = dEl('div', 'map-words');
    head.append(dEl('span', 'label', c.kicker), dEl('b', null, c.title));
    if (c.note) head.append(dEl('em', null, c.note));
    $d('map-card').replaceChildren(...[head, c.clock ? dEl('b', 'map-clock', c.clock) : null].filter(Boolean));
  }
  const problem = mapw.failed || (!mapw.data ? sayd('Reading the map…') : !map.scene?.bodies.length ? sayd('Get the community data in Settings to draw this system.') : null);
  $d('map-problem').hidden = !problem;
  $d('map-problem').textContent = problem || '';
  if (!mapw.view) { if (!problem && !mapw.mounting) mountMap(); return; }
  if (mapw.drawnScene !== map.scene) {
    mapw.drawnScene = map.scene;
    mapw.view.update(map.scene);
    mapw.liveKey = '';
    mapw.framed = false;
    mapw.own = mapw.view.stand(savedView());
  }
  const live = { here: map.here, travel: map.travel, stops: [], points: [] };
  const key = JSON.stringify([live.here, live.travel]);
  if (key !== mapw.liveKey) { mapw.liveKey = key; mapw.view.live(live); }
  // A jump is framed end to end, then the view goes back to where it was.
  if (map.travel && !mapw.framed) {
    mapw.framed = true;
    mapw.before = mapw.view.view();
    mapw.view.frame([map.travel.from, map.travel.to]);
  } else if (map.phase === 'idle' && mapw.framed) {
    mapw.framed = false;
    if (!mapw.own || !mapw.view.stand(mapw.before)) mapw.view.home();
  }
}
function mountMap() {
  mapw.mounting = true;
  const ready = window.QWMap3D ? Promise.resolve() : new Promise((resolve, reject) => {
    window.addEventListener('qwmap3d-ready', resolve, { once: true });
    const script = document.createElement('script');
    script.type = 'module'; script.src = 'map3d.js';
    script.onerror = () => reject(new Error('The 3D map did not load.'));
    document.head.append(script);
  });
  const nothing = () => {};
  const host = $d('map-stage');
  ready.then(() => {
    // Taken out of its panel while this loaded.
    if (host.isConnected === false) return;
    mapw.view = window.QWMap3D.mount(host, { place: nothing, body: nothing, move: nothing, leave: nothing, open: item => mapw.view.focus(item), story: nothing, empty: nothing }, { fps: MAP_FPS });
    // The pilot's own turn of the map is kept for this window and nothing
    // here moves it again but a jump, which gives it back.
    let settle = null;
    const moved = () => { clearTimeout(settle); settle = setTimeout(() => { if (!mapw.framed) { mapw.own = true; saveView(mapw.view.view()); } }, 1200); };
    for (const type of ['pointerup', 'wheel']) host.addEventListener(type, moved, { passive: true, capture: true });
    renderWidget();
  }).catch(error => {
    console.error('map widget', error);
    mapw.failed = sayd('The 3D map needs WebGL, which this window did not give.');
    renderWidget();
  });
}
const viewKey = () => 'qw-widget-view-' + (qww.key || 'map');
function savedView() { try { return JSON.parse(localStorage.getItem(viewKey()) || 'null'); } catch { return null; } }
function saveView(view) { try { localStorage.setItem(viewKey(), JSON.stringify(view)); } catch { /* lasts this visit */ } }
async function loadMapData() {
  // Asked again only for what may have come since: the server reads the game
  // files for its first half minute, and the community data can be fetched
  // while the window is open.
  if (Date.now() - mapw.asked < (mapw.scene?.bodies.length ? 1800000 : 15000)) return;
  mapw.asked = Date.now();
  try {
    const data = await getJson('/api/map', 20000);
    // The same places again build nothing: a scene is some hundred globes and lines.
    const print = JSON.stringify([data.nodes?.length, Object.keys(data.positions || {}), Object.values(data.landmarks || {}).map(l => l.length)]);
    if (print !== mapw.print) { mapw.print = print; mapw.data = data; mapw.scene = null; }
  } catch { /* asked again in a while */ }
}

/* ---------- data ---------- */
const FEED_URLS = { now: '/api/now', telemetry: '/api/telemetry', live: '/api/live' };
async function askFeed(feed, now) {
  const every = QwDisplay.feedsEvery(shownWidgets(), feed, { reading: qwd.reading, live: qwd.live, closed: QwMfd.gameClosed(qwd.state), jumping: qww.jumping });
  if (!every || qww.busy[feed] || now - qww.asked[feed] < every - 60) return false;
  qww.busy[feed] = true; qww.asked[feed] = now;
  try {
    const answer = await getJson(FEED_URLS[feed], 4000);
    qww.okAt = Date.now();
    if (feed === 'now') qwd.state = answer;
    else if (feed === 'telemetry') { qwd.reading = answer; qwd.readAt = Date.now(); }
    else takeLive(answer);
  } catch {
    // Kept, to age out (feedHealth) or be called lost (widgetFrame).
    if (feed === 'live') takeLive(null);
  } finally { qww.busy[feed] = false; }
  return true;
}
async function askWidget() {
  const now = Date.now();
  // Answers that come together are drawn once.
  const asked = await Promise.all([askFeed('now', now), askFeed('telemetry', now), askFeed('live', now), shownWidgets().includes('map') ? loadMapData() : null, qwp.on ? askKeys(now) : null]);
  const steps = qwp.on ? qwp.cells.map(c => c.own.step) : [qww.step];
  // A refusal on a key is taken down again when its time is up.
  if (asked.includes(true) || steps.some(step => step?.since && step.active) || (qwp.on && qwk.said.size)) renderWidget();
}
/* Hidden in a browser, the page asks for nothing, as the whole display does.
   Hidden by the desktop app it has to go on listening, or it could never say
   that it has something again. A hidden page's own timers slow to one a
   minute, so the beat comes from a worker, which nobody slows. */
function watchHidden() {
  const hidden = document.hidden;
  for (const cell of widgetCells()) inCell(cell, () => $d('display').classList.toggle('paused', hidden));
  if (!qwp.on) $d('display').classList.toggle('paused', hidden);
  if (!hidden) {
    qww.beat?.terminate(); qww.beat = null;
    qwd.drawn = {};
    for (const cell of qwp.cells) cell.drawn = {};
    askWidget();
  } else if (inHost() && !qww.beat && typeof Worker === 'function') {
    qww.beat = new Worker(URL.createObjectURL(new Blob(['setInterval(() => postMessage(0), 1000)'], { type: 'text/javascript' })));
    qww.beat.onmessage = () => { askWidget(); };
  }
}

/* ---------- starting ---------- */
/* Every widget by name, with what it shows and a link: for trying them in a
   browser, and for a tablet, which has no tray to open one from. */
function widgetIndex(asked) {
  document.title = 'Quantum Wake · Widgets';
  document.documentElement.classList.add('widget-index');
  const page = dEl('main', 'index');
  page.append(dEl('h1', null, sayd('Cockpit widgets')));
  page.append(dEl('p', asked ? 'warn' : null, asked ? sayd('There is no widget called “{id}”. These are the ones there are.', { id: asked })
    : sayd('Each fills the window it is in. The desktop app opens them in small windows of their own; here they open in this browser.')));
  const list = dEl('ul');
  for (const w of QwDisplay.WIDGETS) {
    const link = dEl('a', null, sayd(w.name));
    link.href = `display.html?widget=${w.id}`;
    const li = dEl('li');
    li.append(link, dEl('span', null, sayd(w.about)), dEl('small', null, `${w.w} × ${w.h}${w.footing === 'ship' ? ' · ' + sayd('in a ship') : w.footing === 'foot' ? ' · ' + sayd('on foot') : ''}`));
    list.append(li);
  }
  page.append(list);
  $d('display').hidden = true;
  document.body.append(page);
}
function makeWidgetNodes() {
  const root = $d('display');
  const quantum = dEl('section'), map = dEl('section'), stage = dEl('div'), card = dEl('div'), problem = dEl('p');
  quantum.id = 'widget-quantum'; map.id = 'widget-map'; stage.id = 'map-stage'; card.id = 'map-card'; problem.id = 'map-problem';
  quantum.setAttribute('aria-label', sayd('Quantum travel'));
  map.setAttribute('aria-label', sayd('3D map'));
  problem.hidden = true;
  map.append(card, stage, problem);
  root.append(quantum, map);
}
function loadScript(src) {
  return new Promise((resolve, reject) => {
    const script = document.createElement('script');
    script.src = src; script.onload = resolve; script.onerror = () => reject(new Error(src));
    document.head.append(script);
  });
}
async function bootWidget(id) {
  loadSettings();
  if (id === 'panel') return bootPanel();
  if (!QwDisplay.widgetNamed(id)) { widgetIndex(id === 'index' ? null : id); return; }
  const url = new URLSearchParams(location.search);
  qww.id = id;
  qww.key = url.get('key') || '';
  qww.opened = Date.now();
  document.title = `Quantum Wake · ${sayd(QwDisplay.widgetNamed(id).name)}`;
  document.documentElement.classList.add('widget');
  const root = $d('display');
  root.dataset.widget = id;
  root.dataset.shape = qwd.shape = 'widget';
  makeWidgetNodes();
  $d('settings-open').hidden = true;
  if (id === 'map') await loadScript('map-scene.js');
  qww.example = url.get('example') === '1';
  renderWidget();
  window.addEventListener('resize', () => { renderWidget(); refit3d(); });
  if (qww.example) {
    if (id === 'map') loadMapData().then(renderWidget);
    return;
  }
  document.addEventListener('visibilitychange', watchHidden);
  askWidget();
  if (document.hidden) watchHidden();
  setInterval(() => { if (!document.hidden) askWidget(); }, 500);
}
