/* The cockpit display (1.4.17): draws QwDisplay.model, and nothing else.
   Built like the MFD page: mfd-core.js for the models, mfd-draw.js for the
   drawings it shares with the MFD and the Now page, its own data plumbing,
   and none of app.js. Each module is redrawn only when its own part of the
   model changes, and the moving parts are CSS on nodes kept between
   redraws, so a frame that changes the speed rewrites one figure and the
   streaks never restart. */
'use strict';
const qwd = {
  state: null,            // /api/stream: the Now page's live state
  reading: undefined,     // /api/telemetry, undefined until the first answer
  readAt: null,
  live: null,             // /api/live, for a lock read off the screen
  flight: QwMfd.flightIdle(),
  drawn: {},              // each module's last key
  shape: null,
  settings: { still: false, look: '' },
  alertNodes: new Map(),
  // Which modules (1.4.41): the app's saved layouts, the one this screen
  // wears, this screen's own when it could not save, and the settings' draft.
  layouts: [],
  pick: '',
  own: null,
  edit: null,
  note: '',
  gridKey: '',
  squeezeKey: '',
  squeezed: new Set(),
  fitting: false,
  shaping: false,
  situationNow: 'cruise',
  trail: [],
  gunNames: {},
};
/* Where an id is looked for: the page, or the one widget of a panel that is
   being drawn (display-panel.js inCell). Whatever outlives a draw - a promise,
   a listener - takes its node first and keeps it. */
let qwScope = document;
const $d = id => qwScope.getElementById(id);
const sayd = QwMfd.say;
const { svgPart } = QwMfdDraw;

function dEl(tag, cls, text) {
  const node = document.createElement(tag);
  if (cls) node.className = cls;
  if (text !== undefined && text !== null) node.textContent = text;
  return node;
}

/* Settings are this browser's: a tablet by the stick and the PC's second
   monitor want different things. The URL can set them too, so the desktop
   window and a bookmark can ask for a still display without a click. */
const SETTINGS_KEY = 'qw-display';
function loadSettings() {
  let saved = {};
  try { saved = JSON.parse(localStorage.getItem(SETTINGS_KEY) || '{}') || {}; } catch { saved = {}; }
  const url = new URLSearchParams(location.search);
  qwd.settings = {
    still: url.has('still') ? url.get('still') !== '0' : !!saved.still,
    look: url.has('look') ? (url.get('look') === '3d' ? '3d' : '') : (saved.look === '3d' ? '3d' : ''),
    // See-through (1.4.35): the URL's alone, and only the desktop window
    // asks for it - in a browser or on a tablet there is nothing behind the
    // page to see, and a clear page there is only a black one.
    clear: url.get('clear') === '1',
  };
  document.documentElement.classList.toggle('clear', qwd.settings.clear);
}
function saveSettings() {
  try { localStorage.setItem(SETTINGS_KEY, JSON.stringify(qwd.settings)); } catch { /* a private window keeps them for the visit */ }
}
// Reduced motion is the system's word and beats the page's.
const reducedMotion = () => !!window.matchMedia?.('(prefers-reduced-motion: reduce)')?.matches;
const stillNow = () => qwd.settings.still || reducedMotion();

/* Changed since last drawn? Each module keeps its own key, so the clock
   ticking does not redraw the ship. */
function changed(name, value) {
  const key = JSON.stringify(value);
  if (qwd.drawn[name] === key) return false;
  qwd.drawn[name] = key;
  return true;
}

const fmt = n => Math.round(Number(n) || 0).toLocaleString('en-US');
const tone = r => (r == null ? '' : r < QwMfd.LEVELS.shieldWatch / 2 ? 'danger' : r < QwMfd.LEVELS.shieldWatch ? 'warn' : '');

/* ---------- the headline and the contract ---------- */
function drawHead(m) {
  const h = m.head;
  if (changed('head', h)) {
    $d('source').textContent = h.source || '';
    $d('clock').textContent = h.clock ? sayd('Session {clock}', { clock: h.clock }) : '';
    $d('doing').textContent = h.text;
    $d('maker').textContent = h.maker || '';
    const where = $d('where');
    where.replaceChildren();
    h.where.forEach((part, i) => {
      if (i) where.append(dEl('i', 'sep', '›'));
      where.append(i === h.where.length - 1 ? dEl('b', null, part) : document.createTextNode(part));
    });
    for (const extra of [h.law, h.armistice ? sayd('Armistice') : null, h.lastKnown]) if (extra) where.append(dEl('i', 'dot', '·'), dEl('span', null, extra));
    if (h.crime) where.append(dEl('span', 'chip danger', sayd('CRIME STAT {n}', { n: h.crime })));
  }
  const c = m.contract;
  if (changed('contract', c)) {
    const box = $d('contract');
    box.hidden = !c;
    box.replaceChildren();
    if (!c) return;
    box.append(dEl('p', 'kicker', [sayd('Tracking'), c.giver].filter(Boolean).join(' · ')), dEl('p', 'title', c.title));
    if (c.objective) box.append(dEl('p', 'next', sayd('Next: {objective}', { objective: c.objective })));
    const foot = dEl('p', 'progress');
    if (c.total) {
      const steps = dEl('span', 'steps');
      for (let i = 0; i < Math.min(c.total, 8); i++) steps.append(dEl('i', i < c.done ? 'done' : ''));
      foot.append(steps, dEl('span', null, sayd('{done} of {total}', { done: c.done, total: c.total })));
    }
    if (c.left) foot.append(dEl('b', 'left', c.left));
    if (c.total || c.left) box.append(foot);
  }
}

/* ---------- a reading: a name over a figure and its unit ---------- */
function reading(label, value, unit, cls = '', note = null) {
  const box = dEl('div', 'reading' + (cls ? ' ' + cls : ''));
  box.append(dEl('span', 'label', label));
  const v = dEl('span', 'value');
  v.append(dEl('b', null, value));
  if (unit) v.append(dEl('small', null, unit));
  box.append(v);
  if (note) box.append(dEl('em', 'note', note));
  return box;
}

const speedParts = n => { const a = Math.abs(Number(n) || 0); return a >= 10000 ? [(a / 1000).toFixed(1), 'km/s'] : [fmt(a), 'm/s']; };
const signed = n => `${n > 0 ? '+' : n < 0 ? '−' : ''}${Math.abs(n).toFixed(1)}`;
const SHIELD_INITIAL = { front: 'F', back: 'B', left: 'L', right: 'R' };

/* The left of the ship: how it is flying. Speed always; the height and
   climb where the game sends a height (near a planet); in open space the
   quantum drive, which is the way out whether cruising or fighting. */
function flightColumn(f, on = null) {
  const out = [];
  const want = id => !on || on.has(id);
  const [speed, unit] = speedParts(f.gauge.speed);
  // The ship's state under the speed: landed, the gear, the modes. FLYING
  // is the headline's word already.
  const gear = f.gauge.gear === 'DEPLOYED' ? sayd('GEAR DOWN') : f.gauge.gear === 'RETRACTED' ? sayd('GEAR UP') : f.gauge.gear ? sayd('GEAR MOVING') : null;
  const state = [f.gauge.landed ? f.status : null, ...(f.modes || []), gear].filter(Boolean);
  if (want('flight')) out.push(reading(sayd('Speed'), speed, unit, 'lead', state.join(' · ') || null));
  if (f.height && want('flight')) {
    const low = f.gauge.gearUpLow;
    out.push(reading(f.height.radar ? sayd('Radar altitude') : sayd('Altitude'), QwMfd.heightText(f.height.metres), QwMfd.heightUnit(f.height.metres), low ? 'warn' : ''));
    const sinking = f.height.radar && f.climb < -5 && f.height.metres < 300;
    out.push(reading(sayd('Climb'), signed(f.climb || 0), 'm/s', sinking ? 'warn' : ''));
  } else if (f.drive && !f.height && want('quantum')) {
    const d = f.drive;
    const lines = [d.destination && '→ ' + d.destination, [d.distance, d.eta && sayd('ETA {t}', { t: d.eta })].filter(Boolean).join(' · ')].filter(Boolean);
    const box = reading(sayd('Quantum'), d.word, '', 'word' + (d.word === sayd('READY') ? ' lit' : d.word === sayd('OFF') ? ' dim' : ''));
    for (const line of lines) box.append(dEl('em', 'note', line));
    if (!lines.length && d.spool && d.word !== sayd('READY')) box.append(dEl('em', 'note', sayd('Spool {p}%', { p: d.spool })));
    out.push(box);
  }
  return out;
}

/* The right of the ship: what it can still take. */
function protectionColumn(f) {
  const out = [];
  const sh = f.shields || {};
  const named = (sh.faces || []).filter(x => x.name && x.name !== 'all');
  let shields;
  if (sh.powered === false) shields = reading(sayd('Shields'), sayd('OFF'), '', 'lead warn');
  else if (sh.level) shields = reading(sayd('Shields'), sh.level.text.replace('%', ''), '%', 'lead ' + tone(sh.level.ratio));
  else shields = reading(sayd('Shields'), '—', '', 'lead dim', sayd('Not sent'));
  if (named.length) {
    const faces = dEl('div', 'faces');
    for (const face of named) {
      const cell = dEl('span', 'face ' + tone(face.ratio));
      cell.append(dEl('i', null, SHIELD_INITIAL[face.name] || '?'), dEl('b', null, face.text.replace('%', '')));
      faces.append(cell);
    }
    shields.append(faces);
  }
  out.push(shields);
  if (f.hull) out.push(reading(sayd('Hull'), f.hull.text.replace('%', ''), f.hull.ratio === null ? '' : '%', f.hull.level === 'danger' ? 'danger' : f.hull.level === 'warn' ? 'warn' : ''));
  if (f.counts?.length) {
    const box = dEl('div', 'reading counts');
    box.append(dEl('span', 'label', sayd('Countermeasures')));
    const row = dEl('span', 'value');
    for (const c of f.counts) {
      const cell = dEl('span', 'count' + (c.warn ? ' warn' : ''));
      cell.append(dEl('small', null, c.label), dEl('b', null, c.value));
      row.append(cell);
    }
    box.append(row);
    out.push(box);
  }
  return out;
}

/* Rings under the ship: shares as full rings, G as an open dial on its
   scale, the shapes the Now page's gauges use so a share never reads as a
   scale. The third is quantum fuel cruising and the guns ready in a fight,
   as on the MFD's packed page. */
function gaugeSvg(g) {
  const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
  svg.setAttribute('viewBox', g.dial ? '0 0 120 112' : '0 0 120 120');
  svg.setAttribute('class', 'instruments gauge' + (g.warn ? ' warn' : ''));
  svg.setAttribute('role', 'img');
  svg.setAttribute('aria-label', `${g.label} ${g.text}`);
  if (g.dial) {
    QwMfdDraw.drawDial(svg, { cx: 60, cy: 64, r: 40, ratio: g.ratio, value: g.text, unit: g.unit || '', label: '', ticks: [[0, '0'], [.5], [1, '10']], warn: g.warn, max: g.peak });
  } else {
    QwMfdDraw.drawRing(svg, { cx: 60, cy: 56, r: 44, ratio: g.ratio ?? 0, value: g.text, label: '', warn: g.warn && !g.danger, danger: !!g.danger });
  }
  return svg;
}
function gaugeList(m) {
  if (m.mode === 'ship') {
    const f = m.fly, fight = f.view === 'fight';
    const g = f.gauge;
    const third = fight
      ? (f.guns && { id: 'guns', label: sayd('Guns ready'), ratio: f.guns.count ? f.guns.ready / f.guns.count : 0, text: `${f.guns.ready}/${f.guns.count}`, warn: f.guns.ready < f.guns.count })
      : f.quantumFuel && { id: 'qt', ...f.quantumFuel, label: sayd('Quantum fuel') };
    return [f.boost && { id: 'boost', ...f.boost, label: sayd('Boost') }, f.hydrogen && { id: 'hydrogen', ...f.hydrogen, label: sayd('Hydrogen') }, third,
      { id: 'g', dial: true, label: g.gMax ? sayd('G · peak {g}', { g: Math.abs(g.gMax).toFixed(1) }) : sayd('G-force'), ratio: Math.min(1, Math.abs(g.g) / 10),
        text: Math.abs(g.g).toFixed(1), warn: Math.abs(g.g) >= 7, peak: g.gMax ? Math.min(1, Math.abs(g.gMax) / 10) : null }].filter(Boolean);
  }
  if (m.mode === 'foot') {
    return m.body.rings.filter(r => r.kind === 'nutrition' || r.kind === 'hydration')
      .map(r => ({ id: r.kind, label: r.kind === 'nutrition' ? sayd('Food') : sayd('Water'), ratio: r.ratio, text: r.text, warn: r.level === 'warn' || r.level === 'danger', danger: r.level === 'danger' }));
  }
  return [];
}
function drawGauges(m) {
  const list = gaugeList(m);
  if (!changed('gauges', list)) return;
  const row = $d('gauges');
  row.replaceChildren(...list.map(g => {
    const cell = dEl('div', 'gauge-cell ' + g.id);
    cell.append(gaugeSvg(g), dEl('span', 'label', g.label));
    return cell;
  }));
  row.dataset.count = String(list.length);
}

/* ---------- the body, on foot ---------- */
function bodyLeft(b) {
  const ring = id => b.rings.find(r => r.kind === id);
  const out = [];
  const health = ring('health');
  if (health) out.push(reading(sayd('Health'), health.text.replace('%', ''), health.ratio === null ? '' : '%', 'lead ' + (health.level === 'danger' ? 'danger' : health.level === 'warn' ? 'warn' : '')));
  if (b.heart !== null) {
    const box = reading(sayd('Heart rate'), String(b.heart), sayd('bpm'), 'heart');
    const beat = (60 / Math.min(220, Math.max(30, b.heart || 60))).toFixed(2);
    // A heart that beats at the rate read, still when the display is.
    const icon = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
    icon.setAttribute('viewBox', '0 0 24 24');
    icon.setAttribute('class', 'beat');
    icon.setAttribute('aria-hidden', 'true');
    icon.style.setProperty('--beat', beat + 's');
    svgPart(icon, 'path', { d: 'M12 21s-8-5-8-11.2A4.4 4.4 0 0 1 12 7.3a4.4 4.4 0 0 1 8 2.5C20 16 12 21 12 21z' });
    box.querySelector('.value')?.prepend(icon);
    out.push(box);
  }
  if (b.temperature !== null) out.push(reading(sayd('Body temperature'), b.temperature, '°C'));
  return out;
}
function bodyRight(b) {
  const out = [];
  const oxygen = b.rings.find(r => r.kind === 'oxygen');
  if (oxygen) out.push(reading(sayd('Oxygen'), oxygen.text.replace('%', ''), oxygen.ratio === null ? '' : '%', 'lead ' + (oxygen.level === 'danger' ? 'danger' : oxygen.level === 'warn' ? 'warn' : '')));
  if (b.outside !== null) out.push(reading(sayd('Outside'), String(b.outside), '°C'));
  if (b.air !== null) out.push(reading(sayd('Air'), b.air ? sayd('Breathable') : sayd('None'), '', 'word ' + (b.air ? 'ok' : 'danger')));
  if (b.radiation) out.push(reading(sayd('Radiation'), String(b.radiation), '', 'danger'));
  return out;
}
/* The suit against the air outside, the Now panel's foot line, under the
   body's readings: it is about what the pilot is wearing, not a lamp. */
function suitReading(suit) {
  if (!suit) return [];
  return [reading(sayd('Suit'), suit.text, '', 'word suit ' + (suit.tone || ''))];
}

/* ---------- the centre: the ship, or you ---------- */
const FIGURE_PATH = 'M32 9a6 6 0 1 0 0 12 6 6 0 0 0 0-12zM19 57V41c0-7.5 5.5-13 13-13s13 5.5 13 13v16M26 57V45M38 57V45';
const WHY_WORDS = { lock: 'LOCK', missile: 'MISSILE', hit: 'HIT', shields: 'SHIELDS HIT', hull: 'HULL HIT' };

function drawCompass() {
  const svg = $d('compass');
  if (svg.childElementCount) return;
  // The rose turns under a fixed notch: the nose is always up.
  const rose = svgPart(svg, 'g', { class: 'rose' });
  // Outside the shield ring (r 158), so a face's arc never runs over a tick.
  for (let d = 0; d < 360; d += 5) {
    const major = d % 30 === 0;
    svgPart(rose, 'line', { x1: 200, y1: major ? 15 : 19, x2: 200, y2: 27, class: major ? 'tick major' : 'tick', transform: `rotate(${d} 200 200)` });
  }
  for (const [d, word] of [[0, 'N'], [90, 'E'], [180, 'S'], [270, 'W']]) {
    // Placed by trigonometry rather than a turned group, so CSS can keep each letter upright as the rose turns.
    const x = 200 + 190 * Math.sin(d * Math.PI / 180), y = 200 - 190 * Math.cos(d * Math.PI / 180);
    svgPart(rose, 'text', { x: x.toFixed(1), y: (y + 5).toFixed(1), class: 'cardinal' + (word === 'N' ? ' north' : ''), 'text-anchor': 'middle' }, word);
  }
  svgPart(svg, 'path', { d: 'M192 -14h16l-8 11z', class: 'lubber' });
}

/* The motion layer: kept for the page's life, its look set by attributes,
   so a redraw changes a band and never restarts an animation. */
function drawMotion(motion) {
  const box = $d('motion');
  if (!box.childElementCount) {
    const streaks = dEl('div', 'streaks');
    for (let i = 0; i < 12; i++) streaks.append(dEl('i'));
    const climb = dEl('div', 'climb');
    for (let i = 0; i < 3; i++) climb.append(dEl('i'));
    box.append(streaks, dEl('div', 'glow'), dEl('div', 'flare'), climb);
  }
  const m = motion || { band: 0, climb: 0, boost: false };
  box.dataset.band = String(m.band);
  box.dataset.climb = String(m.climb);
  box.dataset.boost = m.boost ? '1' : '0';
}

/* The 3D look: the game's own model from straight above, painted, drawn
   once and then still (viewer3d.js mountLoadout, as the Now panel's 3D
   look). The flat hull stays underneath until it is in, and for good when
   the install has no model the viewer reads or there is no WebGL.
   A setting, not the default: it puts a WebGL view beside the game, where
   the outline costs nothing. Until 1.4.32 it also left the ship at about a
   third of the disc and above its centre; that was the stage, not the
   framing (viewer3d.js MOUNT_STAGE), and the view is measured again
   whenever the window changes size (applyShape), so the hull fills the
   ring as the outline does in every layout. */
let model3d = null, viewerLoading = null;
function loadViewer() {
  if (window.QW3D) return Promise.resolve(window.QW3D);
  viewerLoading ??= new Promise((resolve, reject) => {
    window.addEventListener('qw3d-ready', () => resolve(window.QW3D), { once: true });
    const script = document.createElement('script');
    script.type = 'module'; script.src = 'viewer3d.js';
    script.onerror = () => { viewerLoading = null; reject(new Error('The 3D view did not load.')); };
    document.head.append(script);
  });
  return viewerLoading;
}
function drop3d() {
  model3d?.view?.dispose?.();
  model3d = null;
  const host = $d('model3d');
  host.replaceChildren(); host.hidden = true;
  $d('ship').classList.remove('modelled');
}
function draw3d(cls) {
  const wanted = cls && qwd.settings.look === '3d' && typeof window.WebGL2RenderingContext === 'function' ? cls : null;
  if ((model3d?.cls ?? null) === wanted) return;
  drop3d();
  if (!wanted) return;
  const mine = model3d = { cls: wanted, view: null };
  const host = $d('model3d'), figure = $d('ship');
  // Once wherever it is drawn: a panel's widget sees no style from outside it.
  if (!figure.dataset.viewer) {
    figure.dataset.viewer = '1';
    const css = document.createElement('link');
    css.rel = 'stylesheet'; css.href = 'viewer3d.css';
    (qwScope === document ? document.head : qwScope).append(css);
  }
  // Laid out but unseen while it loads: the viewer sizes its canvas from the
  // host, and a host left display:none measures nothing and draws at 1x1.
  host.hidden = false;
  host.classList.add('loading');
  loadViewer().then(viewer => viewer.mountLoadout(host, wanted, { flat: false })).then(view => {
    if (model3d !== mine) { view.dispose(); return; }
    mine.view = view;
    host.classList.remove('loading');
    figure.classList.add('modelled');
  }).catch(() => {
    if (model3d !== mine) return;
    model3d = { cls: wanted, view: null, failed: true };
    host.replaceChildren(); host.hidden = true; host.classList.remove('loading');
  });
}

function drawShip(m) {
  const figure = $d('ship');
  const f = m.fly;
  // The hull: the game's own outline of this spacecraft, or one traced from
  // its model (mfd-draw.js drawShieldHull), else the drawn one.
  const cls = m.mode === 'ship' ? f.shields?.ship || null : m.mode === 'none' ? (m.head.ship?.cls && !m.head.ship.ground ? m.head.ship.cls : null) : null;
  if (changed('hull', [m.mode, cls])) {
    const svg = $d('hull');
    svg.replaceChildren();
    if (m.mode === 'foot') {
      const g = svgPart(svg, 'g', { transform: 'translate(200 200) scale(3.4) translate(-32 -33)' });
      svgPart(g, 'path', { d: FIGURE_PATH, class: 'figure' });
    } else if (m.mode === 'ship' || m.head.ship) {
      QwMfdDraw.drawShieldHull(svg, 200, 200, 236, cls);
    }
  }
  draw3d(m.mode === 'ship' ? cls : null);

  // The faces round it, or on foot one ring for health.
  const sh = f?.shields || null;
  const health = m.body?.rings.find(r => r.kind === 'health') || null;
  const ringModel = m.mode === 'ship' ? { faces: sh.faces, level: sh.level, powered: sh.powered, view: f.view }
    : m.mode === 'foot' ? { health: health ? [health.ratio, health.level] : null } : null;
  if (changed('faces', [m.mode, ringModel])) {
    const svg = $d('faces');
    svg.replaceChildren();
    svg.setAttribute('class', 'instruments faces' + (sh?.powered === false ? ' off' : '') + (m.mode === 'ship' ? ' ' + f.view : ''));
    svgPart(svg, 'circle', { cx: 200, cy: 200, r: 144, class: 'disc' });
    const r = 158;
    if (m.mode === 'ship') {
      if (!QwMfdDraw.drawFaceRing(svg, 200, 200, r, sh)) {
        if (sh.level?.ratio != null) QwMfdDraw.drawFaceRing(svg, 200, 200, r, { faces: [{ ...sh.level, name: 'all' }] });
        else svgPart(svg, 'circle', { cx: 200, cy: 200, r, class: 'face-none' });
      }
    } else if (m.mode === 'foot' && health) {
      svgPart(svg, 'circle', { cx: 200, cy: 200, r, class: 'face-track' });
      const share = Math.max(0, Math.min(1, health.ratio ?? 0));
      const cls2 = 'face-level' + (health.level === 'danger' ? ' danger' : health.level === 'warn' ? ' warn' : '');
      if (share >= .999) svgPart(svg, 'circle', { cx: 200, cy: 200, r, class: cls2 });
      else if (share > .01) svgPart(svg, 'path', { d: QwMfdDraw.dialArc(200, 200, r, 0, 360 * share), class: cls2 });
    } else {
      svgPart(svg, 'circle', { cx: 200, cy: 200, r, class: 'face-none' });
    }
  }

  // The heading under the nose, only when the game sends one.
  drawCompass();
  const heading = m.mode === 'ship' ? f.heading : null;
  // An SVG element has no hidden property: the attribute it is.
  $d('compass').toggleAttribute('hidden', heading === null || heading === undefined);
  if (heading !== null && heading !== undefined) figure.style.setProperty('--heading', `${-heading}deg`);
  drawMotion(m.mode === 'ship' && !stillNow() ? m.motion : null);

  // Over it: why this is a fight, or the approach, or the heading.
  const top = m.mode === 'ship' && f.view === 'fight' ? { cls: 'fight', text: `${sayd('FIGHT')} · ${sayd(WHY_WORDS[f.why] || 'ON')}` }
    : m.mode === 'ship' && f.view === 'landing' ? { cls: 'landing', text: sayd('LANDING') }
      : heading !== null && heading !== undefined ? { cls: 'lit', text: `${sayd('HDG')} ${String(heading).padStart(3, '0')}°` } : null;
  if (changed('shipWords', top)) {
    const t = $d('ship-top');
    t.className = top?.cls || '';
    t.textContent = top?.text || '';
  }
}

/* ---------- the lamps that are lit ----------
   Only the lit ones, most serious first, each saying its system in words
   and its state by shape as well as colour: a warning filled, a caution
   outlined, a flashing one framed twice. A lamp that lights pops in; the
   ones already lit stay where they are, so nothing jumps under the eye. */
const ALERT_SLOTS = { wide: 6, strip: 4, square: 4, tall: 4 };
// A widget has the slots its window was measured for (QwDisplay.widgetFit).
const alertSlots = () => (qwd.shape === 'widget' ? (qww.fit?.cols || 1) * (qww.fit?.rows || 4) : ALERT_SLOTS[qwd.shape] || 6);
function drawAlerts(m) {
  const box = $d('alerts');
  const slots = alertSlots();
  const lit = m.alerts.lit;
  const shown = lit.length > slots ? lit.slice(0, slots - 1) : lit;
  const rest = lit.slice(shown.length);
  // A caution that has stood is said here, not popped (1.4.25, QwMfd.flightAlerts).
  const standing = m.alerts.standing || [];
  const quiet = m.mode === 'none' ? '' : !lit.length ? (m.mode === 'foot' ? sayd('Vitals in the green')
    : standing.length ? sayd('Steady: {lamps}', { lamps: standing.map(a => a.name).join(' · ') })
    : !m.alerts.sent ? sayd('Warning lamps not sent') : sayd('No caution or warning')) : '';
  if (!changed('alerts', [shown, rest.length, quiet, m.mode])) return;
  const keep = new Set();
  const nodes = shown.map(a => {
    const key = a.id + '|' + a.name;
    keep.add(key);
    let node = qwd.alertNodes.get(key);
    if (!node) {
      node = dEl('div', 'alert pop');
      node.append(dEl('b', null, a.name));
      node.addEventListener('animationend', () => node.classList.remove('pop'), { once: true });
      qwd.alertNodes.set(key, node);
    }
    node.className = `alert ${a.level}${a.flash ? ' flash' : ''}${node.classList.contains('pop') ? ' pop' : ''}`;
    node.setAttribute('aria-label', `${a.name} ${a.level === 'warning' ? sayd('warning') : sayd('caution')}${a.flash ? ' ' + sayd('flashing') : ''}`);
    return node;
  });
  for (const key of [...qwd.alertNodes.keys()]) if (!keep.has(key)) qwd.alertNodes.delete(key);
  if (rest.length) {
    const more = dEl('div', 'alert more ' + (rest.some(a => a.level === 'warning') ? 'warning' : 'caution'));
    more.append(dEl('b', null, sayd('+{count} more', { count: rest.length })));
    nodes.push(more);
  }
  if (quiet) nodes.push(dEl('p', 'quiet', quiet));
  box.replaceChildren(...nodes);
}

/* ---------- the packed page, for a corner or a phone ----------
   The MFD's own FLIGHT page, drawn by the MFD's own code, without its
   buttons: on a small screen it already says everything in 400 units. */
function drawPacked(m) {
  const figure = $d('packed');
  const key = [m.mode, m.fly, m.body, m.message];
  if (!changed('packed', key)) return;
  figure.replaceChildren();
  if (m.mode === 'ship') {
    QwMfdDraw.drawFlightInstruments(figure, m.fly);
    QwMfdDraw.drawQuantumLine(figure, m.fly);
  } else if (m.mode === 'foot') {
    QwMfdDraw.drawBodyInstruments(figure, m.body);
  }
}

/* ---------- the small cards (1.4.41) ----------
   Target, guns and power: readings the MFD already models, for the pilot
   with no MFD to put them on. Small, in a column of their own beside the
   protection readings, so ticking one does not shrink the big figures. */
const STANCE_WORDS = { hostile: 'HOSTILE', friendly: 'FRIENDLY', neutral: 'NEUTRAL' };
const HULL_WORDS = { sound: 'Hull sound', damaged: 'Hull damaged', critical: 'Hull critical' };
const rangeParts = km => (km < 1 ? [String(Math.round(km * 1000)), 'm'] : [km.toFixed(km < 10 ? 2 : 1), 'km']);
function cardBox(cls, title, chip, chipCls) {
  const box = dEl('div', 'card ' + cls);
  const kicker = dEl('p', 'kicker', title);
  if (chip) kicker.append(dEl('span', 'chip' + (chipCls ? ' ' + chipCls : ''), chip));
  box.append(kicker);
  return box;
}
function targetCardNode(t) {
  const locked = t?.state === 'locked';
  const box = cardBox('target' + (locked && t.stance ? ' ' + t.stance : ''), sayd('Target'), locked && t.stance ? sayd(STANCE_WORDS[t.stance]) : null, t?.stance === 'hostile' ? 'danger' : t?.stance === 'friendly' ? 'ok' : '');
  if (!locked) {
    // Why there is nothing, rather than a blank: the lock comes off the
    // game's screen, never the stream.
    const why = t?.state === 'off' ? sayd('Read off the game’s screen, which is off here: Log → Read from the game.')
      : t?.state === 'unknown' ? sayd('Waiting for the screen reader.') : null;
    box.append(dEl('p', 'big dim', sayd('Nothing locked')));
    if (why) box.append(dEl('p', 'line', why));
    return box;
  }
  if (t.cls) {
    // The hull's own outline (1.4.48): its game icon, else the one traced
    // from its model. A class here is a printed name or a guess at 60% or
    // better, the Target page's rule; a guess is drawn fainter, as its
    // name beside it says "Likely".
    const img = document.createElement('img');
    img.className = 'hull-pic' + (t.guessed ? ' guess' : '');
    img.alt = '';
    img.src = '/api/fleet/outline/' + encodeURIComponent(t.cls);
    img.addEventListener?.('error', () => img.remove());
    box.append(img);
  }
  box.append(dEl('p', 'name' + (t.guessed ? ' guess' : ''), t.name));
  if (Number.isFinite(t.rangeKm)) {
    const [value, unit] = rangeParts(t.rangeKm);
    const big = dEl('p', 'big');
    big.append(dEl('b', null, value), dEl('small', null, unit));
    if (t.closure) big.append(dEl('em', 'closure ' + t.closure.dir, t.closure.dir === 'holding' ? sayd('holding') : sayd(t.closure.dir === 'closing' ? 'closing {rate} m/s' : 'opening {rate} m/s', { rate: t.closure.rate })));
    box.append(big);
  }
  const facts = [t.disabled ? sayd('Disabled') : Number.isFinite(t.speedMs) ? sayd('{speed} m/s', { speed: fmt(t.speedMs) }) : null, t.hull ? sayd(HULL_WORDS[t.hull]) : null].filter(Boolean);
  if (facts.length) {
    const line = dEl('p', 'line');
    facts.forEach((fact, i) => { if (i) line.append(dEl('i', 'dot', '·')); line.append(dEl('span', i && t.hull === 'critical' ? 'danger' : i && t.hull === 'damaged' ? 'warn' : null, fact)); });
    box.append(line);
  }
  const sig = dEl('p', 'sig');
  for (const s of t.signature || []) { const cell = dEl('span'); cell.append(dEl('small', null, s.label), dEl('b', null, s.value)); sig.append(cell); }
  box.append(sig);
  return box;
}
const GUN_WORDS = { ready: 'ready', held: 'powered', off: 'off' };
function gunsCardNode(g) {
  const list = g && !g.message && g.guns ? g.guns : [];
  const box = cardBox('guns', sayd('Guns'), list.length ? sayd('{ready}/{n} ready', { ready: g.ready, n: list.length }) : null, list.length && g.ready < list.length ? 'warn' : '');
  if (!list.length) { box.append(dEl('p', 'big dim', sayd('No guns in the frame'))); return box; }
  const rows = dEl('ul', 'gun-list');
  // A gun that will not fire first: it is the one worth the glance.
  const order = { off: 0, held: 1, ready: 2 };
  const shown = [...list].sort((a, b) => order[a.state] - order[b.state]);
  for (const gun of shown.slice(0, 6)) {
    const li = dEl('li', gun.state);
    li.append(dEl('i', 'lamp'), dEl('span', 'gun', gun.name), dEl('small', null, [gun.size ? 'S' + gun.size : null, sayd(GUN_WORDS[gun.state])].filter(Boolean).join(' · ')));
    rows.append(li);
  }
  if (shown.length > 6) rows.append(dEl('li', 'more', sayd('+{count} more', { count: shown.length - 6 })));
  box.append(rows);
  if (g.group) box.append(dEl('p', 'line', sayd('Group: {name}', { name: g.group })));
  return box;
}
function powerCardNode(p) {
  const box = cardBox('power', sayd('Power'));
  if (!p?.sent) { box.append(dEl('p', 'big dim', sayd('Not sent')), dEl('p', 'line', sayd('This ship sends no power switches.'))); return box; }
  const chips = dEl('p', 'systems');
  for (const sys of p.systems) chips.append(dEl('span', 'sys' + (sys.on ? ' on' : ' off'), sys.name));
  box.append(chips);
  // Said, since a row of chips all off reads like a card that failed to load.
  if (p.dark) box.append(dEl('p', 'line', sayd('Everything is switched off.')));
  if (p.pips) {
    // The pips are read off the game's power screen, the one figure here the stream does not send.
    const pips = dEl('div', 'pips' + (p.pips.stale ? ' stale' : ''));
    for (const c of p.pips.columns) {
      const col = dEl('span', 'pip-col');
      const bar = dEl('span', 'pip-bar');
      const total = Math.max(c.total || 0, c.lit || 0);
      for (let i = total - 1; i >= 0; i--) bar.append(dEl('i', i < c.lit ? 'lit' : null));
      col.append(bar, dEl('small', null, c.name));
      pips.append(col);
    }
    box.append(pips);
    if (p.pips.age !== null) box.append(dEl('p', 'line', sayd('Pips read off the screen {s} s ago', { s: p.pips.age })));
  }
  return box;
}
const CARD_NODES = { target: m => targetCardNode(m.target), guns: m => gunsCardNode(m.guns), power: m => powerCardNode(m.power) };
function drawCards(m, ids) {
  if (!changed('cards', [ids, ids.includes('target') ? m.target : null, ids.includes('guns') ? m.guns : null, ids.includes('power') ? m.power : null])) return;
  $d('extra').replaceChildren(...ids.map(id => CARD_NODES[id](m)));
  $d('extra').dataset.count = String(ids.length);
}

/* ---------- putting it together ---------- */
function columns(m, on) {
  if (m.mode === 'ship') return [flightColumn(m.fly, on), on.has('protection') ? protectionColumn(m.fly) : []];
  if (m.mode === 'foot') return [on.has('body') ? bodyLeft(m.body) : [], [...(on.has('body') ? bodyRight(m.body) : []), ...(on.has('suit') ? suitReading(m.suit) : [])]];
  return [[], []];
}
/* The packed page is the MFD's own drawing, whole: it shows while any of
   the modules it draws is ticked, and cannot be cut into them. */
const PACKED_PARTS = { ship: ['flight', 'quantum', 'picture', 'protection', 'gauges'], foot: ['picture', 'body', 'gauges'] };
const CARD_ORDER = ['target', 'guns', 'power'];
const REGION_NODES = { head: 'head', left: 'left', ship: 'ship-cell', right: 'right', extra: 'extra', gauges: 'gauges', alerts: 'alerts', packed: 'packed' };

/* What is drawn this moment: the game's, or while the settings show a
   situation the game is not in, the example of it. */
function frameModel(now) {
  const { telemetry } = QwDisplay.telemetryNow(qwd.reading, qwd.readAt, now);
  const locked = !!(qwd.live?.enabled && qwd.live?.status?.combat?.target);
  qwd.flight = QwMfd.flightStep(qwd.flight, { telemetry, locked, now });
  const look = stillNow() ? 'still' : '';
  const real = QwDisplay.model({ state: qwd.state, telemetry: qwd.reading === undefined ? undefined : telemetry, flight: qwd.flight, look, now,
    live: qwd.live === null ? undefined : qwd.live, trail: qwd.trail, gunNames: qwd.gunNames });
  qwd.situationNow = QwDisplay.situationOf(real);
  const edit = qwd.edit;
  if (!edit || (real.mode !== 'none' && qwd.situationNow === edit.situation)) return { m: real, example: false, telemetry };
  const ex = QwDisplay.example(edit.situation, { state: qwd.state, now });
  return { m: QwDisplay.model({ state: ex.state, telemetry: ex.reading, flight: ex.flight, look, now, live: ex.live, trail: ex.trail, gunNames: qwd.gunNames }), example: true, telemetry };
}

function render() {
  if (document.hidden) return;
  const now = Date.now();
  const { m, example, telemetry } = frameModel(now);
  const situation = QwDisplay.situationOf(m);
  const chosen = QwDisplay.selection(shownLayout(), situation);
  // A new selection, shape or footing measures the room afresh, and so does
  // a card that grew: a lock taken fills the target card. So does the
  // window's size, within a shape too: a card dropped for room comes back
  // when the window is made bigger, as the settings promise, and one that
  // no longer fits a window made smaller goes.
  const squeezeKey = JSON.stringify([qwd.shape, window.innerWidth, window.innerHeight, situation, chosen, m.mode, m.target?.state, m.guns?.guns?.length, !!m.power?.pips, !!m.power?.sent]);
  if (squeezeKey !== qwd.squeezeKey) { qwd.squeezeKey = squeezeKey; qwd.squeezed = new Set(); qwd.fitting = true; }
  const on = new Set(chosen.filter(id => !qwd.squeezed.has(id)));
  const root = $d('display');
  root.dataset.mode = m.mode;
  root.dataset.view = m.mode === 'ship' ? m.fly.view : '';
  root.dataset.situation = situation;
  root.classList.toggle('still', stillNow());
  root.classList.toggle('example', example);
  const badge = $d('example');
  badge.hidden = !example;
  badge.textContent = example ? sayd('EXAMPLE · {situation} · not your readings', { situation: sayd(QwDisplay.SITUATIONS.find(s => s.id === situation)?.name || '') }) : '';

  drawHead(m);
  const contractShown = on.has('contract') && !!m.contract;
  $d('headline').hidden = !on.has('head');
  $d('contract').hidden = !contractShown;
  // Shown by what is ticked while there is nothing to read (menus, closed),
  // as before 1.4.41, and by what has something in it once there is.
  const waiting = m.mode === 'none';
  const present = { head: on.has('head') || contractShown, gauges: on.has('gauges'), alerts: on.has('alerts') };
  const square = qwd.shape === 'square';
  if (square) {
    present.packed = !waiting && PACKED_PARTS[m.mode].some(id => on.has(id));
    if (present.packed) drawPacked(m);
    present.gauges = false;
  } else {
    if (changed('columns', [m.mode, [...on], m.fly && { ...m.fly, alerts: null }, m.body, m.suit])) {
      const [left, right] = columns(m, on);
      $d('left').replaceChildren(...left);
      $d('right').replaceChildren(...right);
    }
    present.left = waiting ? on.has('flight') || on.has('quantum') : $d('left').childElementCount > 0;
    present.right = waiting ? on.has('protection') : $d('right').childElementCount > 0;
    present.ship = on.has('picture');
    if (present.ship) drawShip(m);
    else if (model3d) drop3d();
    if (present.gauges) drawGauges(m);
  }
  const cards = m.mode === 'ship' ? CARD_ORDER.filter(id => on.has(id)) : [];
  present.extra = cards.length > 0;
  if (present.extra) drawCards(m, cards);
  if (cards.includes('guns')) askGunNames(QwMfd.weaponNamesWanted(example ? null : telemetry));
  // The packed page in a ship carries its own lamps, PULL UP among them, so
  // there the row is not drawn as well. Only where there is a packed page:
  // with none of its modules ticked there is none, and a set of the headline
  // and the lamps had an empty row where MISSILE and PULL UP should be. On
  // foot the packed page has no lamps, and every other shape has no packed
  // page, so the row draws them.
  if (present.packed && m.mode === 'ship') present.alerts = false;
  if (!present.alerts) { if (changed('alerts', 'off')) $d('alerts').replaceChildren(); }
  else drawAlerts(m);
  layOut(present);
  drawLink(now);
  const message = $d('message');
  message.hidden = !m.message;
  message.textContent = m.message || '';
  if (qwd.fitting) fitRoom(chosen);
  if (qwd.edit) drawSettings();
}

/* The grid for what is there (QwDisplay.grid): a region with nothing in it
   takes no track, so a module switched off gives its room to the others. */
function layOut(present) {
  for (const [region, id] of Object.entries(REGION_NODES)) $d(id).hidden = !present[region];
  const deep = qwd.shape === 'strip' && window.innerWidth / window.innerHeight < 4.5;
  const g = QwDisplay.grid(qwd.shape, present, { deep });
  const key = JSON.stringify(g);
  if (key === qwd.gridKey) return;
  qwd.gridKey = key;
  const root = $d('display');
  root.style.gridTemplateColumns = g.columns;
  root.style.gridTemplateRows = g.rows;
  root.style.gridTemplateAreas = g.areas;
  root.style.justifyContent = g.justify || '';
  $d('message').style.gridArea = g.message;
  // The 3D view is framed for its box, and the box has just changed; a
  // resize frames it once itself (applyShape).
  if (!qwd.shaping) refit3d();
}

/* More cards than the window holds: drop them one at a time, power first,
   until nothing spills, and say so in the settings. Measured once per
   selection and shape, not per frame, so the display never flickers
   between two answers as a figure grows a digit. */
function fitRoom(chosen) {
  qwd.fitting = false;
  // The cards' own box, the gauges pushed into each other, or a strip
  // pushed past the window's edge. Not the headline: it ends in an ellipsis
  // whatever is ticked.
  const over = (id, down) => { const n = $d(id); return !n.hidden && (n.scrollWidth > n.clientWidth + 2 || (down && n.scrollHeight > n.clientHeight + 2)); };
  const spills = () => over('extra', true) || over('gauges', false) || over('display', true);
  if (!spills()) return;
  const next = QwDisplay.SQUEEZE.find(id => chosen.includes(id) && !qwd.squeezed.has(id));
  if (!next) return;
  qwd.squeezed.add(next);
  qwd.fitting = true;
  qwd.drawn.cards = null;
  render();
}

function applyShape() {
  if (qwd.edit) fitBeside();
  qwd.shaping = true;
  try { reshape(); } finally { qwd.shaping = false; }
  refit3d();
}
function reshape() {
  const next = QwDisplay.shape(window.innerWidth, window.innerHeight);
  if (next !== qwd.shape) {
    qwd.shape = next;
    $d('display').dataset.shape = next;
    // Another shape draws other modules: start them all afresh.
    qwd.drawn = {};
    qwd.gridKey = '';
    qwd.squeezeKey = '';
    qwd.alertNodes.clear();
    render();
  } else {
    // The same shape at another size: a strip dragged across 4.5:1 changes
    // its rows, and in any shape the cards are measured for the new room.
    render();
  }
}

/* The model is drawn once for the box it was mounted in. A window resized,
   or dragged from wide to a strip, keeps the same hull, so draw3d keeps the
   view, and without this the canvas would be stretched from the old size
   rather than framed for the new one. */
function refit3d() {
  const view = model3d?.view;
  if (!view || view.disposed) return;
  view.resize?.();
  view.frameTop?.();
}

/* ---------- data ----------
   The Now page's live state over the stream, the telemetry as the MFD asks
   for it (every half second, the server keeps two seconds), and the screen
   reader's lock for the fight view. Nothing is asked while the page is
   hidden, and nothing is ever written: every call here is a GET. */
async function getJson(url, timeout) {
  const response = await fetch(url, { signal: AbortSignal.timeout(timeout) });
  if (!response.ok) throw new Error(String(response.status));
  return response.json();
}
let telemetryBusy = false, liveBusy = false, liveAt = 0;
async function pollTelemetry() {
  if (document.hidden || telemetryBusy) return;
  telemetryBusy = true;
  try {
    qwd.reading = await getJson('/api/telemetry', 3000);
    qwd.readAt = Date.now();
  } catch {
    // Kept: QwDisplay.telemetryNow lets it age out like the MFD does.
    if (qwd.reading === undefined) qwd.reading = null;
  } finally { telemetryBusy = false; render(); }
}
async function pollLive() {
  if (document.hidden || liveBusy) return;
  // Asked as often as the MFD asks while the screen is read, and rarely when it is not.
  const every = qwd.live && !qwd.live.enabled ? 12000 : 1500;
  if (Date.now() - liveAt < every - 250) return;
  liveBusy = true; liveAt = Date.now();
  let live = null;
  try { live = await getJson('/api/live', 4000); } catch { /* no reader, no lock */ } finally { liveBusy = false; }
  takeLive(live);
}
function takeLive(live) {
  qwd.live = live;
  // The lock's last ranges, for closing or opening (QwMfd.closure): kept
  // for the lock that is up, and let go when it goes.
  const km = qwd.live?.enabled ? qwd.live?.status?.combat?.target?.rangeKm : null;
  if (Number.isFinite(km)) {
    const at = Date.now();
    qwd.trail = [...qwd.trail.filter(p => at - p.at < 12000), { km, at }];
  } else qwd.trail = [];
}
/* The guns by their names, from the game's catalogue, as the MFD asks
   (GET /api/mfd/weapons). Until a name comes, the class is read as words. */
let gunNamesAsked = '', gunNamesAt = 0;
async function askGunNames(wanted) {
  const key = wanted.join(',');
  if (!key) return;
  const now = Date.now();
  if (key === gunNamesAsked && (wanted.every(w => qwd.gunNames[w]) || now - gunNamesAt < 30000)) return;
  gunNamesAsked = key;
  gunNamesAt = now;
  try { qwd.gunNames = { ...qwd.gunNames, ...(await getJson('/api/mfd/weapons?cls=' + encodeURIComponent(key), 8000)) }; } catch { /* the classes read as words will do */ }
}
/* The live state over the stream. The server sends it every second, so a
   stream silent for longer than a few is as lost as one that failed: a
   tablet waking from sleep keeps a socket that will never speak again, and
   an EventSource the server refused has given up for good. Either way the
   headline, the contract and the clock would stand on the last state with
   nothing saying so - the telemetry ages out by itself (feedHealth), this
   did not. So a failure closes the stream and a fresh one is opened after a
   wait that grows to a quarter of a minute, never two at once, and the
   display says the link is lost until a state arrives. */
const STREAM_SILENT_MS = 5000;
const STREAM_RETRY_MS = [1000, 2000, 4000, 8000, 15000];
const streamLink = { source: null, at: null, opened: 0, down: false, tries: 0, retry: null };
function startStream() {
  if (typeof EventSource !== 'function') return;
  streamLink.retry = null;
  const source = streamLink.source = new EventSource('/api/stream');
  streamLink.opened = Date.now();
  source.onmessage = event => {
    if (streamLink.source !== source) return;
    try { qwd.state = JSON.parse(event.data); } catch { return; }
    streamLink.at = Date.now();
    streamLink.down = false;
    streamLink.tries = 0;
    render();
  };
  source.onerror = () => { if (streamLink.source === source) dropStream(); };
}
function dropStream() {
  streamLink.source?.close();
  streamLink.source = null;
  streamLink.down = true;
  if (streamLink.retry === null) {
    streamLink.retry = setTimeout(startStream, STREAM_RETRY_MS[Math.min(streamLink.tries, STREAM_RETRY_MS.length - 1)]);
    streamLink.tries++;
  }
  render();
}
/* Run with the telemetry poll: a stream that has said nothing for too long
   is dropped, which is what opens the next one. */
function watchStream(now = Date.now()) {
  if (streamLink.source && now - (streamLink.at ?? streamLink.opened) > STREAM_SILENT_MS) dropStream();
}
const linkLost = (now = Date.now()) => streamLink.down || (streamLink.at !== null && now - streamLink.at > STREAM_SILENT_MS);
/* Said over the display while the link is lost, and the headline dimmed:
   what it says is the last the app said, not now. Made here rather than in
   the page, since nothing else ever needs it. */
function drawLink(now) {
  const lost = linkLost(now);
  $d('display').classList.toggle('link-lost', lost);
  let badge = $d('link');
  if (!badge) {
    if (!lost) return;
    badge = dEl('p');
    badge.id = 'link';
    badge.setAttribute('role', 'status');
    $d('display').append(badge);
  }
  badge.hidden = !lost;
  badge.textContent = lost ? sayd('No link to Quantum Wake · reconnecting') : '';
}

/* ---------- layouts: which modules, saved by name (1.4.41) ----------
   Kept by the app, like the Now page's and the Actions page's, so a set
   built at the desk is the tablet's too; which one a screen wears is that
   browser's choice, since a tablet by the stick and a monitor across the
   desk want different things. A tablet cannot write to the app (LanGuard),
   so what it saves is kept in its own browser as "This screen's own". */
const LAYOUT_PICK_KEY = 'qw-display-layout', LAYOUT_OWN_KEY = 'qw-display-own', OWN_PICK = '\u0001own';
const QW_LAYOUT = "Quantum Wake’s";
function loadLayoutChoice() {
  try { qwd.pick = localStorage.getItem(LAYOUT_PICK_KEY) || ''; } catch { qwd.pick = ''; }
  try { qwd.own = JSON.parse(localStorage.getItem(LAYOUT_OWN_KEY) || 'null'); } catch { qwd.own = null; }
  if (!qwd.own || typeof qwd.own !== 'object') qwd.own = null;
}
function rememberPick(name) {
  qwd.pick = name || '';
  try { localStorage.setItem(LAYOUT_PICK_KEY, qwd.pick); } catch { /* lasts this visit */ }
}
function wornLayout() {
  if (qwd.pick === OWN_PICK) return qwd.own;
  return qwd.layouts.find(l => l.name === qwd.pick) || null;
}
const shownLayout = () => (qwd.edit ? qwd.edit.draft : wornLayout());
async function loadLayouts() {
  try {
    const answer = await getJson('/api/display/layouts', 4000);
    qwd.layouts = Array.isArray(answer?.layouts) ? answer.layouts.filter(l => l && typeof l.name === 'string') : [];
  } catch { /* the app's layouts stay as last read */ }
}
/* Each situation's set as the draft would draw it, to tell a change from
   none: a set ticked back to what it was is no change. */
const setsOf = layout => JSON.stringify(QwDisplay.SITUATIONS.map(s => QwDisplay.selection(layout, s.id)));
const dirty = () => !!qwd.edit && setsOf(qwd.edit.draft) !== setsOf(wornLayout());
function seedDraft() {
  const worn = wornLayout();
  qwd.edit.draft = { name: worn?.name || '', situations: { ...(worn?.situations || {}) } };
  qwd.edit.name = worn?.name || '';
}
/* Only the situations the pilot changed are kept: the rest follow Quantum
   Wake's, so a layout made for the fight alone does not freeze the others. */
function draftToSave(name) {
  const situations = {};
  for (const s of QwDisplay.SITUATIONS) if (!QwDisplay.isDefault(qwd.edit.draft, s.id)) situations[s.id] = QwDisplay.selection(qwd.edit.draft, s.id);
  return { name, situations };
}
async function postLayouts(layouts) {
  try {
    const response = await fetch('/api/display/layouts', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ layouts }) });
    if (!response.ok) return false;
    const answer = await response.json().catch(() => null);
    qwd.layouts = Array.isArray(answer?.layouts) ? answer.layouts : layouts;
    return true;
  } catch {
    return false;
  }
}
const lower = text => String(text || '').trim().toLowerCase();
async function saveDraft() {
  const name = String($d('set-name').value || '').trim().slice(0, 40);
  if (!name) return settingsNote(sayd('Give the layout a name to save it.'));
  if (lower(name) === lower(QW_LAYOUT) || lower(name) === 'quantum wake\'s') return settingsNote(sayd('Quantum Wake’s is the one that ships; save yours under another name.'));
  const layout = draftToSave(name);
  // Renaming the layout being changed replaces it rather than leaving a copy.
  const replacing = qwd.pick === OWN_PICK ? '' : qwd.edit.name;
  const list = [layout, ...qwd.layouts.filter(l => lower(l.name) !== lower(name) && (!replacing || lower(l.name) !== lower(replacing)))];
  if (await postLayouts(list)) {
    rememberPick(name);
    seedDraft();
    return settingsNote(sayd('Saved as “{name}”. Every screen can wear it.', { name }));
  }
  qwd.own = layout;
  try { localStorage.setItem(LAYOUT_OWN_KEY, JSON.stringify(layout)); } catch { /* lasts this visit */ }
  rememberPick(OWN_PICK);
  seedDraft();
  settingsNote(sayd('Kept on this device as “This screen’s own”. Layouts saved on the PC running Quantum Wake show on every screen; another device can wear them but not change them.'));
}
async function deleteWorn() {
  if (qwd.pick === OWN_PICK) {
    qwd.own = null;
    try { localStorage.removeItem(LAYOUT_OWN_KEY); } catch { /* gone for this visit */ }
  } else {
    const name = qwd.pick;
    if (!await postLayouts(qwd.layouts.filter(l => l.name !== name))) return settingsNote(sayd('Only the PC running Quantum Wake can delete a saved layout.'));
  }
  rememberPick('');
  seedDraft();
  settingsNote(sayd('Back to Quantum Wake’s.'));
}
function settingsNote(text) { qwd.note = text || ''; render(); }

/* The settings panel: a situation, its modules, and the layout they make.
   Not modal, so the display beside it shows each tick at once - drawn with
   example readings when the game is not in that situation. */
function drawSettings() {
  const edit = qwd.edit;
  if (!edit) return;
  const isDirty = dirty();
  const picker = $d('set-layout');
  const options = [['', QW_LAYOUT], ...qwd.layouts.map(l => [l.name, l.name]), ...(qwd.own ? [[OWN_PICK, sayd('This screen’s own')]] : [])];
  const optionsKey = JSON.stringify(options);
  if (picker.dataset.options !== optionsKey) {
    picker.dataset.options = optionsKey;
    picker.replaceChildren(...options.map(([value, label]) => { const o = dEl('option', null, label); o.value = value; return o; }));
  }
  picker.value = wornLayout() ? qwd.pick : '';
  // Another layout is not worn over unsaved ticks: save or cancel first.
  picker.disabled = isDirty;

  const tabsKey = JSON.stringify([edit.situation, qwd.situationNow, QwDisplay.SITUATIONS.map(s => QwDisplay.isDefault(edit.draft, s.id))]);
  const tabs = $d('set-situations');
  if (tabs.dataset.key !== tabsKey) {
    tabs.dataset.key = tabsKey;
    tabs.replaceChildren(...QwDisplay.SITUATIONS.map(s => {
      const b = dEl('button', 'tab' + (s.id === edit.situation ? ' on' : '') + (s.id === qwd.situationNow ? ' now' : ''), sayd(s.name));
      b.type = 'button';
      b.dataset.situation = s.id;
      b.setAttribute('role', 'tab');
      b.setAttribute('aria-selected', String(s.id === edit.situation));
      if (s.id === qwd.situationNow) b.title = sayd('The game is in this one now');
      if (!QwDisplay.isDefault(edit.draft, s.id)) b.append(dEl('i', 'mark', '•'));
      return b;
    }));
  }
  const sit = QwDisplay.SITUATIONS.find(s => s.id === edit.situation);
  $d('set-about').textContent = `${sayd(sit.about)} ${$d('display').classList.contains('example') ? sayd('Drawn with example readings: the game is not in this situation now.') : sayd('Drawn with your readings.')}`;

  const chosen = QwDisplay.selection(edit.draft, edit.situation);
  const listKey = JSON.stringify([edit.situation, chosen]);
  const list = $d('set-modules');
  if (list.dataset.key !== listKey) {
    list.dataset.key = listKey;
    list.replaceChildren(...QwDisplay.modulesFor(edit.situation).map(mod => {
      const li = dEl('li');
      const label = dEl('label');
      const box = document.createElement('input');
      box.type = 'checkbox';
      box.checked = chosen.includes(mod.id);
      box.dataset.module = mod.id;
      const words = dEl('span');
      words.append(dEl('b', null, mod.name), dEl('small', null, mod.about));
      label.append(box, words);
      li.append(label);
      return li;
    }));
  }
  const squeezed = QwDisplay.MODULES.filter(mod => qwd.squeezed.has(mod.id)).map(mod => sayd(mod.name));
  const room = $d('set-room');
  room.hidden = !squeezed.length;
  room.textContent = squeezed.length ? sayd('No room in this window for: {modules}. A wider window shows them.', { modules: squeezed.join(', ') }) : '';
  $d('set-default').disabled = QwDisplay.isDefault(edit.draft, edit.situation);
  const name = $d('set-name');
  if (name.dataset.seeded !== String(edit.seed)) { name.dataset.seeded = String(edit.seed); name.value = edit.name || sayd('My display'); }
  $d('set-cancel').disabled = !isDirty;
  $d('set-delete').hidden = isDirty || !wornLayout();
  $d('set-close').textContent = isDirty ? sayd('Discard and close') : sayd('Close');
  const note = $d('set-note');
  note.hidden = !qwd.note;
  note.textContent = qwd.note;
}

function openSettings() {
  qwd.edit = { situation: qwd.situationNow, draft: null, name: '', seed: Date.now() };
  qwd.note = '';
  seedDraft();
  $d('set-still').checked = qwd.settings.still;
  $d('set-look').value = qwd.settings.look;
  const dialog = $d('settings');
  if (typeof dialog.show === 'function') dialog.show(); else dialog.setAttribute('open', '');
  $d('settings-open').hidden = true;
  fitBeside();
  render();
  // A layout saved at the desk since this screen last asked.
  loadLayouts().then(render);
}
function closeSettings() {
  qwd.edit = null;
  qwd.note = '';
  const dialog = $d('settings');
  if (typeof dialog.close === 'function') dialog.close(); else dialog.removeAttribute('open');
  $d('settings-open').hidden = false;
  fitBeside();
  render();
}
/* The display drawn smaller beside the open panel, its layout untouched:
   the shape comes from the window, so the preview is the real thing. */
function fitBeside() {
  const panel = Math.min(380, window.innerWidth);
  const k = (window.innerWidth - panel - 8) / window.innerWidth;
  const beside = !!qwd.edit && k >= .45;
  // A phone has no room beside (1.4.43): until now the panel covered the
  // whole display there, and a tick could not be seen until it was closed.
  // The panel becomes a sheet over the lower part and the display is drawn
  // in what is left above it, still laid out for the whole window.
  const below = !!qwd.edit && !beside;
  document.body.classList.toggle('setting', beside);
  document.body.classList.toggle('setting-below', below);
  $d('settings').classList.toggle('below', below);
  document.body.style.setProperty('--k', beside ? k.toFixed(3) : below ? String(SHEET_ABOVE) : '1');
}
/* The share of the window's height left to the display above the sheet. */
const SHEET_ABOVE = .4;

function wireSettings() {
  const still = $d('set-still'), look = $d('set-look');
  $d('settings-open').addEventListener('click', openSettings);
  $d('set-close').addEventListener('click', closeSettings);
  document.addEventListener('keydown', event => { if (event.key === 'Escape' && qwd.edit) closeSettings(); });
  $d('set-side').addEventListener('click', () => {
    const left = $d('settings').classList.toggle('left');
    document.body.classList.toggle('panel-left', left);
  });
  $d('set-situations').addEventListener('click', event => {
    // The mark inside a tab can be what was clicked.
    const id = event.target?.dataset?.situation || event.target?.closest?.('[data-situation]')?.dataset.situation;
    if (!id || !qwd.edit) return;
    qwd.edit.situation = id;
    render();
  });
  $d('set-modules').addEventListener('change', event => {
    const id = event.target?.dataset?.module;
    if (!id || !qwd.edit) return;
    const sit = qwd.edit.situation;
    const set = new Set(QwDisplay.selection(qwd.edit.draft, sit));
    if (event.target.checked) set.add(id); else set.delete(id);
    qwd.edit.draft.situations = { ...qwd.edit.draft.situations, [sit]: QwDisplay.MODULES.map(mod => mod.id).filter(m => set.has(m)) };
    qwd.note = '';
    render();
  });
  $d('set-default').addEventListener('click', () => {
    if (!qwd.edit) return;
    const situations = { ...qwd.edit.draft.situations };
    delete situations[qwd.edit.situation];
    qwd.edit.draft.situations = situations;
    render();
  });
  $d('set-layout').addEventListener('change', () => {
    if (!qwd.edit || dirty()) return;
    rememberPick($d('set-layout').value);
    seedDraft();
    qwd.edit.seed = Date.now();
    settingsNote('');
  });
  $d('set-save').addEventListener('click', () => { if (qwd.edit) saveDraft().then(() => { if (qwd.edit) { qwd.edit.seed = Date.now(); render(); } }); });
  $d('set-cancel').addEventListener('click', () => { if (!qwd.edit) return; seedDraft(); qwd.edit.seed = Date.now(); settingsNote(''); });
  $d('set-delete').addEventListener('click', () => { if (qwd.edit) deleteWorn().then(() => { if (qwd.edit) { qwd.edit.seed = Date.now(); render(); } }); });
  still.addEventListener('change', () => { qwd.settings.still = still.checked; saveSettings(); render(); });
  look.addEventListener('change', () => { qwd.settings.look = look.value === '3d' ? '3d' : ''; saveSettings(); qwd.drawn.hull = null; render(); });
}

function bootDisplay() {
  // One module in a window of its own (1.4.84, display-widget.js).
  const widget = widgetAsked();
  if (widget) { bootWidget(widget); return; }
  // The whole display stays up whatever the game is doing, as it always has.
  tellHost('full', true);
  loadSettings();
  loadLayoutChoice();
  wireSettings();
  applyShape();
  window.addEventListener('resize', applyShape);
  // Hidden, nothing moves and nothing is asked; shown again, ask at once.
  document.addEventListener('visibilitychange', () => {
    $d('display').classList.toggle('paused', document.hidden);
    if (!document.hidden) { qwd.drawn = {}; pollTelemetry(); }
  });
  window.matchMedia?.('(prefers-reduced-motion: reduce)')?.addEventListener?.('change', render);
  startStream();
  window.addEventListener('beforeunload', () => { streamLink.source?.close(); streamLink.source = null; });
  pollTelemetry();
  loadLayouts().then(render);
  setInterval(() => { watchStream(); pollTelemetry(); pollLive(); }, 500);
  // A layout changed at the desk reaches a screen wearing it; not while
  // this screen's settings are open, where the list is being worked on.
  setInterval(() => { if (!document.hidden && !qwd.edit) loadLayouts().then(render); }, 30000);
}
bootDisplay();
