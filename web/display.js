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
};
const $d = id => document.getElementById(id);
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
const tone = r => (r == null ? '' : r < .25 ? 'danger' : r < .5 ? 'warn' : '');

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
    for (const extra of [h.law, h.armistice ? sayd('Armistice') : null]) if (extra) where.append(dEl('i', 'dot', '·'), dEl('span', null, extra));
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
function flightColumn(f) {
  const out = [];
  const [speed, unit] = speedParts(f.gauge.speed);
  // The ship's state under the speed: landed, the gear, the modes. FLYING
  // is the headline's word already.
  const gear = f.gauge.gear === 'DEPLOYED' ? sayd('GEAR DOWN') : f.gauge.gear === 'RETRACTED' ? sayd('GEAR UP') : f.gauge.gear ? sayd('GEAR MOVING') : null;
  const state = [f.gauge.landed ? f.status : null, ...(f.modes || []), gear].filter(Boolean);
  out.push(reading(sayd('Speed'), speed, unit, 'lead', state.join(' · ') || null));
  if (f.height) {
    const low = f.gauge.gearUpLow;
    out.push(reading(f.height.radar ? sayd('Radar altitude') : sayd('Altitude'), QwMfd.heightText(f.height.metres), QwMfd.heightUnit(f.height.metres), low ? 'warn' : ''));
    const sinking = f.height.radar && f.climb < -5 && f.height.metres < 300;
    out.push(reading(sayd('Climb'), signed(f.climb || 0), 'm/s', sinking ? 'warn' : ''));
  } else if (f.drive) {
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
    const css = document.createElement('link');
    css.rel = 'stylesheet'; css.href = 'viewer3d.css';
    document.head.append(css);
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
  const host = $d('model3d');
  // Laid out but unseen while it loads: the viewer sizes its canvas from the
  // host, and a host left display:none measures nothing and draws at 1x1.
  host.hidden = false;
  host.classList.add('loading');
  loadViewer().then(viewer => viewer.mountLoadout(host, wanted, { flat: false })).then(view => {
    if (model3d !== mine) { view.dispose(); return; }
    mine.view = view;
    host.classList.remove('loading');
    $d('ship').classList.add('modelled');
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
function drawAlerts(m) {
  const box = $d('alerts');
  const slots = ALERT_SLOTS[qwd.shape] || 6;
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

/* ---------- putting it together ---------- */
function columns(m) {
  if (m.mode === 'ship') return [flightColumn(m.fly), protectionColumn(m.fly)];
  if (m.mode === 'foot') return [bodyLeft(m.body), [...bodyRight(m.body), ...suitReading(m.suit)]];
  return [[], []];
}
function render() {
  if (document.hidden) return;
  const now = Date.now();
  const { telemetry } = QwDisplay.telemetryNow(qwd.reading, qwd.readAt, now);
  const locked = !!(qwd.live?.enabled && qwd.live?.status?.combat?.target);
  qwd.flight = QwMfd.flightStep(qwd.flight, { telemetry, locked, now });
  const m = QwDisplay.model({ state: qwd.state, telemetry: qwd.reading === undefined ? undefined : telemetry, flight: qwd.flight, look: stillNow() ? 'still' : '', now });
  const root = $d('display');
  root.dataset.mode = m.mode;
  root.dataset.view = m.mode === 'ship' ? m.fly.view : '';
  root.classList.toggle('still', stillNow());
  drawHead(m);
  const square = qwd.shape === 'square';
  $d('packed').hidden = !square || m.mode === 'none';
  if (square) drawPacked(m);
  else {
    if (changed('columns', [m.mode, m.fly && { ...m.fly, alerts: null }, m.body, m.suit])) {
      const [left, right] = columns(m);
      $d('left').replaceChildren(...left);
      $d('right').replaceChildren(...right);
    }
    drawShip(m);
    drawGauges(m);
  }
  // The packed page carries its own lamps; on foot it has none.
  if (!square || m.mode !== 'ship') drawAlerts(m);
  else if (changed('alerts', 'packed')) $d('alerts').replaceChildren();
  const message = $d('message');
  message.hidden = !m.message;
  message.textContent = m.message || '';
}

function applyShape() {
  const next = QwDisplay.shape(window.innerWidth, window.innerHeight);
  if (next !== qwd.shape) {
    qwd.shape = next;
    $d('display').dataset.shape = next;
    // Another shape draws other modules: start them all afresh.
    qwd.drawn = {};
    qwd.alertNodes.clear();
    render();
  }
  refit3d();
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
  try { qwd.live = await getJson('/api/live', 4000); } catch { qwd.live = null; } finally { liveBusy = false; }
}
function startStream() {
  if (typeof EventSource !== 'function') return;
  const stream = new EventSource('/api/stream');
  stream.onmessage = event => {
    try { qwd.state = JSON.parse(event.data); } catch { return; }
    render();
  };
  window.addEventListener('beforeunload', () => stream.close());
}

function wireSettings() {
  const dialog = $d('settings');
  const still = $d('set-still'), look = $d('set-look');
  $d('settings-open').addEventListener('click', () => {
    still.checked = qwd.settings.still;
    look.value = qwd.settings.look;
    if (typeof dialog.showModal === 'function') dialog.showModal(); else dialog.setAttribute('open', '');
  });
  still.addEventListener('change', () => { qwd.settings.still = still.checked; saveSettings(); render(); });
  look.addEventListener('change', () => { qwd.settings.look = look.value === '3d' ? '3d' : ''; saveSettings(); qwd.drawn.hull = null; render(); });
}

function bootDisplay() {
  loadSettings();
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
  pollTelemetry();
  setInterval(() => { pollTelemetry(); pollLive(); }, 500);
}
bootDisplay();
