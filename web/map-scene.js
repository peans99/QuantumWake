/* What the 3D map is given to draw (1.4.84), apart from the page that shows
   it: which places are on a system's map and where, where the pilot is on it,
   and the two ends of a jump. web/map3d.js draws what comes out of here.

   Lifted from app.js's map3dModel and toldPlace because the cockpit display's
   map widget needs the same scene and must not load app.js (45,000 lines to
   draw one small window, docs/plan-display.md). app.js still carries its own
   copy; until it calls this one, MapSceneTests holds the two to the same
   answer on the same data. Pure: no DOM and no fetching, so both pages and
   the tests can call it. Needs mfd-core.js loaded first, for the words. */
'use strict';
window.QwMapScene = (() => {
  const say = QwMfd.say;

  const MAP_KIND_COLOURS = {
    City: '#b6d2df', Station: '#8fbacb', RestStop: '#91bdb5',
    Outpost: '#c7b89c', Mine: '#bba585', Asteroid: '#9da9b7',
    Research: '#b3abc9', DistributionCentre: '#b4bdcb', JumpPoint: '#d4dfe8',
    MissionBeacon: '#d6bb86', Unknown: '#8495a6',
  };
  const SYSTEM_COLOURS = { Stanton: '#d6c39e', Pyro: '#c39988', Nyx: '#a6b3d0' };
  /* Muted tints that tell the planets apart; the starmap gives no colours, so these are ours. */
  const BODY_TINTS = {
    hurston: '#c2a06c', crusader: '#d9ab8a', arccorp: '#b98068', microtech: '#a9c9dc',
    'pyro i': '#a88672', monox: '#b98f62', bloom: '#93ab82', 'pyro iv': '#a3978c', 'pyro v': '#93b591', terminus: '#9aa5b5',
    'nyx i': '#94a1c6',
  };

  /* A mark per kind, in a box from -1 to 1 (app.js KIND_SHAPES says what each one is). */
  const KIND_SHAPES = {
    // A skyline with three distinct towers. The stepped outline survives a dense
    // cluster while the inset reads as streets when the map frames a city.
    City: [
      { tag: 'path', attrs: { d: 'M-1 .9V-.2H-.58V-1H-.16V.2H.18V-.68H.64V.04H1V.9Z' } },
      { tag: 'path', open: true, inset: true, attrs: { d: 'M-.8 .34H.8M-.37-.7V.68M.4-.35V.68' } },
    ],
    // A top-down docking spine with lateral berths. It reads as a built station
    // rather than a face-like cluster of lobes when a highlighted mark is large.
    Station: [
      { tag: 'path', attrs: { d: 'M-.22-1H.22V-.44H.68L1-.16V.16L.68.44H.22V1H-.22V.44H-.68L-1 .16V-.16L-.68-.44H-.22Z' } },
      { tag: 'path', open: true, inset: true, attrs: { d: 'M-.22-.7H.22M-.52 0H.52M-.22 .7H.22' } },
    ],
    // A pad marker: octagonal perimeter and a compact H for the landing berth.
    RestStop: [
      { tag: 'path', attrs: { d: 'M-.55-1H.55L1-.55V.55L.55 1H-.55L-1 .55V-.55Z' } },
      { tag: 'path', open: true, inset: true, attrs: { d: 'M-.38-.45V.45M.38-.45V.45M-.38 0H.38' } },
    ],
    // A staffed surface outpost: a low habitat, mast, and one status window.
    Outpost: [
      { tag: 'path', attrs: { d: 'M-1 .72V.22L-.38-.45V-1H.02V-.45L.68.08V.72Z' } },
      { tag: 'path', open: true, inset: true, attrs: { d: 'M-.7 .35H.42M-.18-1v-.22M.2 .1h.2' } },
    ],
    // An open headframe with a crossbeam reads as mining rather than a warning.
    Mine: [
      { tag: 'path', open: true, inset: true, attrs: { d: 'M-1 .9 0-1 1 .9M-.62 .2H.62M-.32-.35H.32M-1 .9H1' } },
    ],
    // A chipped rock with two crater cuts. It stays asymmetric at map scale.
    Asteroid: [
      { tag: 'path', attrs: { d: 'M-.76-.84 .42-.73 1-.08.47.9-.72.63-1-.14ZM-.22-.3a.22.22 0 1 0 0 .44.22.22 0 1 0 0-.44ZM.43.2a.14.14 0 1 0 0 .28.14.14 0 1 0 0-.28Z' }, evenodd: 1 },
    ],
    // A flask reads as research while leaving the medical cross exclusively to clinics.
    Research: [
      { tag: 'path', attrs: { d: 'M-.34-1H.34V-.34L.88.62Q.94.92.58.92H-.58Q-.94.92-.88.62L-.34-.34Z' } },
      { tag: 'path', open: true, inset: true, attrs: { d: 'M-.48 .4H.48M-.18-.68H.18' } },
    ],
    // Stacked containers plus a directional seam make a freight depot distinct from a city.
    DistributionCentre: [
      { tag: 'path', attrs: { d: 'M-1-.78H.3V-.1H1V.78H-.3V.1H-1Z' } },
      { tag: 'path', open: true, inset: true, attrs: { d: 'M-.72-.44H.02M-.02 .44H.72M-.36-.78V-.1M.36 .1V.78' } },
    ],
    // A gate with a star cutout describes a jump point without reusing a diamond.
    JumpPoint: [
      { tag: 'path', attrs: { d: 'M-1 .85V-.35L-.35-1H.35L1-.35V.85H.5V-.18L.18-.55H-.18L-.5-.18V.85Z' } },
      { tag: 'path', open: true, inset: true, attrs: { d: 'M0-.35V.45M-.34.05H.34' } },
    ],
    // A transmitter with two short waves gives mission beacons a different rhythm.
    MissionBeacon: [
      { tag: 'path', attrs: { d: 'M0-1 .5.72H-.5Z' } },
      { tag: 'path', open: true, inset: true, attrs: { d: 'M-.78-.56-.98-.35M.78-.56 .98-.35M-.9 .08-1 .28M.9 .08 1 .28M-.62.72H.62' } },
    ],
  };
  /* Unknown places use a four-tick locator so every default is a real icon. */
  const PLAIN_MARK = [{ tag: 'path', open: true, attrs: { d: 'M0-1v.46M0 .54V1M-1 0h.46M.54 0H1' } }];

  const lowerKeys = table => new Map(Object.entries(table || {}).map(([name, value]) => [name.toLowerCase(), value]));
  const at3d = p => ({ x: p.x, y: p.y, z: p.z || 0 });
  const same = (a, b) => String(a || '').trim().toLowerCase() === String(b || '').trim().toLowerCase();
  /* "Stanton System", as the stream names it, and "Stanton", as the logs do. */
  const bareSystem = name => String(name || '').trim().replace(/ system$/i, '') || null;
  const landmarkKind = type => (type.startsWith('Outpost') ? 'Outpost' : type.startsWith('Manmade') ? 'Station'
    : type.startsWith('Asteroid') ? 'Asteroid' : type === 'LandingZone' ? 'City' : 'Unknown');

  /* How far a system's disc reaches, in metres: its farthest body or belt. */
  function systemReach(data, system) {
    const key = system.toLowerCase();
    return Math.max(1,
      ...Object.values(data.positions?.[key] || {}).map(b => Math.hypot(b.x, b.y)),
      ...(data.bands?.[key] || []).map(b => b.outer));
  }

  /* A stable bearing for a place whose spot is not known, from its name, so it
     does not jump between draws and two of a family do not stack. */
  function nameAngle(name) {
    // FNV-1a, then mixed: names that differ only in their last digit - "QV
    // Extraction Station 006" and "...029" - must land far apart, and a plain
    // rolling hash put all five within a degree.
    let h = 0x811c9dc5;
    for (const ch of name) h = Math.imul(h ^ ch.charCodeAt(0), 0x01000193);
    h ^= h >>> 15;
    h = Math.imul(h, 0x2c1b3c6d);
    h ^= h >>> 12;
    return ((h >>> 0) % 3600) / 3600 * Math.PI * 2;
  }

  /* The bodies, the belts, and every place the starmap gives a spot or a
     range; the rest are counted rather than put somewhere. `data` is
     /api/map's answer. The options are what the Map page's toolbar decides
     (a search, a filter, price shading with `unlit` for a place with no
     price); without them it is the plain map. */
  function model(data, system, { locations = null, highlight = null, shades = null, unlit = null, find = '', landmarks: wantLandmarks = true, density = 'auto' } = {}) {
    const key = system.toLowerCase();
    const reach = systemReach(data, system);
    const positions = data.positions?.[key] || {};
    const bodies = [...lowerKeys(positions)]
      .filter(([, at]) => at.x || at.y)
      .map(([lower, at]) => ({
        lower, name: Object.keys(positions).find(name => name.toLowerCase() === lower),
        x: at.x, y: at.y, z: 0, radius: at.radius || null, sites: [], system,
      }))
      .sort((a, b) => (b.radius || 0) - (a.radius || 0));
    // A smaller body close to a larger one is drawn as its moon.
    bodies.forEach((body, i) => {
      const parent = bodies.slice(0, i).find(other => !other.moon && Math.hypot(other.x - body.x, other.y - body.y) < reach * 0.02);
      body.moon = Boolean(parent);
      body.colour = BODY_TINTS[body.lower] || BODY_TINTS[parent?.lower] || '#9fb0c0';
    });

    const bodyNamed = new Map(bodies.map(body => [body.lower, body]));
    const exact = lowerKeys(data.places?.[key]);
    const ranges = lowerKeys(data.spread?.[key]);
    const spots = new Map();
    const places = [];
    let unplaced = 0;
    for (const location of locations || (data.nodes || []).filter(l => l.system === system)) {
      const name = (location.name || '').toLowerCase();
      const body = bodyNamed.get((location.body || '').toLowerCase());
      body?.sites.push(location);
      if (bodyNamed.has(name)) { spots.set(location.rawId, { ...at3d(bodyNamed.get(name)), exact: true }); continue; }

      let at = exact.get(name);
      // A range is only for a place in open space. Pyro has thirty "Derelict
      // Outpost" on known planets, and one range put them all on one spot between them.
      const range = at || body ? null : ranges.get(name);
      if (range) {
        const middle = (range[0] + range[1]) / 2;
        const bearing = nameAngle(location.name);
        at = { x: Math.cos(bearing) * middle, y: Math.sin(bearing) * middle, z: 0 };
      }
      if (!at) {
        // Known to be on a body, not where on it: good enough for "you are
        // here" and a jump's far end, which then name the body.
        if (body) spots.set(location.rawId, { ...at3d(body), exact: false, body: body.name });
        unplaced++;
        continue;
      }
      const spot = at3d(at);
      spots.set(location.rawId, { ...spot, exact: true });

      const been = location.visits > 0;
      const lit = highlight?.has(location.rawId) ?? false;
      const shade = lit ? shades?.get(location.rawId) : null;
      places.push({
        id: location.rawId, name: location.name, ...spot, location,
        size: 6.5 + Math.min(2.5, Math.sqrt(location.visits || 0) * 0.5),
        colour: shade?.colour ?? (unlit || MAP_KIND_COLOURS[location.kind] || MAP_KIND_COLOURS.Unknown),
        shape: KIND_SHAPES[location.kind] ?? PLAIN_MARK,
        solid: been || Boolean(shade), lit, shade: shade?.colour ?? null,
        estimate: range ? { range, star: system } : null,
        priority: (lit ? 1e7 : 0) + (location.visits || 0) * 10 + (['City', 'Station', 'RestStop', 'JumpPoint'].includes(location.kind) ? 5 : 0),
      });
    }

    // The rest of the starmap: a name and a spot, and nothing else known.
    const landmarks = !wantLandmarks ? [] : (data.landmarks?.[key] || []).map(place => ({ ...place, lit: Boolean(find) && place.name.toLowerCase().includes(find) }));
    const searching = Boolean(highlight) || landmarks.some(place => place.lit);
    for (const place of places) place.dim = searching && !place.lit;
    for (const place of landmarks) {
      const kind = landmarkKind(place.type);
      places.push({
        id: `starmap:${place.name}`, name: place.name, ...at3d(place),
        location: { rawId: `starmap:${place.name}`, name: place.name, kind, system, visits: 0, starmapOnly: true },
        size: 6, colour: unlit || MAP_KIND_COLOURS[kind], shape: KIND_SHAPES[kind] ?? PLAIN_MARK,
        solid: false, lit: place.lit, dim: searching && !place.lit, shade: null, estimate: null,
        priority: (place.lit ? 1e7 : 0) + (kind === 'Station' ? 3 : 0),
      });
    }

    return {
      system, reach, bodies, places, unplaced, spots, landmarks: landmarks.length, bands: data.bands?.[key] || [],
      colour: SYSTEM_COLOURS[system] || '#9fb8ff', density,
      words: { lit: n => say('{n} lit', { n }), far: n => say('{n} lit on the far side', { n }) },
    };
  }

  /* The atlas place in the game's own chain, "Stanton System, microTech, Port
     Tressler": the innermost one the map knows. Pyro has thirty places called
     Derelict Outpost, so a name shared inside a system counts only when the
     chain also gives the body that settles it. */
  function toldPlace(state, atlas) {
    const chain = state?.where?.source === 'game' ? state.where.chain : null;
    if (!chain?.length) return null;
    const words = chain.map(name => name.trim().toLowerCase());
    const system = words[0].replace(/ system$/, '');
    for (let i = words.length - 1; i > 0; i--) {
      const hits = atlas.filter(l => (l.system || '').toLowerCase() === system && (l.name || '').toLowerCase() === words[i]);
      if (hits.length === 1) return hits[0];
      const onBody = hits.filter(l => l.body && words.includes(l.body.toLowerCase()));
      if (onBody.length === 1) return onBody[0];
      if (hits.length) return null;
    }
    return null;
  }

  /* Where a name sits on this scene: an atlas place, one the star map alone
     knows (the gateways, most outposts), or a body itself. The Map page looks
     in the atlas only, so a jump to a gateway draws no line there; here a name
     that means more than one place is still no answer. */
  function spotNamed(scene, name) {
    if (!scene || !name) return null;
    const body = scene.bodies.find(b => same(b.name, name));
    if (body) return { ...at3d(body), exact: false, body: body.name };
    const known = [];
    for (const place of scene.places) if (same(place.name, name)) known.push({ ...at3d(place), exact: true });
    if (known.length) return known.length === 1 ? known[0] : null;
    const sites = [];
    for (const b of scene.bodies) for (const site of b.sites) if (same(site.name, name)) sites.push(site.rawId);
    return sites.length === 1 ? scene.spots.get(sites[0]) || null : null;
  }

  /* The system to show: the jump's, else the place's, else the logs'. Null
     when nothing has named one, which is said rather than guessed. */
  function systemOf(state, jump = null) {
    const name = bareSystem(jump?.system) || bareSystem(state?.where?.system) || bareSystem(state?.locationSystem);
    return Object.keys(SYSTEM_COLOURS).find(s => same(s, name)) || null;
  }

  /* Where the pilot is on this scene, and how surely.
     - at a place: its spot, or its planet when the starmap has no spot for it;
     - at a planet with nothing on it named: the planet, said as that;
     - in open space the stream names the system and nothing in it. The marker
       stands at the last place named and says LAST KNOWN PLACE: where the
       pilot was, never where the ship is, because nothing sends that.
     `told` is the last place the game itself named, kept by the page, since
     the log can be silent for a whole visit. `spot` is null when there is
     nowhere honest to put the marker, and `caption` still says why. */
  function here(state, atlas, scene, told = null) {
    const where = state?.where;
    if (!where || !scene) return null;
    if (!same(bareSystem(where.system) || scene.system, scene.system)) return null;
    const from = where.source === 'log' ? say('From the logs · {confidence} confidence', { confidence: String(where.confidence || 'low').toLowerCase() }) : null;
    const marked = (spot, label) => (spot ? { x: spot.x, y: spot.y, z: spot.z, label } : null);
    if (where.kind === 'space') {
      const name = told?.name || where.lastKnown || null;
      const spot = (told && scene.spots.get(told.rawId)) || spotNamed(scene, name);
      return { spot: marked(spot, say('LAST KNOWN PLACE')), last: true, title: say('Open space'),
        note: name ? say('Last known: {place}', { place: name }) : say('No place named since you left it') };
    }
    const place = toldPlace(state, atlas) || (where.source === 'log' && atlas.find(l => l.rawId === state.locationId)) || null;
    // The starmap can hold the exact spot under the name while the atlas knows
    // only the body, as it does for Port Tressler: the exact one wins.
    const spots = [place && scene.spots.get(place.rawId), spotNamed(scene, where.place)].filter(Boolean);
    let spot = spots.find(s => s.exact) || spots[0] || null;
    // A place the map does not know, on a body it does: the body, said as that.
    if (!spot) for (const name of [...(where.chain || [])].reverse()) {
      const body = scene.bodies.find(b => same(b.name, name));
      if (body) { spot = { ...at3d(body), exact: false, body: body.name }; break; }
    }
    const within = (where.within || []).filter(n => !same(bareSystem(n), scene.system));
    return {
      spot: marked(spot, spot?.exact ? say('YOU ARE HERE') : say('YOU · somewhere at {body}', { body: spot?.body })),
      last: false, title: where.place,
      note: [spot ? within[0] || null : say('Not on this map'), from].filter(Boolean).join(' · ') || null,
    };
  }

  /* The jump as map3d.js draws it, from the QUANTUM page's model. A start the
     game did not name is drawn from the last known place, as the Map page
     does, and `note` says so; a far end that is not on this map draws no
     line at all, because half a vector points at nothing. */
  function jumpLine(jump, scene, hereSpot) {
    if (!jump || !scene || !['aligning', 'travelling', 'arrived'].includes(jump.phase)) return { travel: null, note: null };
    const to = spotNamed(scene, jump.to);
    if (!to) return { travel: null, note: jump.to ? say('Not on this map, so no line is drawn to it') : say('No name was sent, so no line is drawn') };
    const named = spotNamed(scene, jump.from);
    const from = named || hereSpot;
    if (!from) return { travel: null, note: say('Where the jump began is not known, so no line is drawn') };
    if (Math.hypot(from.x - to.x, from.y - to.y, from.z - to.z) < 1) return { travel: null, note: null };
    return { travel: { from: at3d(from), to: at3d(to), share: jump.phase === 'aligning' ? 0 : jump.progress },
      note: named ? null : say('Drawn from the last known place') };
  }

  return { model, systemReach, nameAngle, toldPlace, spotNamed, systemOf, bareSystem, here, jumpLine, KIND_SHAPES, PLAIN_MARK, MAP_KIND_COLOURS, SYSTEM_COLOURS, BODY_TINTS };
})();
