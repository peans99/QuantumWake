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
  function model({ state = null, telemetry = undefined, flight = null, look = '', now = Date.now() } = {}) {
    const streaming = !!telemetryValues(telemetry);
    const head = headline(state, now, streaming);
    const out = { head, contract: contract(state, now, streaming), mode: 'none', message: null, fly: null, body: null,
      alerts: { sent: 0, lit: [] }, motion: null, suit: null, link: telemetry?.link || null };
    if (telemetry === undefined) { out.message = say('Connecting to Quantum Wake…'); return out; }
    if (head.closed) { out.message = say('The game is closed. The ship and its readings come back when it streams again.'); return out; }
    const flyModel = QwMfd.instrument('fly', telemetry, null, flight);
    const v = telemetryValues(telemetry);
    if (flyModel?.kind === 'flight') {
      out.mode = 'ship';
      out.fly = flyModel;
      out.alerts = flyModel.alerts || { sent: 0, lit: [] };
      if (flyModel.gauge?.gearUpLow) out.alerts = { ...out.alerts, lit: [{ id: 'gear', name: say('GEAR UP'), level: 'warning', flash: true }, ...out.alerts.lit] };
      out.motion = QwMfd.motion(motionInput(flyModel, v), look);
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

  return { shape, STRIP_FROM, SQUARE_BELOW, SMALL_BELOW, TALL_BELOW, telemetryNow, sessionClock, shipWords, headline, contract, endsIn, suitLine, motionInput, model, DOING };
})();
