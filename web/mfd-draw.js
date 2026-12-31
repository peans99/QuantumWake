/* The drawn instruments, shared by the MFD panel and the dashboard's
   Instruments card (1.2.113). Moved out of mfd.js so the overlay can show a
   pilot without a Cougar the same FLIGHT and POWER pictures, drawn by the same
   code, rather than a second copy that would drift from the first. Needs
   mfd-core.js loaded first, for QwMfd. */
'use strict';
window.QwMfdDraw = (() => {
  const say = QwMfd.say;

  /* Drawn instruments for FLIGHT and POWER (1.2.84): a page of numbers in
     boxes read like a spreadsheet, and a cockpit display is read at a glance
     - the needle's angle, the ship's height over the ground, which part of the
     ship is lit. Built from SVG elements, not markup strings, so nothing the
     game sends is ever parsed as markup. */
  const svgNS = 'http://www.w3.org/2000/svg';
  function svgPart(parent, tag, attrs = {}, text) {
    const node = document.createElementNS(svgNS, tag);
    for (const [k, v] of Object.entries(attrs)) node.setAttribute(k, String(v));
    if (text !== undefined) node.textContent = text;
    parent.append(node);
    return node;
  }
  // A point on a dial: angle in degrees clockwise from twelve o'clock.
  const dialPoint = (cx, cy, r, deg) => [cx + r * Math.sin(deg * Math.PI / 180), cy - r * Math.cos(deg * Math.PI / 180)];
  function dialArc(cx, cy, r, from, to) {
    const [x1, y1] = dialPoint(cx, cy, r, from), [x2, y2] = dialPoint(cx, cy, r, to);
    return `M${x1.toFixed(1)} ${y1.toFixed(1)}A${r} ${r} 0 ${to - from > 180 ? 1 : 0} 1 ${x2.toFixed(1)} ${y2.toFixed(1)}`;
  }
  function drawDial(svg, { cx, cy, r, ratio, value, unit, label, ticks = [], warn = false, max = null, small = false }) {
    const from = -125, to = 125, sweep = to - from;
    svgPart(svg, 'path', { d: dialArc(cx, cy, r, from, to), class: 'track' });
    const at = from + sweep * Math.max(0, Math.min(1, ratio));
    if (ratio > 0.002) svgPart(svg, 'path', { d: dialArc(cx, cy, r, from, at), class: warn ? 'arc warn' : 'arc' });
    for (const [tick, text] of ticks) {
      const deg = from + sweep * tick;
      const [x1, y1] = dialPoint(cx, cy, r + 4, deg), [x2, y2] = dialPoint(cx, cy, r - 7, deg);
      svgPart(svg, 'line', { x1, y1, x2, y2, class: 'tick' });
      if (text !== undefined) {
        const [tx, ty] = dialPoint(cx, cy, r + 15, deg);
        svgPart(svg, 'text', { x: tx, y: ty + 4, class: 'scale', 'text-anchor': 'middle' }, text);
      }
    }
    if (max !== null && max > 0) {
      const deg = from + sweep * Math.min(1, max);
      const [x1, y1] = dialPoint(cx, cy, r + 6, deg), [x2, y2] = dialPoint(cx, cy, r - 9, deg);
      svgPart(svg, 'line', { x1, y1, x2, y2, class: 'max' });
    }
    const [nx, ny] = dialPoint(cx, cy, r - 12, at);
    svgPart(svg, 'line', { x1: cx, y1: cy, x2: nx, y2: ny, class: warn ? 'needle warn' : 'needle' });
    svgPart(svg, 'circle', { cx, cy, r: 4, class: 'hub' });
    // A small dial has no room inside: its figure goes under it.
    svgPart(svg, 'text', { x: cx, y: small ? cy + r + 20 : cy + r * .55, class: (small ? 'mid' : 'big') + (warn ? ' warn' : ''), 'text-anchor': 'middle' }, value);
    if (unit) svgPart(svg, 'text', { x: cx, y: cy + r * .55 + 16, class: 'unit', 'text-anchor': 'middle' }, unit);
    svgPart(svg, 'text', { x: cx, y: cy - r - (small ? 12 : 22), class: 'caption', 'text-anchor': 'middle' }, label);
  }
  /* FLIGHT (1.2.84, 1.4.16): the page a pilot leaves up beside Target. Three
     pictures of one model, by its view (QwMfd.flightStep): the approach is
     the dial-and-tape picture it always was; cruising and fighting are the
     ship from above in its shield faces with its readings round it. Under
     each, the lamps that are lit. */
  function drawFlightInstruments(figure, model) {
    if (model.view === 'landing' || !model.alerts) drawLandingInstruments(figure, model);
    else drawPackedFlight(figure, model);
    if (model.alerts) drawAlertBand(figure, model.alerts);
  }
  function drawLandingInstruments(figure, model) {
    const g = model.gauge;
    const svg = svgPart(figure, 'svg', { viewBox: '0 0 400 230', class: 'instruments flight landing', role: 'img',
      'aria-label': model.tiles.map(t => `${t.label} ${t.value}${t.unit ? ' ' + t.unit : ''}`).join(', ') });

    // Speed: a dial whose full scale follows the speed.
    const scale = g.speedScale;
    drawDial(svg, { cx: 92, cy: 128, r: 72, ratio: Math.abs(g.speed) / scale, value: String(Math.round(g.speed)), unit: 'm/s',
      label: say('SPEED'), ticks: [[0, '0'], [.25], [.5, String(scale / 2)], [.75], [1, String(scale)]] });

    // Radar altitude: a tape from the ground to 1 km, the ship drawn at its
    // height with its gear, and the landing band shaded.
    const top = 26, bottom = 206, x = 214, w = 34;
    const y = metres => bottom - (bottom - top) * QwMfd.altitudeAt(metres);
    svgPart(svg, 'text', { x: x + w / 2, y: top - 10, class: 'caption', 'text-anchor': 'middle' },
      g.high ? (g.high.radar ? say('R-ALT km') : say('ALT km')) : say('R-ALT'));
    if (!g.high) svgPart(svg, 'rect', { x, y: y(300), width: w, height: bottom - y(300), class: 'band' });
    svgPart(svg, 'rect', { x, y: top, width: w, height: bottom - top, class: g.high ? 'tape high' : 'tape' });
    if (!g.high) for (const m of [10, 30, 100, 300, 1000]) {
      svgPart(svg, 'line', { x1: x - 5, y1: y(m), x2: x, y2: y(m), class: 'tick' });
      svgPart(svg, 'text', { x: x - 8, y: y(m) + 4, class: 'scale', 'text-anchor': 'end' }, m >= 1000 ? '1k' : String(m));
    }
    for (let i = 0; i < 6; i++) svgPart(svg, 'line', { x1: x - 6 + i * 8, y1: bottom + 8, x2: x + 2 + i * 8, y2: bottom, class: 'ground' });
    svgPart(svg, 'line', { x1: x - 8, y1: bottom, x2: x + w + 8, y2: bottom, class: 'ground' });
    if (g.high) drawHighTape(svg, { top, bottom, x, w }, g.high);
    else if (g.radar === null) {
      svgPart(svg, 'text', { x: x + w / 2, y: (top + bottom) / 2, class: 'scale', 'text-anchor': 'middle',
        transform: `rotate(-90 ${x + w / 2} ${(top + bottom) / 2})` }, say('NO GROUND'));
    } else {
      const sy = g.landed ? bottom - 9 : Math.max(top + 4, y(g.radar));
      const sx = x + w / 2;
      const down = g.gear === 'DEPLOYED' || g.gear === 'DEPLOYING';
      const lowGearUp = g.gearUpLow;
      // The ship side-on: a fuselage, and legs when the gear is out.
      svgPart(svg, 'path', { d: `M${sx - 15} ${sy}h26l5 -4h-8l-4 -4h-12z`, class: lowGearUp ? 'craft warn' : 'craft' });
      if (down) svgPart(svg, 'path', { d: `M${sx - 10} ${sy}v6M${sx + 7} ${sy}v6M${sx - 13} ${sy + 6}h6M${sx + 4} ${sy + 6}h6`, class: g.gear === 'DEPLOYING' ? 'gear moving' : 'gear' });
      svgPart(svg, 'text', { x: x + w + 10, y: sy + 4, class: lowGearUp ? 'mid warn' : 'mid' }, g.radar > QwMfd.ALT_TOP ? '>1k' : `${Math.round(g.radar)} m`);
    }

    // Vertical speed: a bar up or down from a zero line, ±50 m/s full scale.
    const vx = 318, mid = 116, half = 80;
    svgPart(svg, 'text', { x: vx + 5, y: mid - half - 10, class: 'caption', 'text-anchor': 'middle' }, 'V/S');
    svgPart(svg, 'rect', { x: vx, y: mid - half, width: 10, height: half * 2, class: 'tape' });
    svgPart(svg, 'line', { x1: vx - 5, y1: mid, x2: vx + 15, y2: mid, class: 'tick' });
    if (g.radar !== null) {
      const h = half * Math.min(1, Math.abs(g.climb) / 50);
      const sinking = g.climb < -5 && g.radar < 300;
      if (h > .5) svgPart(svg, 'rect', { x: vx, y: g.climb > 0 ? mid - h : mid, width: 10, height: h, class: sinking ? 'fill warn' : 'fill' });
      svgPart(svg, 'text', { x: vx + 5, y: mid + half + 18, class: sinking ? 'mid warn' : 'mid', 'text-anchor': 'middle' },
        `${g.climb > 0 ? '+' : ''}${g.climb.toFixed(1)}`);
    } else {
      svgPart(svg, 'text', { x: vx + 5, y: mid + half + 18, class: 'mid', 'text-anchor': 'middle' }, '—');
    }

    // G: a small dial to 10 G, with the session's peak marked.
    drawDial(svg, { cx: 370, cy: 116, r: 22, ratio: Math.abs(g.g) / 10, value: g.g.toFixed(1), unit: '', label: 'G', small: true,
      ticks: [[0], [.5], [1]], warn: Math.abs(g.g) >= 7, max: g.gMax ? Math.abs(g.gMax) / 10 : null });
  }

  /* The packed FLIGHT page (1.4.16): "the real ship in the middle with its
     flight readings around it", and the same places whatever it is doing.
     - Centre: the hull's outline in its shield faces (the SHIELDS page's own
       ring), larger in a fight, when the faces are what keeps the pilot
       alive. Still: the stream has no pitch or roll, and a still, sharp page
       reads faster than a moving one on a frame this size.
     - Top: why the page thinks this is a fight, else the heading when sent.
     - Left: speed; under it the height and climb where the game sends a
       height (near a planet), else the quantum drive, which is the way out
       in open space whether cruising or fighting.
     - Right: the shield's level and each face, the hull, countermeasures.
     - Foot: boost, hydrogen, quantum fuel (the guns ready, in a fight) and G.
     A reading the stream did not send is not drawn. */
  const W = 400, PACKED_H = 224;
  const signed = n => `${n > 0 ? '+' : ''}${n.toFixed(1)}`;
  const speedText = n => { const a = Math.abs(n); return a >= 10000 ? [String(Math.round(a / 1000)), 'km/s'] : [String(Math.round(a)), 'm/s']; };
  const WHY_WORDS = { lock: 'LOCK', missile: 'MISSILE', hit: 'HIT', shields: 'SHIELDS HIT', hull: 'HULL HIT' };
  function drawPackedFlight(figure, m) {
    const fight = m.view === 'fight';
    const sh = m.shields || {};
    const named = (sh.faces || []).filter(f => f.name);
    const [speed, speedUnit] = speedText(m.gauge.speed);
    const spoken = [`${say('SPEED')} ${speed} ${speedUnit}`,
      m.height && `${m.height.radar ? say('RADAR ALTITUDE') : say('ALTITUDE')} ${QwMfd.heightText(m.height.metres)} ${QwMfd.heightUnit(m.height.metres)}`,
      m.climb !== null && m.climb !== undefined && `${say('CLIMB')} ${signed(m.climb)} m/s`,
      sh.level && `${say('SHIELDS')} ${sh.level.text}`, ...named.map(f => `${say(SHIELD_WORD[f.name] || 'SHIELD')} ${f.text}`),
      m.hull && `${say('HULL')} ${m.hull.text}`, ...(m.counts || []).map(c => `${c.label} ${c.value}`)].filter(Boolean);
    const svg = svgPart(figure, 'svg', { viewBox: `0 0 ${W} ${PACKED_H}`, class: 'instruments flight packed ' + m.view + (sh.powered === false ? ' shields-off' : ''),
      role: 'img', 'aria-label': spoken.join(', ') });
    const text = (x, y, cls, value, anchor = 'start', into = svg) => svgPart(into, 'text', { x, y, class: cls, 'text-anchor': anchor }, value);
    const withUnit = (x, y, cls, value, unit, anchor = 'start', into = svg) => {
      const node = text(x, y, cls, value, anchor, into);
      if (unit) svgPart(node, 'tspan', { class: 'unit', dx: 4 }, unit);
      return node;
    };

    // Centre: the ship in its faces. A ring of one dim track where the game
    // sends a level but no face it names; nothing but the hull where neither.
    const cx = 200, cy = 106, r = fight ? 76 : 62;
    drawShieldHull(svg, cx, cy, fight ? 100 : 84, sh.ship);
    if (!drawFaceRing(svg, cx, cy, r, sh) && sh.level) {
      svgPart(svg, 'circle', { cx, cy, r, class: 'face-track' });
      if (sh.level.ratio !== null) drawFaceRing(svg, cx, cy, r, { faces: [{ ...sh.level, name: 'all' }] });
    }
    if (fight) text(cx, 14, 'caption fight', `${say('FIGHT')} · ${say(WHY_WORDS[m.why] || 'ON')}`, 'middle');
    else if (m.heading !== null && m.heading !== undefined) text(cx, 14, 'caption lit', `${say('HDG')} ${String(m.heading).padStart(3, '0')}°`, 'middle');

    /* Each side column is its own clipping box (1.4.20): on the first real
       5.0 evening a radar altitude of 59,462,263 km ran across the ship.
       The figures are formatted to fit; the box is there for the one that
       is not. A nested svg clips by default, and its viewBox keeps the
       page's own coordinates. */
    const COL = 122;
    const column = x0 => svgPart(svg, 'svg', { x: x0, y: 0, width: COL, height: PACKED_H, viewBox: `${x0} 0 ${COL} ${PACKED_H}`, class: 'col-clip' });
    const leftCol = column(0), rightCol = column(W - COL);

    // Left: speed, then the height where there is one, else the drive.
    const lx = 8;
    text(lx, 14, 'caption', say('SPEED'), 'start', leftCol);
    withUnit(lx, 44, 'big', speed, speedUnit, 'start', leftCol);
    if (m.height) {
      const low = m.gauge.gearUpLow;
      text(lx, 70, 'caption', m.height.radar ? say('R-ALT') : say('ALT'), 'start', leftCol);
      withUnit(lx, 95, 'big-ish' + (low ? ' warn' : ''), QwMfd.heightText(m.height.metres), QwMfd.heightUnit(m.height.metres), 'start', leftCol);
      const sinking = m.height.radar && m.climb < -5 && m.height.metres < 300;
      text(lx, 120, 'caption', say('CLIMB'), 'start', leftCol);
      withUnit(lx, 145, 'big-ish' + (sinking ? ' warn' : ''), signed(m.climb || 0), 'm/s', 'start', leftCol);
    } else if (m.drive) {
      text(lx, 70, 'caption', say('QUANTUM'), 'start', leftCol);
      text(lx, 93, 'mid' + (m.drive.word === say('READY') ? ' lit' : m.drive.word === say('OFF') ? ' dim-text' : ''), m.drive.word, 'start', leftCol);
      if (m.drive.destination) text(lx, 112, 'caption lit', fitText('→ ' + m.drive.destination, 14), 'start', leftCol);
      const left = [m.drive.distance, m.drive.eta && say('ETA {t}', { t: m.drive.eta })].filter(Boolean);
      left.forEach((line, i) => text(lx, 129 + i * 16, 'scale', line, 'start', leftCol));
      if (!m.drive.destination && !left.length && m.drive.spool) text(lx, 112, 'scale', say('SPOOL {p}%', { p: m.drive.spool }), 'start', leftCol);
    }

    // Right: what the ship can still take.
    const rx = W - 8;
    text(rx, 14, 'caption', say('SHIELDS'), 'end', rightCol);
    if (sh.powered === false) text(rx, 39, 'big-ish warn', say('OFF'), 'end', rightCol);
    else if (sh.level) text(rx, 39, 'big-ish' + shieldTone(sh.level.ratio), sh.level.text, 'end', rightCol);
    else text(rx, 36, 'scale', say('NOT SENT'), 'end', rightCol);
    // Each face by its initial, the figure toned as its arc is.
    const faceRows = named.length === 4 ? [['front', 'back'], ['left', 'right']] : named.length === 2 ? [['front', 'back']] : [];
    const byName = Object.fromEntries(named.map(f => [f.name, f]));
    faceRows.forEach((row, i) => {
      const line = text(rx, 56 + i * 14, 'face-figures', '', 'end', rightCol);
      row.forEach((name, j) => {
        svgPart(line, 'tspan', { class: 'face-initial', dx: j ? 8 : 0 }, say(SHIELD_INITIAL[name]) + ' ');
        svgPart(line, 'tspan', { class: 'face-figure' + shieldTone(byName[name].ratio) }, byName[name].text.replace('%', ''));
      });
    });
    text(rx, 98, 'caption', say('HULL'), 'end', rightCol);
    if (m.hull) text(rx, 123, 'big-ish' + (m.hull.level === 'danger' ? ' danger' : m.hull.level === 'warn' ? ' warn' : ''), m.hull.text, 'end', rightCol);
    else text(rx, 120, 'scale', say('NOT SENT'), 'end', rightCol);
    (m.counts || []).slice(0, 2).forEach((c, i) => {
      const line = text(rx, 150 + i * 17, 'mid' + (c.warn ? ' warn' : ''), '', 'end', rightCol);
      svgPart(line, 'tspan', { class: 'count-label' }, c.label + ' ');
      svgPart(line, 'tspan', {}, c.value);
    });

    // Foot: four cells in fixed places. The third is quantum fuel cruising
    // and the guns ready in a fight; boost and G never move.
    const cells = [m.boost, m.hydrogen,
      fight ? (m.guns && { label: say('GUNS RDY'), ratio: m.guns.count ? m.guns.ready / m.guns.count : 0, text: `${m.guns.ready}/${m.guns.count}`, warn: m.guns.ready < m.guns.count }) : m.quantumFuel,
      { label: m.gauge.gMax ? say('G · PK {g}', { g: Math.abs(m.gauge.gMax).toFixed(1) }) : 'G', ratio: Math.min(1, Math.abs(m.gauge.g) / 10), text: m.gauge.g.toFixed(1), warn: Math.abs(m.gauge.g) >= 7, peak: m.gauge.gMax ? Math.min(1, Math.abs(m.gauge.gMax) / 10) : null }];
    cells.forEach((c, i) => {
      if (!c) return;
      // The name over a figure and a bar: the frame is too narrow for both on one line.
      const x = 8 + i * 98, w = 88;
      text(x, 198, 'caption', c.label);
      text(x, 218, 'mid' + (c.warn ? ' warn' : ''), c.text);
      const bx = x + 44, bw = w - 44;
      svgPart(svg, 'rect', { x: bx, y: 210, width: bw, height: 7, class: 'fuel-track' });
      if (c.ratio > .005) svgPart(svg, 'rect', { x: bx, y: 210, width: bw * Math.max(0, Math.min(1, c.ratio)), height: 7, class: 'fuel-fill' + (c.warn ? ' warn' : '') });
      if (c.peak) svgPart(svg, 'line', { x1: bx + bw * c.peak, y1: 206, x2: bx + bw * c.peak, y2: 221, class: 'max' });
    });
  }

  /* The lamps that are lit, at the foot of FLIGHT (1.4.16): "warning
     messages popping at the bottom, not all there at the same time"
     (Nicolas). A band of its own, so nothing above it moves when one lights.
     Each says its system in words, and its state by shape as well as
     colour: a warning is a filled box, a caution an outline, and a lamp the
     game flashes has a second frame inside, and blinks where motion is
     allowed. Four fit; past four, three and a count of the rest. */
  const ALERT_SLOTS = 4;
  function drawAlertBand(figure, alerts) {
    const svg = svgPart(figure, 'svg', { viewBox: `0 0 ${W} 26`, class: 'instruments flight-alerts', role: 'img',
      'aria-label': alerts.lit.length ? alerts.lit.map(a => `${a.name} ${a.level === 'warning' ? say('warning') : say('caution')}${a.flash ? ' ' + say('flashing') : ''}`).join(', ')
        : alertQuiet(alerts) });
    if (!alerts.lit.length) {
      svgPart(svg, 'text', { x: W / 2, y: 17, class: 'scale' + (alerts.sent ? ' quiet' : ''), 'text-anchor': 'middle' }, alertQuiet(alerts));
      return svg;
    }
    // A caution that has stood (1.4.25) is not boxed beside the news; the quiet line says it when nothing else is lit.
    const shown = alerts.lit.length > ALERT_SLOTS ? alerts.lit.slice(0, ALERT_SLOTS - 1) : alerts.lit;
    const rest = alerts.lit.slice(shown.length);
    const w = 92, gap = (W - 8 - ALERT_SLOTS * w) / (ALERT_SLOTS - 1);
    shown.forEach((a, i) => {
      const x = 4 + i * (w + gap);
      const g = svgPart(svg, 'g', { class: `alert ${a.level}${a.flash ? ' flash' : ''}` });
      svgPart(g, 'rect', { x, y: 2, width: w, height: 22, class: 'alert-box' });
      if (a.flash) svgPart(g, 'rect', { x: x + 3, y: 5, width: w - 6, height: 16, class: 'alert-inner' });
      svgPart(g, 'text', { x: x + w / 2, y: 17, class: 'alert-name', 'text-anchor': 'middle' }, a.name);
    });
    if (rest.length) {
      const x = 4 + (ALERT_SLOTS - 1) * (w + gap);
      const worst = rest.some(a => a.level === 'warning') ? 'warning' : 'caution';
      const g = svgPart(svg, 'g', { class: `alert more ${worst}` });
      svgPart(g, 'rect', { x, y: 2, width: w, height: 22, class: 'alert-box' });
      svgPart(g, 'text', { x: x + w / 2, y: 17, class: 'alert-name', 'text-anchor': 'middle' }, say('+{count} MORE', { count: rest.length }));
    }
    return svg;
  }
  // Nothing lit says so, and says when the panel was not sent at all.
  const alertQuiet = alerts => alerts.standing?.length ? say('STEADY · {lamps}', { lamps: alerts.standing.map(a => a.name).join(' · ') })
    : !alerts.sent ? say('WARNING LAMPS NOT SENT')
    : alerts.sent < 10 ? say('NO CAUTION OR WARNING · {n} NOT SENT', { n: 10 - alerts.sent }) : say('NO CAUTION OR WARNING');

  /* High above the landing tape (1.2.106): a linear kilometre scale, the ship
     at its height, no gear and no landing band - up there the tape answers how
     high, not how close. */
  function drawHighTape(svg, { top, bottom, x, w }, high) {
    const km = high.metres / 1000;
    const y = k => bottom - (bottom - top) * Math.min(1, k / high.scale);
    for (const part of [0, .25, .5, .75, 1]) {
      const k = high.scale * part;
      svgPart(svg, 'line', { x1: x - 5, y1: y(k), x2: x, y2: y(k), class: 'tick' });
      if (part === 0 || part === .5 || part === 1) svgPart(svg, 'text', { x: x - 8, y: y(k) + 4, class: 'scale', 'text-anchor': 'end' }, String(k));
    }
    // The climb from the ground to here, filled, so the height reads as a column.
    svgPart(svg, 'rect', { x: x + 3, y: y(km), width: w - 6, height: bottom - y(km), class: 'column' });
    const sy = Math.max(top + 4, y(km)), sx = x + w / 2;
    svgPart(svg, 'path', { d: `M${sx - 15} ${sy}h26l5 -4h-8l-4 -4h-12z`, class: 'craft' });
    svgPart(svg, 'text', { x: x + w + 10, y: sy + 4, class: 'mid' }, `${QwMfd.heightText(high.metres)} ${QwMfd.heightUnit(high.metres)}`);
  }

  /* SHIELDS (1.2.106, 1.4.15): the ship from above with its side faces, and
     from the side with top and bottom.

     Where the game sends each face's level (5.0) the side faces are the
     reading: an arc per face, as long as its share, amber under half and red
     under a quarter, with the figure beside its name - the Now page's ship
     panel, at this frame's size. A press is then a "+n" on the face's name.
     Top and bottom are never sent, so they stay as pressed, and say so.

     Where no level is sent (4.10, or shields the stream does not describe)
     the page is what it was: a face this frame raised is drawn heavier, one
     step per press up to three, the last one lit, captioned as presses. */
  const SHIELD_WORD = { front: 'FRONT', back: 'REAR', left: 'LEFT', right: 'RIGHT' };
  const SHIELD_INITIAL = { front: 'F', back: 'B', left: 'L', right: 'R' };
  const SHIELD_AT = { front: 0, right: 90, back: 180, left: 270 };
  const shieldTone = r => (r === null || r === undefined ? '' : r < QwMfd.LEVELS.shieldWatch / 2 ? ' danger' : r < QwMfd.LEVELS.shieldWatch ? ' warn' : '');
  /* The hull from above: the game's own outline of this ship where the
     install has one, else the outline traced from its own 3D model (1.4.37,
     /api/fleet/outline), tinted through a mask as the Now page does, else
     the drawn fighter when the install has neither. The files draw every spacecraft nose to the right, so it
     is turned a quarter to lead upward, where the front face is. Shared by
     SHIELDS and FLIGHT (1.4.16), at whatever size each wants: the mask's id
     is new each time, because the dashboard can show two of these at once
     and a second mask under the same id would borrow the first one's size. */
  let hullMasks = 0;
  function drawShieldHull(svg, cx, cy, size, cls) {
    const k = size / 112;
    const drawn = () => svgPart(svg, 'path', { class: 'hull', transform: k === 1 ? '' : `translate(${cx} ${cy}) scale(${k}) translate(${-cx} ${-cy})`,
      d: `M${cx} ${cy - 56}c5 7 8 20 9 34l40 20v11l-38 -5l-4 25l13 9v7l-20 -4l-20 4v-7l13 -9l-4 -25l-38 5v-11l40 -20c1 -14 4 -27 9 -34z` });
    if (!cls) return drawn();
    const url = `/api/fleet/outline/${encodeURIComponent(cls)}`;
    const id = `qw-shield-hull-${++hullMasks}`;
    const defs = svgPart(svg, 'defs');
    const mask = svgPart(defs, 'mask', { id, 'mask-type': 'alpha', style: 'mask-type: alpha' });
    svgPart(mask, 'image', { href: url, x: cx - size / 2, y: cy - size / 2, width: size, height: size,
      preserveAspectRatio: 'xMidYMid meet', transform: `rotate(-90 ${cx} ${cy})` });
    const fill = svgPart(svg, 'rect', { x: cx - size / 2, y: cy - size / 2, width: size, height: size, class: 'hull-icon', mask: `url(#${id})` });
    // A mask cannot say whether its picture came; an Image can.
    if (typeof Image === 'function') {
      const probe = new Image();
      probe.addEventListener('error', () => { fill.remove?.(); defs.remove?.(); drawn(); });
      probe.src = url;
    }
    return fill;
  }
  /* The faces as the game reads them (1.4.15), around a circle so that an
     arc's length is its share and nothing else: one ring for a bubble, two
     long arcs front and rear, or four quadrants. Shared by SHIELDS and
     FLIGHT (1.4.16), so the two pages cannot draw the same reading two ways.
     Returns false when there is no named face to draw. */
  function drawFaceRing(svg, cx, cy, r, model) {
    const named = (model?.faces || []).filter(f => f.name);
    if (!named.length) return false;
    const read = Object.fromEntries(named.map(f => [f.name, f]));
    const arc = (from, to) => dialArc(cx, cy, r, from, to);
    if (read.all) {
      svgPart(svg, 'circle', { cx, cy, r, class: 'face-track' });
      const share = Math.max(0, Math.min(1, read.all.ratio));
      if (share >= .999) svgPart(svg, 'circle', { cx, cy, r, class: 'face-level' + shieldTone(read.all.ratio) });
      else if (share > .01) svgPart(svg, 'path', { d: arc(0, 360 * share), class: 'face-level' + shieldTone(read.all.ratio) });
      return true;
    }
    const span = named.length === 2 ? 164 : 76;
    for (const f of named) {
      const centre = SHIELD_AT[f.name];
      svgPart(svg, 'path', { d: arc(centre - span / 2, centre + span / 2), class: 'face-track' });
      const share = Math.max(0, Math.min(1, f.ratio));
      if (share > .01) svgPart(svg, 'path', { d: arc(centre - span * share / 2, centre + span * share / 2), class: 'face-level' + shieldTone(f.ratio) });
    }
    return true;
  }
  function drawShieldInstruments(figure, model, faces) {
    const off = model.powered === false;
    const named = (model.faces || []).filter(f => f.name);
    const read = Object.fromEntries(named.map(f => [f.name, f]));
    const reading = named.length > 0;
    const spoken = reading
      ? [...named.map(f => `${say(SHIELD_WORD[f.name] || 'SHIELD')} ${f.text}`), ...['top', 'bottom'].map(f => `${say(f.toUpperCase())} ${faces[f]}`)]
      : ['front', 'back', 'left', 'right', 'top', 'bottom'].map(f => `${say(f.toUpperCase())} ${faces[f]}`);
    const svg = svgPart(figure, 'svg', { viewBox: '0 0 400 222', class: 'instruments shields' + (reading ? ' reading' : '') + (off ? ' off' : ''), role: 'img',
      'aria-label': spoken.join(', ') });
    const face = (name, d) => svgPart(svg, 'path', { d, class: `face step-${faces[name]}${faces.last === name ? ' last' : ''}` });
    const arc = (cx, cy, rx, ry, from, to) => {
      const at = deg => [cx + rx * Math.sin(deg * Math.PI / 180), cy - ry * Math.cos(deg * Math.PI / 180)];
      const [x1, y1] = at(from), [x2, y2] = at(to);
      return `M${x1.toFixed(1)} ${y1.toFixed(1)}A${rx} ${ry} 0 ${to - from > 180 ? 1 : 0} 1 ${x2.toFixed(1)} ${y2.toFixed(1)}`;
    };
    const pressed = name => (faces[name] ? ` +${faces[name]}` : '');
    const caption = (name, x, y, anchor, text) => svgPart(svg, 'text', { x, y, class: faces.last === name ? 'caption lit' : 'caption', 'text-anchor': anchor }, text);

    const cx = 150, cy = 104;
    if (reading) {
      // A circle here, so an arc's length is its share and nothing else.
      const r = 78;
      drawShieldHull(svg, cx, cy, 112, model.ship);
      drawFaceRing(svg, cx, cy, r, model);
      // Each side's name, its press count, and its figure where the game sent one.
      for (const [name, x, y, anchor] of [['front', cx, cy - r - 9, 'middle'], ['back', cx, cy + r + 17, 'middle'], ['left', cx - r - 9, cy - 2, 'end'], ['right', cx + r + 9, cy - 2, 'start']]) {
        const f = read[name];
        const word = say(SHIELD_WORD[name]) + pressed(name);
        if (!f) { caption(name, x, y + (anchor === 'middle' ? 0 : 6), anchor, word); continue; }
        if (anchor === 'middle') {
          caption(name, x - 3, y, 'end', word);
          svgPart(svg, 'text', { x: x + 3, y, class: 'mid' + shieldTone(f.ratio), 'text-anchor': 'start' }, f.text);
        } else {
          caption(name, x, y, anchor, word);
          svgPart(svg, 'text', { x, y: y + 16, class: 'mid' + shieldTone(f.ratio), 'text-anchor': anchor }, f.text);
        }
      }
    } else {
      // From above: front, right, back, left around the hull, as pressed.
      const rx = 92, ry = 80;
      drawShieldHull(svg, cx, cy, 112, model.ship);
      face('front', arc(cx, cy, rx, ry, -38, 38));
      face('right', arc(cx, cy, rx, ry, 52, 128));
      face('back', arc(cx, cy, rx, ry, 142, 218));
      face('left', arc(cx, cy, rx, ry, 232, 308));
      // REAR, as on its button: BACK is the frame's way out.
      for (const [name, word, x, y, anchor] of [['front', 'FRONT', cx, cy - ry - 8, 'middle'], ['back', 'REAR', cx, cy + ry + 16, 'middle'],
        ['left', 'LEFT', cx - rx - 8, cy + 4, 'end'], ['right', 'RIGHT', cx + rx + 8, cy + 4, 'start']])
        caption(name, x, y, anchor, say(word));
    }

    // From the side: top over the hull, bottom under it. Far enough right
    // that the top view's RIGHT does not run into this hull (1.2.111).
    const sx = 344, sy = reading ? 122 : 104, srx = reading ? 46 : 52, sry = reading ? 34 : 40;
    svgPart(svg, 'path', { class: 'hull', d: `M${sx - 40} ${sy + 4}h70l10 -6h-22l-10 -8h-30z` });
    face('top', arc(sx, sy, srx, sry, -62, 62));
    face('bottom', arc(sx, sy, srx, sry, 118, 242));
    caption('top', sx, sy - sry - 10, 'middle', say('TOP') + (reading ? pressed('top') : ''));
    caption('bottom', sx, sy + sry + 20, 'middle', say('BOTTOM') + (reading ? pressed('bottom') : ''));

    svgPart(svg, 'text', { x: sx, y: reading ? 16 : 20, class: model.powered ? 'caption lit' : 'caption', 'text-anchor': 'middle' },
      model.powered === true ? say('SHLD ON') : model.powered === false ? say('SHLD OFF') : say('SHLD'));
    if (reading) {
      // The whole shield, as the game totals it, over the two faces it never reports.
      if (model.level) svgPart(svg, 'text', { x: sx, y: 46, class: 'big-ish' + shieldTone(model.level.ratio), 'text-anchor': 'middle' }, model.level.text);
      svgPart(svg, 'text', { x: sx, y: 200, class: 'scale', 'text-anchor': 'middle' }, say('TOP · BOTTOM'));
      svgPart(svg, 'text', { x: sx, y: 214, class: 'scale', 'text-anchor': 'middle' }, say('AS PRESSED'));
    } else {
      svgPart(svg, 'text', { x: sx, y: 200, class: 'scale', 'text-anchor': 'middle' }, say('AS PRESSED'));
      svgPart(svg, 'text', { x: sx, y: 214, class: 'scale', 'text-anchor': 'middle' }, say('BALANCE RESETS'));
    }
  }

  function drawRing(svg, { cx, cy, r, ratio, value, label, warn = false, danger = false }) {
    const tone = danger ? ' danger' : warn ? ' warn' : '';
    svgPart(svg, 'circle', { cx, cy, r, class: 'track' });
    const turn = Math.max(0, Math.min(1, ratio));
    if (turn >= .999) svgPart(svg, 'circle', { cx, cy, r, class: 'arc' + tone });
    else if (turn > .002) svgPart(svg, 'path', { d: dialArc(cx, cy, r, 0, 360 * turn), class: 'arc' + tone });
    svgPart(svg, 'text', { x: cx, y: cy + 6, class: 'mid' + tone, 'text-anchor': 'middle' }, value);
    svgPart(svg, 'text', { x: cx, y: cy + r + 16, class: 'caption', 'text-anchor': 'middle' }, label);
  }
  /* BODY (1.2.122): the four gauges across the top as rings, then the
     body's and the air's numbers in boxes, the heart beating at the rate it
     reads. Only the cells the frame filled are drawn. */
  function drawBodyInstruments(figure, model) {
    const cells = [];
    if (model.heart !== null) cells.push({ kind: 'heart', label: say('HEART'), value: String(model.heart), unit: say('BPM') });
    if (model.temperature !== null) cells.push({ kind: 'temp', label: say('BODY TEMP'), value: model.temperature, unit: '°C' });
    if (model.gravity !== null) cells.push({ kind: 'gravity', label: say('GRAVITY'), value: model.gravity, unit: 'G' });
    if (model.outside !== null) cells.push({ kind: 'outside', label: say('OUTSIDE'), value: String(model.outside), unit: '°C' });
    if (model.air !== null) cells.push({ kind: 'air', label: say('AIR'), value: model.air ? say('BREATHABLE') : say('NONE'), unit: '', tone: model.air ? 'ok' : 'danger' });
    // The rate as sent, without a unit: none has been seen above zero (1.2.141).
    if (model.radiation != null) cells.push({ kind: 'radiation', label: say('RADIATION'), value: model.radiation > 0 ? String(model.radiation) : say('NONE'), unit: '', tone: model.radiation > 0 ? 'danger' : null });
    const rows = Math.ceil(cells.length / 3);
    const height = 128 + rows * 50;
    const svg = svgPart(figure, 'svg', { viewBox: `0 0 400 ${height}`, class: 'instruments body', role: 'img',
      'aria-label': [...model.rings.map(r => `${r.label} ${r.text}`), ...cells.map(c => `${c.label} ${c.value} ${c.unit}`.trim())].join(', ') });

    const n = model.rings.length;
    model.rings.forEach((ring, i) => drawRing(svg, {
      cx: n === 1 ? 200 : 50 + i * (300 / Math.max(1, n - 1)), cy: 50, r: 34,
      ratio: ring.ratio ?? 0, value: ring.text, label: ring.label,
      warn: ring.level === 'warn', danger: ring.level === 'danger' }));

    cells.forEach((c, i) => {
      const col = i % 3, row = Math.floor(i / 3);
      const x = 6 + col * 132, y = 116 + row * 50, w = 124, h = 44;
      svgPart(svg, 'rect', { x, y, width: w, height: h, rx: 3, class: 'cell' + (c.tone ? ' ' + c.tone : '') });
      svgPart(svg, 'text', { x: x + 8, y: y + 14, class: 'scale' }, c.label);
      let tx = x + 8;
      if (c.kind === 'heart') {
        const beat = (60 / Math.min(220, Math.max(30, Number(c.value) || 60))).toFixed(2);
        svgPart(svg, 'path', { d: `M${x + 16} ${y + 38}l-7 -7a4.2 4.2 0 0 1 7 -5a4.2 4.2 0 0 1 7 5z`, class: 'heart', style: `--beat:${beat}s` });
        tx = x + 28;
      }
      const value = svgPart(svg, 'text', { x: tx, y: y + 36, class: 'mid' + (c.tone ? ' ' + c.tone : '') }, c.value);
      if (c.unit) svgPart(value, 'tspan', { class: 'unit', dx: 4 }, c.unit);
    });
  }
  function drawPowerInstruments(figure, model) {
    const s = model.ship;
    const svg = svgPart(figure, 'svg', { viewBox: '0 0 400 200', class: 'instruments power', role: 'img',
      'aria-label': [`${say('Engines')} ${s.engines ? say('on') : say('off')}`, `${say('Shields')} ${s.shields ? say('on') : say('off')}`,
        `${say('Weapons')} ${s.weapons ? say('on') : say('off')}`, ...model.bars.map(b => `${b.label} ${b.text}`),
        ...model.counts.map(c => `${c.label} ${c.value}`)].join(', ') });

    // Fuel and boost as rings down the left.
    model.bars.slice(0, 3).forEach((b, i, all) => drawRing(svg, { cx: 46, cy: all.length > 2 ? 34 + i * 62 : 52 + i * 82, r: all.length > 2 ? 20 : 26,
      ratio: b.ratio, value: b.text, label: b.label, warn: b.warn }));

    // The ship from above: the shield as a bubble, engines glowing at the
    // back, a light on each gun - green ready, amber powered, dark off.
    // The bubble clear of the SHLD caption over it (1.2.111): it sat on the line.
    const cx = 200, cy = 100;
    svgPart(svg, 'ellipse', { cx, cy, rx: 86, ry: 79, class: s.shields ? 'shield on' : 'shield' });
    svgPart(svg, 'path', { class: 'hull', d: `M${cx} ${cy - 62}c6 8 9 22 10 38l44 22v12l-42 -6l-4 28l14 10v8l-22 -4l-22 4v-8l14 -10l-4 -28l-42 6v-12l44 -22c1 -16 4 -30 10 -38z` });
    if (s.engines) for (const dx of [-8, 8]) svgPart(svg, 'path', { d: `M${cx + dx - 5} ${cy + 46}l5 18l5 -18z`, class: 'flame' });
    svgPart(svg, 'rect', { x: cx - 11, y: cy + 40, width: 22, height: 6, class: s.engines ? 'nozzle on' : 'nozzle' });
    const guns = Math.max(s.guns, 2);
    for (let i = 0; i < guns; i++) {
      const side = i % 2 ? 1 : -1, row = Math.floor(i / 2);
      const gx = cx + side * (34 + row * 12), gy = cy + 6 + row * 4;
      const state = !s.weapons || i >= s.guns ? 'gun' : i < s.ready ? 'gun ready' : 'gun on';
      svgPart(svg, 'circle', { cx: gx, cy: gy, r: 4.5, class: state });
    }
    svgPart(svg, 'text', { x: cx, y: 14, class: s.shields ? 'caption lit' : 'caption', 'text-anchor': 'middle' }, `${say('SHLD')} ${s.shields ? say('ON') : say('OFF')}`);
    svgPart(svg, 'text', { x: cx - 8, y: 196, class: s.engines ? 'caption lit' : 'caption', 'text-anchor': 'end' }, `${say('ENG')} ${s.engines ? say('ON') : say('OFF')}`);
    svgPart(svg, 'text', { x: cx + 8, y: 196, class: s.weapons ? 'caption lit' : 'caption' }, s.guns ? `${say('WPN')} ${s.ready}/${s.guns}` : `${say('WPN')} ${s.weapons ? say('ON') : say('OFF')}`);

    // Countermeasures as rings down the right, the count inside.
    model.counts.slice(0, 2).forEach((c, i) => drawRing(svg, { cx: 354, cy: 52 + i * 82, r: 26, ratio: c.warn ? .15 : 1, value: c.value, label: c.label, warn: c.warn }));
  }

  /* WEAPONS (1.3.14): each gun on a line of its own - a light, its size, the
     game's name for it, ready or not, and a diamond when the current weapon
     group fires it - under a line for the weapons' power and the group, and
     over the settings the game reports with them. Only what the stream says:
     no heat, ammunition or damage, which it does not send. */
  const WEAPON_ROWS = 6;
  const fitText = (text, max) => text.length > max ? text.slice(0, max - 1) + '…' : text;
  function drawWeaponInstruments(figure, m) {
    // As tall as the guns listed: a two-gun fighter has no empty band.
    const rows = m.guns.slice(0, WEAPON_ROWS);
    const listed = 40 + Math.max(rows.length, 1) * 24 + (m.guns.length > WEAPON_ROWS ? 16 : 0);
    const svg = svgPart(figure, 'svg', { viewBox: `0 0 400 ${listed + 34}`, class: 'instruments weapons' + (m.powered ? '' : ' off'), role: 'img',
      'aria-label': [`${say('Weapons')} ${m.powered ? say('on') : say('off')}`, say('{ready} of {count} ready', { ready: m.ready, count: m.guns.length }),
        ...m.guns.map(gun => `${gun.name} ${gun.state === 'ready' ? say('ready') : gun.state === 'held' ? say('not ready') : say('off')}${gun.group ? ' · ' + say('in group') : ''}`)].join(', ') });

    svgPart(svg, 'text', { x: 8, y: 16, class: m.powered ? 'caption lit' : 'caption warn' }, m.powered ? say('WPN ON') : say('WPN OFF'));
    svgPart(svg, 'text', { x: 200, y: 16, class: 'caption' + (m.guns.length && m.ready === m.guns.length ? ' lit' : ''), 'text-anchor': 'middle' },
      m.guns.length ? say('{ready}/{count} READY', { ready: m.ready, count: m.guns.length }) : say('NO GUNS LISTED'));
    if (m.group) svgPart(svg, 'text', { x: 392, y: 16, class: 'caption lit', 'text-anchor': 'end' }, fitText(m.group.toUpperCase(), 16));

    rows.forEach((gun, i) => {
      const y = 40 + i * 24;
      svgPart(svg, 'rect', { x: 4, y: y - 12, width: 392, height: 20, class: 'gun-row' + (gun.group ? ' group' : '') });
      svgPart(svg, 'circle', { cx: 18, cy: y - 2, r: 5, class: gun.state === 'ready' ? 'gun ready' : gun.state === 'held' ? 'gun on' : 'gun' });
      svgPart(svg, 'text', { x: 32, y: y + 3, class: 'gun-size' }, gun.size ? `S${gun.size}` : '');
      svgPart(svg, 'text', { x: 58, y: y + 3, class: gun.state === 'off' ? 'gun-name off' : 'gun-name' }, fitText(gun.name, 28));
      svgPart(svg, 'text', { x: 352, y: y + 3, class: gun.state === 'ready' ? 'gun-state lit' : gun.state === 'held' ? 'gun-state warn' : 'gun-state', 'text-anchor': 'end' },
        gun.state === 'ready' ? say('READY') : gun.state === 'held' ? say('NOT READY') : say('OFF'));
      svgPart(svg, 'path', { d: `M378 ${y - 8}l6 6-6 6-6-6z`, class: gun.group ? 'diamond on' : 'diamond' });
    });
    if (m.guns.length > WEAPON_ROWS)
      svgPart(svg, 'text', { x: 200, y: 40 + WEAPON_ROWS * 24, class: 'scale', 'text-anchor': 'middle' },
        say('+{count} more', { count: m.guns.length - WEAPON_ROWS }));

    // The settings the game reports with them, along the bottom.
    const foot = [
      [m.gimbalsLocked ? say('GIMBAL LOCKED') : say('GIMBAL FREE'), m.gimbalsLocked],
      [m.stagger ? say('STAGGER ON') : say('STAGGER OFF'), m.stagger],
      ...m.counts.map(c => [`${c.label} ${c.value}`, !c.warn, c.warn]),
    ];
    foot.forEach(([text, lit, warn], i) => svgPart(svg, 'text',
      { x: 8 + i * (384 / Math.max(foot.length, 1)), y: listed + 26, class: 'caption' + (warn ? ' warn' : lit ? ' lit' : '') }, text));
    svgPart(svg, 'text', { x: 392, y: listed + 4, class: 'scale', 'text-anchor': 'end' }, say('◆ IN GROUP'));
  }

  /* The guns one by one under POWER's ship (1.2.141): the picture lights a
     dot per gun, and this says which gun a dark dot is. Markup, not SVG, so a
     long name can wrap or clip in the opening's own width; textContent only,
     as the names come from the game's files. A gun outside the firing preset
     is dimmed and says so: it will not fire with the trigger. */
  const GUN_ROWS = 6;
  function drawGunRow(figure, model) {
    if (!model.weapons?.length) return null;
    const list = document.createElement('ul');
    list.className = 'guns';
    if (model.preset !== null && model.preset !== undefined) {
      const head = document.createElement('li');
      head.className = 'guns-head';
      head.textContent = say('PRESET {index}', { index: model.preset });
      list.append(head);
    }
    for (const gun of model.weapons.slice(0, GUN_ROWS)) {
      const row = document.createElement('li');
      row.className = `gun ${gun.state}${gun.inPreset ? '' : ' out'}`;
      const lamp = document.createElement('i');
      row.append(lamp);
      if (gun.size) { const size = document.createElement('b'); size.textContent = gun.size; row.append(size); }
      const name = document.createElement('span');
      name.textContent = gun.name;
      row.append(name);
      const word = document.createElement('em');
      word.textContent = gun.state === 'ready' ? say('READY') : gun.state === 'powered' ? say('NOT READY') : say('OFF');
      if (!gun.inPreset) word.textContent += ' · ' + say('NOT IN PRESET');
      row.append(word);
      list.append(row);
    }
    if (model.weapons.length > GUN_ROWS) {
      const more = document.createElement('li');
      more.className = 'guns-more';
      more.textContent = say('+{count} more', { count: model.weapons.length - GUN_ROWS });
      list.append(more);
    }
    figure.append(list);
    return list;
  }

  /* 5.0's readings as lines under the pictures (1.3.44): quantum travel
     under FLIGHT, the hull over POWER's lamps, the shield's level and faces
     under SHIELDS. Lines rather than more SVG, because none has been seen in
     a real frame yet and a line says exactly what arrived. */
  function readLine(figure, cls, parts) {
    const line = document.createElement('p');
    line.className = 'read-line ' + cls;
    for (const [text, tone] of parts.filter(p => p && p[0])) {
      const part = document.createElement('span');
      if (tone) part.className = tone;
      part.textContent = text;
      line.append(part);
    }
    figure.append(line);
    return line;
  }
  function drawQuantumLine(figure, model) {
    const q = model.quantum;
    if (!q) return null;
    // FLIGHT's packed page holds the drive in open space (1.4.16): said there, not twice.
    if (model.kind === 'flight' && model.alerts && model.view !== 'landing' && !model.height && model.drive) return null;
    return readLine(figure, 'qt', [[q.state, 'lit'], [say('SPOOL {p}%', { p: q.spool })], [say('CAL {p}%', { p: q.calibration })],
      [q.destination && '→ ' + q.destination], [q.distance], [q.eta && say('ETA {t}', { t: q.eta })]]);
  }
  function drawHullLine(figure, model) {
    if (!model.hull) return null;
    return readLine(figure, 'hull', [[say('HULL'), null], [model.hull.text, model.hull.level]]);
  }
  /* PIPS (1.3.53): the power screen's columns a box a pip, as the game
     draws them, read off the screen through the pilot's mark - which the
     line says - and greyed with its age once it is old. */
  const PIP_BOXES = 16;
  function drawPipLine(figure, pips) {
    if (!pips) return null;
    const line = document.createElement('p');
    line.className = 'read-line pips' + (pips.stale && !pips.hint ? ' stale' : '');
    const part = (cls, text) => {
      const node = document.createElement('span');
      if (cls) node.className = cls;
      if (text !== undefined) node.textContent = text;
      line.append(node);
      return node;
    };
    figure.append(line);
    if (pips.hint) { part('', pips.hint); return line; }
    part('lit', say('PIPS'));
    if (!pips.columns.length) { part('', pips.why || say('waiting for the power screen')); return line; }
    for (const c of pips.columns) {
      const col = part('pip-col' + (c.off ? ' off' : ''));
      const name = document.createElement('b');
      name.textContent = c.name;
      col.append(name);
      if (c.off) { col.append(' ' + say('OFF')); continue; }
      const boxes = document.createElement('span');
      boxes.className = 'pip-boxes';
      for (let i = 0; i < Math.min(Math.max(c.total || 0, c.lit), PIP_BOXES); i++) {
        const box = document.createElement('i');
        if (i < c.lit) box.className = 'on';
        boxes.append(box);
      }
      col.append(boxes, ` ${c.lit}/${c.total ?? '?'}`);
    }
    if (pips.output) part('', say('OUT {v}', { v: pips.output }));
    part('src', pips.stale
      ? [pips.age != null ? say('{s} s ago', { s: pips.age }) : null, pips.why].filter(Boolean).join(' · ')
      : say('off the screen'));
    return line;
  }
  function drawShieldLine(figure, model) {
    if (!model.level && !model.faces?.length) return null;
    const tone = r => r === null ? null : r < QwMfd.LEVELS.shieldWatch / 2 ? 'danger' : r < QwMfd.LEVELS.shieldWatch ? 'warn' : null;
    // Faces the picture already names (1.4.15) are not said twice; a count the
    // protos do not describe stays numbered here, in the stream's order.
    const numbered = (model.faces || []).filter(f => !f.name);
    return readLine(figure, 'shield-read', [[say('READ'), 'lit'], model.level && [say('LEVEL {v}', { v: model.level.text }), tone(model.level.ratio)],
      ...numbered.map((f, i) => [`${i + 1}·${f.text}`, tone(f.ratio)])]);
  }

  return { drawAlertBand, drawFaceRing, drawShieldHull, drawPipLine, drawQuantumLine, drawHullLine, drawShieldLine, drawGunRow, svgPart, dialPoint, dialArc, drawDial, drawFlightInstruments, drawShieldInstruments, drawRing, drawPowerInstruments, drawWeaponInstruments, fitText, drawBodyInstruments };
})();
