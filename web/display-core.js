/* The cockpit display's models (1.4.17): one screen, no tabs, graphics first,
   for the pilot with a second monitor or a tablet and no MFD or Stream Deck
   (docs/plan-display.md). Pure, so the page tests drive them without a DOM;
   display.js only draws what these return.

   Nothing here reads the ship a second way. The flight, shields, body and
   lamp models are the MFD's own (QwMfd.instrument, flightStep, flightAlerts,
   bodyModel), and the motion bands are the Now panel's (QwMfd.motion), so
   the display, the MFD and the Now page cannot tell a pilot two different
   things. What is new here is only what the display alone needs: which shape
   the window is, the headline and contract in a form that does not need the
   dashboard's fourteen thousand lines, and which modules have anything to
   show. Needs mfd-core.js loaded first. */
'use strict';
window.QwDisplay = (() => {
  const say = QwMfd.say;

  /* The window's shape decides the layout, never a setting, so the display
     works wherever the pilot puts it: a whole second monitor is wide, a band
     along the game is a strip, a corner or a phone is the MFD's own packed
     page. A small window is the packed page too, whatever its shape, because
     the wide layout's three columns need room to stand apart. */
  const STRIP_FROM = 2.6, SQUARE_BELOW = 1.3, SMALL_BELOW = 640, TALL_BELOW = .75;
  function shape(width, height) {
    const w = Number(width), h = Number(height);
    if (!(w > 0 && h > 0)) return 'wide';
    const aspect = w / h;
    if (aspect >= STRIP_FROM) return 'strip';
    // A phone or a tablet stood up: the wide modules stacked, the ship on top.
    // The packed page there would fill a third of the glass and leave the rest dark.
    if (aspect < TALL_BELOW) return 'tall';
    if (aspect < SQUARE_BELOW || w < SMALL_BELOW) return 'square';
    return 'wide';
  }

  /* The last telemetry reading as the MFD page treats it: emptied once it is
     older than the server will vouch for, so a frozen game is not drawn as a
     ship still flying (QwMfd.feedHealth). */
  function telemetryNow(reading, receivedAt, now = Date.now()) {
    const health = QwMfd.feedHealth('telemetry', reading, receivedAt, now);
    const telemetry = !reading || health === 'live' ? reading : { ...reading, link: health, values: {}, lit: {}, figures: {} };
    return { telemetry, health };
  }

  /* Closed only while no fresh frame says otherwise. The server's word comes
     from the game's process and its log; a frame streaming now is the game
     saying it is running, and telemetry is the source the app trusts first
     (it may be a build whose log the app is not watching). */
  const gameClosed = (state, streaming = false) => state?.gameRunning === false && !streaming;
  const pad = n => String(n).padStart(2, '0');
  /* The session's length, still counting while flown and stopped at its last
     line once the game closes, as the Now page's pill counts it. */
  function sessionClock(state, now = Date.now(), streaming = false) {
    const from = Date.parse(state?.sessionStarted || '');
    if (!Number.isFinite(from)) return null;
    const end = gameClosed(state, streaming) && state.lastSeen ? Date.parse(state.lastSeen) : now;
    const secs = Math.max(0, ((Number.isFinite(end) ? end : now) - from) / 1000);
    return `${pad(Math.floor(secs / 3600))}:${pad(Math.floor((secs % 3600) / 60))}:${pad(Math.floor(secs % 60))}`;
  }

  /* The ship's name without its maker in front, and the maker, as the Now
     headline says them: the game files' name and maker first (shipFacts),
     else the maker codes the MFD already knows. */
  function shipWords(state) {
    const facts = state?.shipFacts || null;
    const full = facts?.name || state?.ship || null;
    if (!full) return null;
    const guessed = QwMfd.makerOf(full);
    const maker = facts?.maker || guessed?.name || null;
    let name = guessed ? guessed.model : full;
    if (maker && name.toLowerCase().startsWith(maker.toLowerCase() + ' ')) name = name.slice(maker.length + 1);
    return { name: name || full, maker, cls: facts?.class || null, picture: !!facts?.picture,
      ground: /ground|gravlev|wheel/i.test(facts?.kind || '') };
  }

  /* What the game itself says it is doing (5.0's game block): the menu,
     loading, or an Arena Commander mode. Null when it said nothing. */
  function phase(state) {
    const g = gameClosed(state) ? null : state?.game;
    if (!g) return null;
    if (g.state === 'FRONT_END' || g.mode === 'SC_Frontend') return { where: say('Main menu'), out: true };
    if (g.state === 'LOADING') return { where: say('Loading'), out: true };
    if (g.mode && /^EA_/.test(g.mode)) {
      const mode = g.mode.slice(3).replace(/_/g, ' ').replace(/([a-z])([A-Z0-9])/g, '$1 $2').trim();
      return { where: null, arena: mode, out: false };
    }
    return null;
  }

  /* The headline's words are the Now page's (NOW_DOING in app.js): a test
     loads both and fails if they part. */
  const DOING = {
    flight: 'Flying the {ship}', combat: 'In combat in the {ship}', mining: 'Mining with the {ship}',
    salvage: 'Salvaging with the {ship}', scan: 'Scanning from the {ship}', ground: 'Driving the {ship}',
  };

  /* One sentence for the moment, the maker, the place with its law, and
     where the place came from: the game's own word (5.0) or the logs'. */
  function headline(state, now = Date.now(), streaming = false) {
    const s = state || {};
    const closed = gameClosed(s, streaming);
    const p = phase(s);
    const ship = shipWords(s);
    const seat = closed ? null : s.seat || null;
    const situation = closed || p?.out ? null : s.situation || null;
    const onFoot = !closed && !p?.out && (situation === 'foot' || Boolean(seat && seat.where !== 'ship'));
    const inShip = !closed && !p?.out && !onFoot && (seat?.where === 'ship' || Boolean(situation));
    const says = closed ? null : s.gameSays || null;
    const told = says?.place?.length ? says.place.slice(-3) : null;
    const where = p?.out ? [] : told || [s.locationSystem, s.locationBody, s.location].filter((x, i, all) => x && all.indexOf(x) === i);
    const place = where[where.length - 1] || null;

    let text;
    if (!state) text = say('Connecting');
    else if (closed) text = say('Game closed');
    else if (p?.out) text = p.where;
    else if (p?.arena) text = say('Arena: {mode}', { mode: p.arena });
    else if (onFoot) text = place ? say('On foot in {place}', { place }) : say('On foot');
    else if (inShip && ship && DOING[situation]) text = say(DOING[situation], { ship: ship.name });
    else if (inShip && ship) text = say('In the {ship}', { ship: ship.name });
    else if (s.inGame) text = place ? say('At {place}', { place }) : say('In the game');
    else text = say('In the menus');

    const law = says?.law ? (/\blaw\b|jurisdiction/i.test(says.law) ? says.law : say('{law} law', { law: says.law })) : null;
    return {
      text,
      source: closed ? say('Game closed') : p?.out || told ? say('From the game') : s.location ? say('From the logs') : null,
      maker: inShip && ship ? ship.maker : null,
      ship,
      where,
      law,
      armistice: Boolean(says?.armistice),
      crime: Number(says?.crimeStat) > 0 ? Number(says.crimeStat) : 0,
      clock: sessionClock(s, now, streaming),
      closed,
      onFoot,
      inShip,
    };
  }

  /* A contract's time left as "1 h 05 min" or "12 min", "ended" once past. */
  function endsIn(endsAt, now = Date.now()) {
    const at = endsAt ? Date.parse(endsAt) : NaN;
    if (!Number.isFinite(at)) return null;
    const minutes = Math.floor((at - now) / 60000);
    if (minutes < 0) return say('ended');
    const h = Math.floor(minutes / 60), m = minutes % 60;
    return h ? say('{h} h {m} min', { h, m: pad(m) }) : say('{m} min', { m });
  }

  /* The tracked contract, only while the game says one is tracked (5.0,
     ContractMemory on the server keeps its details between frames). */
  function contract(state, now = Date.now(), streaming = false) {
    if (gameClosed(state, streaming)) return null;
    const c = state?.gameSays?.contract;
    if (!c?.title) return null;
    const total = Math.max(0, Number(c.total) || 0);
    const done = Math.max(0, Number(c.done) || 0);
    return { giver: c.giver || null, title: c.title, objective: c.objective || null,
      done: total ? Math.min(total, done) : done, total, left: endsIn(c.endsAt, now) };
  }

  /* The air outside against the suit, the Now panel's foot line: the
     server's verdict from the stream and the suit worn. */
  function suitLine(state, streaming = false) {
    const env = gameClosed(state, streaming) ? null : state?.environment;
    if (!env || env.outside == null) return null;
    const text = env.verdict === 'cold' ? say('Too cold for your suit') : env.verdict === 'hot' ? say('Too hot for your suit')
      : env.verdict === 'ok' ? say('Suit fine for outside') : null;
    const tone = env.verdict === 'cold' || env.verdict === 'hot' || env.breathable === false ? 'warn' : env.verdict === 'ok' ? 'ok' : null;
    return text ? { text, tone } : null;
  }

  const telemetryValues = t => (t?.enabled && t.link === 'streaming' && t.values) || null;

  /* The motion's input from the flight model, as the Now page builds it:
     where the speed sits on the speed gauge's scale, the climb where a height
     is sent, boost while engaged, and the heading when the frame has one. */
  function motionInput(fly, values) {
    if (!fly || fly.kind !== 'flight') return null;
    const speed = Math.abs(Number(fly.gauge?.speed) || 0);
    return { speed, ratio: Math.min(1, speed / QwMfd.speedScale(speed)), climb: fly.height ? fly.climb : null,
      boost: values?.['vehicle.state.flight.instruments.boost.engaged'] === true, heading: fly.heading ?? null };
  }

  /* Everything the display shows for this moment, in one model.
     - mode 'ship' while the game says the pilot is in a vehicle, 'foot'
       while it says on foot, in EVA or seated outside one (the vitals still
       come), else 'none' with the reason in `message`;
     - `fly` is the MFD's packed FLIGHT model (cruise, fight or landing by
       `flight`, the caller's QwMfd.flightStep memory);
     - `alerts` are only the lit lamps, most serious first, and the warnings
       the MFD raises beside them (gear up near the ground, body readings
       gone red), each with its level so the drawing can say it by shape. */
  function model({ state = null, telemetry = undefined, flight = null, look = '', now = Date.now(), live = undefined, trail = [], gunNames = null } = {}) {
    const streaming = !!telemetryValues(telemetry);
    const head = headline(state, now, streaming);
    const out = { head, contract: contract(state, now, streaming), mode: 'none', message: null, fly: null, body: null,
      alerts: { sent: 0, lit: [] }, motion: null, suit: null, link: telemetry?.link || null, target: null, guns: null, power: null };
    if (telemetry === undefined) { out.message = say('Connecting to Quantum Wake…'); return out; }
    if (head.closed) { out.message = say('The game is closed. The ship and its readings come back when it streams again.'); return out; }
    const flyModel = QwMfd.instrument('fly', telemetry, null, flight);
    const v = telemetryValues(telemetry);
    if (flyModel?.kind === 'flight') {
      out.mode = 'ship';
      out.fly = flyModel;
      out.alerts = flyModel.alerts || { sent: 0, lit: [] };
      // Gear up near the ground leads the lamps, after PULL UP, which
      // flightAlerts puts first because nothing is more urgent than the
      // ground: sinking too fast to stop is the news, the gear is why.
      if (flyModel.gauge?.gearUpLow) {
        const lit = out.alerts.lit;
        const after = lit.filter(a => a.id === 'terrain').length;
        out.alerts = { ...out.alerts, lit: [...lit.slice(0, after), { id: 'gear', name: say('GEAR UP'), level: 'warning', flash: true }, ...lit.slice(after)] };
      }
      out.motion = QwMfd.motion(motionInput(flyModel, v), look);
      // The small cards (1.4.41): drawn only when ticked, but cheap enough to
      // build every frame, so ticking one shows it at once.
      out.target = targetCard(live, trail);
      out.guns = QwMfd.instrument('weapons', telemetry, gunNames);
      out.power = powerCard(v, QwMfd.powerPips(live, now), telemetry.lit);
      return out;
    }
    const body = flyModel?.kind === 'body' ? flyModel
      : v && (v['actor.vitals.health.current'] !== undefined || v['actor.state.locomotion']) ? QwMfd.bodyModel(v, { downed: QwMfd.downedWanted(telemetry) }) : null;
    if (body) {
      out.mode = 'foot';
      out.body = body;
      out.suit = suitLine(state, streaming);
      // The crime stat is the headline's; the rest are the body's own alarms.
      out.alerts = { sent: body.rings.length, lit: body.warnings.filter(w => !/^CS \d/.test(w)).map(w => ({ id: 'body-' + w, name: w, level: 'warning', flash: false })) };
      return out;
    }
    out.message = flyModel?.message || say('Waiting for the game’s telemetry.');
    if (telemetry?.enabled && telemetry.link === 'streaming' && !v?.['vehicle.state.class_name']) out.message = say('Not in a ship, and no vitals in the frame.');
    return out;
  }

  /* ---------- modules and situations (1.4.41) ----------
     "It would be nice to be able to select different cockpit modules, some
     adapting depending on what the user is doing, like on foot, in ship"
     (Nicolas, 2026-12-20). The display is a set of named modules, and each
     situation the app already tells apart - the MFD's three flight views and
     on foot - has its own set. Quantum Wake's set for each is the display as
     it was before 1.4.41, so nothing moves for a pilot who never opens the
     settings. A module is placed by the window's shape, never by the pilot:
     the choice is what is on the display, not where. */
  const SITUATIONS = [
    { id: 'cruise', name: 'In a ship', about: 'Flying, in quantum, or sat on a pad: whenever the ship is not fighting or landing.' },
    { id: 'fight', name: 'In a fight', about: 'A lock, a missile, a hit, or shields or hull falling, and 20 s after the last of them.' },
    { id: 'landing', name: 'Landing', about: 'Low over the ground and coming down, or hovering with the gear out.' },
    { id: 'foot', name: 'On foot', about: 'Walking, in EVA, or seated anywhere but a ship.' },
  ];
  /* `where`: the regions of the grid a module draws into, by mode. The new
     ones (target, guns, power) share one region, a column of small cards,
     so turning them on does not crowd the big readings either side of the
     ship. Every reading in them is one the MFD already models from the
     stream or the screen reader: nothing here is new data. */
  const MODULES = [
    { id: 'head', name: 'Headline', about: 'What you are doing and where, the law there, and the session clock.', ship: ['head'], foot: ['head'] },
    { id: 'contract', name: 'Tracked contract', about: 'The contract the game says you are tracking, its next step and time left.', ship: ['head'], foot: ['head'] },
    { id: 'flight', name: 'Flight', about: 'Speed with the modes and gear under it; radar altitude and climb near the ground.', ship: ['left'] },
    { id: 'quantum', name: 'Quantum drive', about: 'In open space, the drive’s state, and on a jump where to, how far and how long.', ship: ['left'] },
    { id: 'picture', name: 'Ship picture', footName: 'You', about: 'The hull from above, an arc for each shield face, the heading and the motion.',
      footAbout: 'A figure inside a ring for your health.', ship: ['ship'], foot: ['ship'] },
    { id: 'protection', name: 'Protection', about: 'Shields and each face, the hull, decoys and noise.', ship: ['right'] },
    { id: 'body', name: 'Vitals', about: 'Health, heart rate and body temperature; oxygen, the air outside and radiation.', foot: ['left', 'right'] },
    { id: 'suit', name: 'Suit', about: 'Whether your suit is fine for the temperature outside.', foot: ['right'] },
    { id: 'gauges', name: 'Gauges', about: 'Boost, hydrogen, quantum fuel (guns ready in a fight) and the G dial.', footAbout: 'Food and water.', ship: ['gauges'], foot: ['gauges'] },
    { id: 'alerts', name: 'Warning lights', about: 'Lit lamps only, most serious first.', footAbout: 'A vital gone red, no air, radiation.', ship: ['alerts'], foot: ['alerts'] },
    { id: 'target', name: 'Target', about: 'The ship you have locked, read off the screen: who, how far, closing or opening, its speed and how hurt it looks.', ship: ['extra'] },
    { id: 'guns', name: 'Guns', about: 'Each gun by name, ready, held or off, and how many are ready.', ship: ['extra'] },
    { id: 'power', name: 'Power', about: 'Which systems are switched on, and the pips when the power screen is read.', ship: ['extra'] },
  ];
  const SHIP_DEFAULT = ['head', 'contract', 'flight', 'quantum', 'picture', 'protection', 'gauges', 'alerts'];
  const DEFAULTS = { cruise: SHIP_DEFAULT, fight: SHIP_DEFAULT, landing: SHIP_DEFAULT, foot: ['head', 'contract', 'picture', 'body', 'suit', 'gauges', 'alerts'] };
  const footing = situation => (situation === 'foot' ? 'foot' : 'ship');
  const moduleName = (mod, situation) => (footing(situation) === 'foot' && mod.footName) || mod.name;
  const moduleAbout = (mod, situation) => (footing(situation) === 'foot' && mod.footAbout) || mod.about;
  /* The modules a situation offers, in the order the settings list them. */
  const modulesFor = situation => MODULES.filter(mod => mod[footing(situation)]).map(mod => ({ id: mod.id, name: say(moduleName(mod, situation)), about: say(moduleAbout(mod, situation)) }));
  /* Which situation the moment is: the flight view in a ship, on foot on
     foot, and the ship's set while there is neither (menus, closed). */
  const situationOf = m => (m?.mode === 'foot' ? 'foot' : m?.mode === 'ship' && ['fight', 'landing'].includes(m.fly?.view) ? m.fly.view : 'cruise');
  /* A layout's set for a situation, else Quantum Wake's. An id a later
     version dropped, or one for the other footing, is ignored; an empty set
     is the pilot's and is kept. */
  function selection(layout, situation) {
    const sit = DEFAULTS[situation] ? situation : 'cruise';
    const offered = new Set(modulesFor(sit).map(mod => mod.id));
    const saved = layout?.situations?.[sit];
    const list = Array.isArray(saved) ? saved : DEFAULTS[sit];
    return MODULES.map(mod => mod.id).filter(id => offered.has(id) && list.includes(id));
  }
  const isDefault = (layout, situation) => !Array.isArray(layout?.situations?.[situation]);

  /* ---------- the grid, for any selection ----------
     A module switched off gives its room to the others: the window's shape
     still picks the layout, and within it a region with nothing in it takes
     no track, so there is never a hole where a module was. Returned as the
     grid's own three properties, so the stylesheet keeps the sizes and the
     type and this decides only which tracks exist. `present` names the
     regions with something in them: head, left, ship, right, extra, gauges,
     alerts, and packed for the square shape. `deep` is a strip under 4.5:1,
     where the headline gets a row of its own (display.css). */
  const U = n => `calc(var(--u) * ${n})`;
  function grid(shapeName, present = {}, { deep = false } = {}) {
    const has = name => !!present[name];
    const rows = [], areas = [];
    let columns, message;
    const row = (size, cells) => { rows.push(size); areas.push(`"${cells.join(' ')}"`); };
    if (shapeName === 'strip') {
      const order = deep ? ['ship', 'left', 'right', 'extra', 'gauges', 'alerts'] : ['ship', 'left', 'right', 'extra', 'gauges', 'head', 'alerts'];
      let cells = order.filter(has);
      if (!cells.length) cells = ['mid'];
      // One column takes what is left: the headline on a thin strip, else
      // the gauges, else whatever is nearest the middle, and the lamps or
      // the ship last, so a short selection spreads out rather than
      // huddling at the left, and a strip of warnings alone spans it.
      // Unless nothing in it is made to stretch (1.4.43): readings and lamps
      // are as wide as their words, and stretching one of their columns only
      // moved the next region to the far end - on foot the vitals sat at the
      // left and the lamp line 1,100 px away at the right of a 1920 strip. A
      // set with no headline, gauges or cards is kept together in the middle.
      const stretchy = cells.length === 1 || cells.some(n => (n === 'head' && !deep) || n === 'gauges' || n === 'extra');
      const grow = stretchy ? ['head', 'gauges', 'extra', 'right', 'left', 'alerts', 'ship', 'mid'].find(n => cells.includes(n) && (n !== 'head' || !deep)) : null;
      const size = { ship: U(deep ? 28 : 27), left: 'auto', right: 'auto', extra: 'auto', gauges: 'auto', head: `minmax(${U(24)}, 1fr)`, alerts: U(22), mid: 'minmax(0, 1fr)' };
      columns = cells.map(n => (n === grow && n !== 'head' ? (['gauges', 'mid', 'ship'].includes(n) ? 'minmax(0, 1fr)' : 'minmax(auto, 1fr)') : size[n])).join(' ');
      if (deep && has('head')) row('auto', cells.map(() => 'head'));
      const mid = rows.length + 1;
      row(deep ? 'minmax(0, 1fr)' : U(27), cells);
      // A sentence over the readings, never over the ship or the headline.
      const first = cells[0] === 'ship' && cells.length > 1 ? 2 : 1;
      const head = cells.indexOf('head');
      message = `${mid} / ${first} / ${mid + 1} / ${head > first - 1 ? head + 1 : -1}`;
      return { columns, rows: rows.join(' '), areas: areas.join(' '), message, justify: stretchy ? '' : 'center' };
    }
    if (shapeName === 'tall') {
      columns = 'minmax(0, 1fr) minmax(0, 1fr)';
      const sides = has('left') && has('right') ? ['left', 'right'] : has('left') ? ['left', 'left'] : has('right') ? ['right', 'right'] : null;
      const grow = has('ship') ? 'ship' : sides ? 'sides' : has('extra') ? 'extra' : has('gauges') ? 'gauges' : 'mid';
      const fr = name => (name === grow ? (name === 'ship' || name === 'mid' ? 'minmax(0, 1fr)' : 'minmax(auto, 1fr)') : 'auto');
      if (has('head')) row('auto', ['head', 'head']);
      if (has('ship')) row(fr('ship'), ['ship', 'ship']);
      if (grow === 'mid') row(fr('mid'), ['mid', 'mid']);
      if (sides) row(fr('sides'), sides);
      if (has('extra')) row(fr('extra'), ['extra', 'extra']);
      if (has('gauges')) row(fr('gauges'), ['gauges', 'gauges']);
      if (has('alerts')) row('auto', ['alerts', 'alerts']);
      const at = rows.findIndex(r => r.includes('1fr')) + 1;
      message = `${at} / 1 / ${at + 1} / -1`;
      return { columns, rows: rows.join(' '), areas: areas.join(' '), message };
    }
    if (shapeName === 'square') {
      columns = 'minmax(0, 1fr)';
      const grow = has('packed') ? 'packed' : has('extra') ? 'extra' : 'mid';
      if (has('head')) row('auto', ['head']);
      if (has('packed')) row('minmax(0, 1fr)', ['packed']);
      if (grow === 'mid') row('minmax(0, 1fr)', ['mid']);
      if (has('extra')) row(grow === 'extra' ? 'minmax(auto, 1fr)' : 'auto', ['extra']);
      if (has('alerts')) row('auto', ['alerts']);
      const at = rows.findIndex(r => r.includes('1fr')) + 1;
      message = `${at} / 1 / ${at + 1} / -1`;
      return { columns, rows: rows.join(' '), areas: areas.join(' '), message };
    }
    // wide: the middle row is the readings either side of the ship, and
    // the small cards beyond them; it is always there, even empty, so the
    // grid fills the window and a message has somewhere to stand.
    let middle = ['left', 'ship', 'right', 'extra'].filter(has);
    if (!middle.length) middle = ['mid'];
    // With readings either side the ship keeps the width it had before
    // 1.4.41. With fewer neighbours it grows to the height of its row (the
    // window less the padding, the other rows and the gaps, display.css),
    // and the readings and cards share what is left, so a ship given the
    // room of a module switched off fills it rather than sitting small in
    // a wide cell with a gap beside it.
    const flanked = middle.includes('left') && middle.includes('right');
    const others = [has('head') && 12, has('gauges') && 14, has('alerts') && 5].filter(Boolean);
    const height = `calc(100vh - var(--u) * ${(4.4 + others.reduce((a, b) => a + b, 0) + 1.4 * others.length).toFixed(1)})`;
    columns = middle.map(n => (n === 'ship' ? (flanked ? U(48) : `minmax(0, ${height})`) : n === 'extra' ? 'minmax(0, .85fr)' : 'minmax(0, 1fr)')).join(' ');
    if (has('head')) row(U(12), middle.map(() => 'head'));
    const mid = rows.length + 1;
    row('minmax(0, 1fr)', middle);
    if (has('gauges')) row(U(14), middle.map(() => 'gauges'));
    if (has('alerts')) row(U(5), middle.map(() => 'alerts'));
    message = `${mid} / 1 / ${mid + 1} / -1`;
    return { columns, rows: rows.join(' '), areas: areas.join(' '), message };
  }
  /* What goes when a selection is more than the window can hold: the small
     cards, power first and the target last, since a lock is what a pilot
     turns the target on for. Only the cards: Quantum Wake's own sets do not
     overflow at the sizes checked (docs/plan-display.md), and a strip too
     thin even for those clips a figure as it always has, so a display
     nobody configured never loses a module to this. The settings say which
     cards went. */
  const SQUEEZE = ['power', 'guns', 'target'];

  /* ---------- the small cards ---------- */
  /* The lock, as the Target page reads it (QwMfd.pageInstrument), with its
     name: the panel's printed hull, else the likeliest at its odds and said
     to be a guess. Only from the screen reader, which since 1.4.24 shows
     nothing until two reads agree; the stream says nothing about a lock. */
  function targetCard(live, trail) {
    if (!live) return { state: 'unknown' };
    if (!live.enabled) return { state: 'off' };
    const t = live.status?.combat?.target;
    const read = QwMfd.pageInstrument('target', { live, trail });
    if (!t || !read) return { state: 'none' };
    const top = Array.isArray(t.candidates) ? t.candidates[0] : null;
    const name = t.name || (top?.name ? say('Likely {ship} · {p}%', { ship: top.name, p: Math.round((Number(top.chance) || 0) * 100) }) : say('Not identified yet'));
    return { state: 'locked', ...read, name, guessed: !t.name, cls: t.class || null };
  }
  /* What is switched on. proto3 leaves a false out, so a system the ship
     sends nothing for is off, as POWER reads it - and a ship with every
     system off sends no power value at all. Its power message still
     arrives, empty, and the server marks it: the power-plant switch's lamp
     in `lit` is there exactly when the frame carried vehicle.state.power
     (StreamDeckState.Read), "off" when everything is. So the card tells a
     ship powered down from one that sends no switches by that, not by the
     values, which until 1.4.55 called a dark ship "sends no power". */
  const POWER_GROUPS = [['engines', 'Engines'], ['shield_generators', 'Shields'], ['weapons', 'Weapons'], ['powerplants', 'Power plant'], ['coolers', 'Coolers'], ['life_support', 'Life support'], ['sensors', 'Sensors']];
  const POWER_SECTION_LAMP = 'spaceship_power/v_power_toggle';
  function powerCard(values, pips, lit = null) {
    if (!values) return null;
    const sent = lit?.[POWER_SECTION_LAMP] !== undefined || Object.keys(values).some(k => k.startsWith('vehicle.state.power.'));
    const systems = POWER_GROUPS.map(([k, name]) => ({ id: k, name: say(name), on: values['vehicle.state.power.' + k] === true }));
    return { sent, dark: sent && !systems.some(s => s.on), systems, pips: pips?.columns?.length ? pips : null };
  }

  /* ---------- an example, for the settings ----------
     The settings show each situation's set as it is ticked, and the pilot
     setting the display up at the desk is usually not in that situation -
     often not in the game at all. So while the settings are open, a
     situation the game is not in is drawn from these frames, and the page
     says EXAMPLE over it: none of it is the pilot's. The ship is the
     pilot's own when the app knows it, so the outline is the one they fly. */
  function example(situation, { state = null, now = Date.now() } = {}) {
    const facts = state?.shipFacts?.class ? state.shipFacts : { class: 'ANVL_Hornet_F7C_Mk2', name: 'Anvil F7C Hornet Mk II', maker: 'Anvil Aerospace', picture: true, kind: 'Spaceship' };
    const foot = situation === 'foot';
    const landingNow = situation === 'landing';
    const values = foot ? {
      'actor.state.locomotion': 'ON_FOOT', 'actor.vitals.health.current': 86, 'actor.vitals.health.max': 100, 'actor.vitals.heart_rate': 92,
      'actor.vitals.body_temperature.current': 36.9, 'actor.vitals.oxygen.current': 94, 'actor.vitals.oxygen.max': 100,
      'actor.vitals.hunger.current': 64, 'actor.vitals.hunger.max': 100, 'actor.vitals.thirst.current': 22, 'actor.vitals.thirst.max': 100,
      'actor.environment.external_temperature': -38, 'actor.environment.breathable_atmosphere': true,
    } : {
      'vehicle.state.class_name': facts.class, 'vehicle.state.type': 'SPACESHIP', 'actor.state.crew_role': 'PILOT', 'actor.state.locomotion': 'SEATED',
      'vehicle.state.master_mode.mode': 'SCM', 'vehicle.state.flight.state.gear': landingNow ? 'DEPLOYED' : 'RETRACTED',
      'vehicle.state.flight.instruments.speed': landingNow ? 14 : situation === 'fight' ? 186 : 1240,
      'vehicle.state.flight.instruments.radar_altitude': landingNow ? 62 : 3.40282e38,
      'vehicle.state.flight.instruments.vertical_speed_indicator': landingNow ? -3.4 : 0,
      'vehicle.state.flight.instruments.heading': 284, 'vehicle.state.flight.instruments.g_meter.current': situation === 'fight' ? 4.2 : 1.1,
      'vehicle.state.flight.instruments.g_meter.max': situation === 'fight' ? 6.8 : 2.4,
      'vehicle.state.flight.instruments.boost.reserves': situation === 'fight' ? 0.42 : 0.9, 'vehicle.state.flight.instruments.hydrogen_fuel': 0.71,
      'vehicle.state.flight.instruments.quantum_fuel': 0.58,
      'vehicle.state.power.engines': true, 'vehicle.state.power.shield_generators': true, 'vehicle.state.power.weapons': true,
      'vehicle.state.power.powerplants': true, 'vehicle.state.power.coolers': true, 'vehicle.state.power.life_support': true,
      'vehicle.state.shields.level': situation === 'fight' ? 0.58 : 1,
      'vehicle.state.shields.faces[0]': situation === 'fight' ? 0.31 : 1, 'vehicle.state.shields.faces[1]': 1,
      'vehicle.state.shields.faces[2]': situation === 'fight' ? 0.64 : 1, 'vehicle.state.shields.faces[3]': 1,
      'vehicle.state.health': situation === 'fight' ? 0.82 : 1,
      'vehicle.state.quantum_travel.state': landingNow ? 'OFF' : 'IDLE',
      'weapons.weapons[0].name': 'BEHR_LaserCannon_S2', 'weapons.weapons[0].ready_to_fire': true, 'weapons.weapons[0].is_powered': true, 'weapons.weapons[0].contained_in_preset': true,
      'weapons.weapons[1].name': 'BEHR_LaserCannon_S2', 'weapons.weapons[1].ready_to_fire': true, 'weapons.weapons[1].is_powered': true, 'weapons.weapons[1].contained_in_preset': true,
      'weapons.weapons[2].name': 'KLWE_MassDriver_S2', 'weapons.weapons[2].is_powered': situation === 'fight', 'weapons.weapons[2].contained_in_preset': true,
      'weapons.countermeasures[0].type': 'DECOY', 'weapons.countermeasures[0].amount': situation === 'fight' ? 6 : 12,
      'weapons.countermeasures[1].type': 'NOISE', 'weapons.countermeasures[1].amount': situation === 'fight' ? 3 : 8,
      'vehicle.state.annunciators.wpn': 'NOMINAL', 'vehicle.state.annunciators.pwr': 'NOMINAL',
      ...(situation === 'fight' ? { 'vehicle.state.annunciators.misl': 'MAJOR_FLASHING', 'vehicle.state.annunciators.shld': 'MINOR_ON' } : {}),
      ...(landingNow ? { 'vehicle.state.annunciators.prox': 'MINOR_ON' } : {}),
    };
    // Cruising, the drive lined up on a jump, so the trip module has a trip to show.
    if (situation === 'cruise') Object.assign(values, {
      'vehicle.state.quantum_travel.state': 'ALIGNING', 'vehicle.state.quantum_travel.destination.display_name': 'Port Tressler',
      'vehicle.state.quantum_travel.remaining_distance_m': 18.4e9, 'vehicle.state.quantum_travel.spool_ratio': 0.8,
    });
    const reading = { available: true, enabled: true, link: 'streaming', ageMs: 30, values, lit: {}, figures: {} };
    const sample = {
      connected: true, inGame: true, gameRunning: true, situation: foot ? 'foot' : situation === 'fight' ? 'combat' : 'flight',
      ship: facts.name, shipFacts: facts, seat: { where: foot ? 'on-foot' : 'ship', warnings: [], attention: [] },
      sessionStarted: new Date(now - 47 * 60000).toISOString(),
      gameSays: { place: foot ? ['Stanton', 'microTech', 'New Babbage'] : ['Stanton', 'Hurston', 'Lorville'], law: foot ? 'microTech' : 'Hurston Dynamics', armistice: foot, crimeStat: 0,
        contract: { title: 'Deliver 12 SCU of medical supplies', giver: 'Covalex', objective: 'Drop off the cargo at HDMS-Edmond', done: 1, total: 3, endsAt: new Date(now + 64 * 60000).toISOString() } },
      environment: foot ? { outside: -38, verdict: 'ok', breathable: true } : null,
    };
    const flight = { ...QwMfd.flightIdle(), view: situation === 'fight' ? 'fight' : landingNow ? 'landing' : 'cruise', why: situation === 'fight' ? 'lock' : null, fightAt: situation === 'fight' ? now : null };
    const live = { enabled: true, status: { combat: { target: situation === 'fight' ? {
      name: 'Cutlass Black', class: 'DRAK_Cutlass_Black', candidates: [], stance: 'hostile', hull: 'damaged', rangeKm: 1.84, speedMs: 176,
      em: 9800, ir: 6200, crossSection: 14500, disabled: false } : null } }, power: null };
    const trail = situation === 'fight' ? [{ km: 2.1, at: now - 3000 }, { km: 1.84, at: now }] : [];
    return { state: sample, reading, flight, live, trail };
  }

  return { shape, STRIP_FROM, SQUARE_BELOW, SMALL_BELOW, TALL_BELOW, telemetryNow, sessionClock, shipWords, headline, contract, endsIn, suitLine, motionInput, model, DOING,
    SITUATIONS, MODULES, DEFAULTS, SQUEEZE, modulesFor, situationOf, selection, isDefault, grid, targetCard, powerCard, example };
})();
