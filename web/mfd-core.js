/* Shared by the placement editor, display and tests. Coordinates are monitor-local pixels. */
'use strict';
window.QwMfd = (() => {
  const clamp = (n, min, max) => Math.max(min, Math.min(max, n));

  /* The page's words when i18n.js is loaded, English otherwise. The tests load
     this file on its own, and a panel without a catalogue reads as it always
     did; the keys are the English, as on the dashboard. */
  const fill = (text, values) => String(text).replace(/\{(\w+)\}/g, (m, k) => (values && k in values ? values[k] : m));
  const say = (text, values) => (typeof tx === 'function' ? tx(text, values) : fill(text, values));
  const sayn = (count, one, other, values) => (typeof txn === 'function'
    ? txn(count, one, other, values) : fill(count === 1 ? one : other, { count, ...values }));

  /* Dimming and its timing are one decision, not two: how readable a frame
     nobody has touched should stay. A third of the pilot's own brightness
     still reads at a glance, which is the point — a panel bolted into a
     cockpit is looked at far more often than it is pressed, so blanking it
     would trade every glance for a press. */
  const DOZE = .3;

  /* Four steps rather than a slider. A button that nudges five percent cannot
     be pressed to a known place — you press it until it looks right, and next
     flight you do it again — whereas "the third one" is a setting a pilot can
     actually hold in their head. The setup page offers these same four, so a
     level picked by hand and a level pressed on the frame mean one thing. */
  const BRIGHTNESS = [.4, .6, .8, 1];
  const brightnessLevel = value => {
    const n = Number(value);
    if (!Number.isFinite(n)) return BRIGHTNESS.length;
    let best = 0;
    for (let i = 1; i < BRIGHTNESS.length; i++) {
      if (Math.abs(BRIGHTNESS[i] - n) < Math.abs(BRIGHTNESS[best] - n)) best = i;
    }
    return best + 1;
  };
  const brightnessAt = level => BRIGHTNESS[clamp(Math.round(level) || 1, 1, BRIGHTNESS.length) - 1];
  /* The one button wraps, because a button that stops has a dead press in it.
     The rocker stops at the ends, because a rocker held down rolling off the
     bottom into full brightness is the opposite of what the hand asked for. */
  const cycleBrightness = value => BRIGHTNESS[brightnessLevel(value) % BRIGHTNESS.length];
  const stepBrightness = (value, direction) => brightnessAt(brightnessLevel(value) + direction);
  const dozed = (sleepAfterMinutes, idleMs) =>
    sleepAfterMinutes > 0 && idleMs >= sleepAfterMinutes * 60000;
  const integer = (n, fallback) => Number.isFinite(Number(n)) ? Math.round(Number(n)) : fallback;

  /* Where the button captions sit along each edge, in pixels in from that
     edge, or null for the page's own default - 14% of the width for the
     top and bottom rows, 12% of the height for the side columns. The frame's
     opening is the window; its buttons are wherever the bezel puts them, and
     on a monitor smaller than the frame that is nearer the edge than the
     default. Without this the only way to line the first caption up with the
     first button was to drag the panel out past the opening, which put the
     display under the bezel. Capped at 45% so two rows can never cross. */
  const DEFAULT_INSET = { left: .14, right: .14, top: .12, bottom: .12 };
  function inset(panel) {
    const given = panel.inset || {};
    const axis = (key, size) => {
      const value = given[key];
      return value === null || value === undefined || value === '' || !Number.isFinite(Number(value))
        ? null : clamp(Math.round(Number(value)), 0, Math.floor(size * .45));
    };
    return { left: axis('left', panel.width), right: axis('right', panel.width),
      top: axis('top', panel.height), bottom: axis('bottom', panel.height) };
  }
  const defaultInset = (panel, key) => Math.round(DEFAULT_INSET[key] * (key === 'left' || key === 'right' ? panel.width : panel.height));

  function fit(panel, monitor) {
    if (!monitor) return { ...panel };
    const width = clamp(integer(panel.width, 480), Math.min(220, monitor.width), monitor.width);
    const height = clamp(integer(panel.height, 480), Math.min(220, monitor.height), monitor.height);
    const placed = { ...panel, width, height,
      x: clamp(integer(panel.x, 0), 0, monitor.width - width),
      y: clamp(integer(panel.y, 0), 0, monitor.height - height) };
    const edges = inset(placed);
    return Object.values(edges).some(v => v !== null) ? { ...placed, inset: edges } : { ...placed, inset: null };
  }
  function move(panel, x, y, monitors) {
    const monitor = monitors.find(m => x + panel.width / 2 >= m.x && y + panel.height / 2 >= m.y
      && x + panel.width / 2 < m.x + m.width && y + panel.height / 2 < m.y + m.height);
    if (!monitor) return panel;
    return fit({ ...panel, monitor: monitor.id, x: x - monitor.x, y: y - monitor.y }, monitor);
  }
  function extent(monitors) {
    const x = Math.min(...monitors.map(m => m.x)), y = Math.min(...monitors.map(m => m.y));
    return { x, y, width: Math.max(...monitors.map(m => m.x + m.width)) - x,
      height: Math.max(...monitors.map(m => m.y + m.height)) - y };
  }

  /* The Cougar's 20 optical buttons, then its four two-way rockers. Which
     rocker is which number cannot be had from a datasheet, so they are
     bindable and named by the setup tester rather than guessed at here. */
  const OSBS = 20, BUTTONS = 28;
  // Keep these indices stable for displays saved before menu navigation.
  const pageIds = ['nav', 'task', 'act', 'cargo', 'contract', 'status', 'feed', 'crew', 'money', 'list',
    'ship', 'here', 'ledger', 'mine', 'map', 'services', 'log', 'server', 'event', 'target', 'calls', 'charge', 'fly', 'power', 'shields', 'weapons', 'loadout', 'missiles', 'quantum'];
  const pages = ['NAV', 'TASK', 'ACT', 'CARGO', 'CONTRACT', 'STATUS', 'FEED', 'CREW', 'MONEY', 'LIST',
    'SHIP', 'HERE', 'LEDGER', 'MINE', 'MAP', 'SERVICES', 'LOG', 'SERVER', 'EVENT', 'TARGET', 'CALLS', 'CHARGE', 'FLIGHT', 'POWER', 'SHIELDS', 'WEAPONS', 'LOADOUT', 'MISSILES', 'QUANTUM'];

  /* One vocabulary for the display, the setup editor and the stored profile.
     Ids rather than page numbers in the file: a profile saved today still
     means what the pilot chose if the pages are ever reordered. */
  /* Icons are stroked paths on a 24-box, drawn here rather than pulled from a
     font: standalone mode makes no outbound request, and the two glyph sets
     Windows ships with are a lottery at 14 px. `currentColor` means a pressed
     button inverts its icon along with its caption for free. */
  const commands = [
    { id: 'nav', label: 'Page · Nav', caption: 'NAV', short: 'NAV',
      icon: 'M12 3v3M12 18v3M3 12h3M18 12h3M12 7.5a4.5 4.5 0 1 0 .1 0M12 12l3.5-3.5' },
    { id: 'task', label: 'Page · Task', caption: 'TASK', short: 'TASK',
      icon: 'M4 6.5h10M4 12h10M4 17.5h6M16.5 16l2 2 3.5-4' },
    { id: 'mission-map', label: 'Mission · show destination on radar', caption: 'MAP', short: 'MAP',
      icon: 'M2.5 5.8 9 3.4v14.8L2.5 20.6zM9 3.4l6 2.4v14.8l-6-2.4M15 5.8l6.5-2.4v14.8L15 20.6' },
    { id: 'mission-done', label: 'Mission · open checklist', caption: 'DONE', short: 'DONE',
      icon: 'M4 12.5l5.5 5.5L20 6' },
    { id: 'act', label: 'Page · Plan', caption: 'PLAN', short: 'PLAN',
      icon: 'M4 5h16v14H4zM8 12l3 3 5-6' },
    { id: 'cargo', label: 'Page · Cargo', caption: 'CARGO', short: 'CRGO',
      icon: 'M3 8l9-4 9 4v8l-9 4-9-4zM3 8l9 4 9-4M12 12v8' },
    { id: 'event', label: 'Page · Event progress', caption: 'EVENT', short: 'EVNT',
      icon: 'M12 3v18M5 7h14M5 12h14M5 17h14M8 5v4M16 10v4M10 15v4' },
    { id: 'target', label: 'Page · Target', caption: 'TARGET', short: 'TGT',
      icon: 'M12 2.5v5M12 16.5v5M2.5 12h5M16.5 12h5M12 6.5a5.5 5.5 0 1 0 .1 0M12 11.2v1.6' },
    { id: 'fly', label: 'Page · Flight systems', caption: 'FLIGHT', short: 'FLT',
      icon: 'M12 2.5c1 0 1.6 1.4 1.6 3v4.2l7.4 4.4v2l-7.4-2.2v4l2.4 1.8v1.8L12 20.4l-4 1.1v-1.8l2.4-1.8v-4L3 16.1v-2l7.4-4.4V5.5c0-1.6.6-3 1.6-3z' },
    { id: 'power', label: 'Page · Power', caption: 'POWER', short: 'PWR',
      icon: 'm13 2-8 12h6l-1 8 9-12h-7z' },
    { id: 'shields', label: 'Page · Shields', caption: 'SHIELDS', short: 'SHLD',
      icon: 'M12 2.5 20 6v6c0 5-8 9.5-8 9.5S4 17 4 12V6z' },
    { id: 'weapons', label: 'Page · Weapons', caption: 'WEAPONS', short: 'WPN',
      icon: 'M2.5 10.5h13l2-2h4v5h-4l-2-2h-7l-1.5 5h-2.5l1.5-5h-3.5zM15.5 13.5v3' },
    { id: 'loadout', label: 'Page · Loadout', caption: 'LOADOUT', short: 'LOAD',
      icon: 'M12 2.5c.9 0 1.4 1.2 1.4 2.6V9l6.6 4v1.8l-6.6-2v3.6l2.1 1.6V20L12 19l-3.5 1v-2l2.1-1.6v-3.6l-6.6 2V13l6.6-4V5.1c0-1.4.5-2.6 1.4-2.6zM5 9.5v3M19 9.5v3' },
    { id: 'missiles', label: 'Page · Missiles', caption: 'MSL', short: 'MSL',
      icon: 'M4 20 15.5 8.5M15.5 8.5l2-5 3 3-5 2zM6.5 17.5l-3-1M6.5 17.5l1 3M10 14l-2.5-.8M10 14l.8 2.5' },
    { id: 'quantum', label: 'Page · Quantum travel', caption: 'QUANTUM', short: 'QT',
      icon: 'M4 10a2 2 0 1 0 .1 0M18.5 7.5a4.5 4.5 0 1 0 .1 0M18.5 10.5a1.5 1.5 0 1 0 .1 0M7 12h6.5M10.5 9l3 3-3 3' },
    { id: 'status', label: 'Page · Status', caption: 'STATUS', short: 'STAT',
      icon: 'M12 3a9 9 0 1 0 .1 0M12 7.5v.5M12 11v6' },
    { id: 'feed', label: 'Page · Feed', caption: 'FEED', short: 'FEED',
      icon: 'M4 18a14 14 0 0 1 14 0M4 18h.01M5 13.5a9.5 9.5 0 0 1 13 0M5 9a15 15 0 0 1 15 0' },
    { id: 'crew', label: 'Page · Crew', caption: 'CREW', short: 'CREW',
      icon: 'M9 11a3.2 3.2 0 1 0 .1 0M3.5 20c0-3 2.5-5 5.5-5s5.5 2 5.5 5M16 5.4a3.2 3.2 0 0 1 0 6.2M17.5 15.4c2 .8 3 2.4 3 4.6' },
    { id: 'money', label: 'Page · Money', caption: 'MONEY', short: 'MNY',
      icon: 'M12 2.5v19M8 7h6.5a2.75 2.75 0 0 1 0 5.5h-5a2.75 2.75 0 0 0 0 5.5H16' },
    { id: 'ship', label: 'Page · Ship', caption: 'SHIP', short: 'SHIP',
      icon: 'M12 2.2c3 3 4.6 7 4.6 11l-4.6 4.2-4.6-4.2c0-4 1.6-8 4.6-11zM12 9.4a1.7 1.7 0 1 0 .1 0M7.6 15.2 5 19.6l4.2-1.2M16.4 15.2l2.6 4.4-4.2-1.2' },
    { id: 'here', label: 'Page · Here', caption: 'HERE', short: 'HERE',
      icon: 'M12 21.2s6.8-6.4 6.8-11.2a6.8 6.8 0 1 0-13.6 0c0 4.8 6.8 11.2 6.8 11.2zM12 7.6a2.4 2.4 0 1 0 .1 0' },
    { id: 'ledger', label: 'Page · Ledger', caption: 'LEDGER', short: 'LEDG',
      icon: 'M4 20.5V10M9.5 20.5V3.5M15 20.5v-7M20.5 20.5V6.5' },
    { id: 'mine', label: 'Page · Mine', caption: 'MINE', short: 'MINE',
      icon: 'M4 20.5 12 12.5M6.2 8.2c3-3 8.2-4.1 12.2-3-1 4-2.1 9.2-5.1 12.2M14.2 6.2l4 4' },
    { id: 'map', label: 'Page · Map', caption: 'MAP', short: 'MAP',
      icon: 'M2.5 5.8 9 3.4v14.8L2.5 20.6zM9 3.4l6 2.4v14.8l-6-2.4M15 5.8l6.5-2.4v14.8L15 20.6' },
    { id: 'services', label: 'Page · Nearest services', caption: 'SVC', short: 'SVC',
      icon: 'M14.6 6.2a4.2 4.2 0 0 0-5.7 5.2L3.6 16.7l2.9 2.9 5.3-5.3a4.2 4.2 0 0 0 5.2-5.7l-2.6 2.6-2.1-2.1z' },
    { id: 'map-prev', label: 'Radar · previous body', caption: 'PREV', short: 'PRV',
      icon: 'M15 4L7 12l8 8' },
    { id: 'map-next', label: 'Radar · next body', caption: 'NEXT', short: 'NXT',
      icon: 'M9 4l8 8-8 8' },
    { id: 'map-pois', label: 'Radar · open saved points', caption: 'POI', short: 'POI',
      icon: 'M12 21.2s6.8-6.4 6.8-11.2a6.8 6.8 0 1 0-13.6 0c0 4.8 6.8 11.2 6.8 11.2zM12 7.6a2.4 2.4 0 1 0 .1 0' },
    { id: 'map-here', label: 'Radar · lock current body', caption: 'HERE', short: 'HERE',
      icon: 'M12 3v3M12 18v3M3 12h3M18 12h3M12 7.5a4.5 4.5 0 1 0 .1 0' },
    { id: 'log', label: 'Page · Log', caption: 'LOG', short: 'LOG',
      icon: 'M6 3h8l4 4v14H6zM14 3v4h4M9 12h6M9 16h6M9 8h2' },
    { id: 'prev', label: 'Previous page', caption: 'PREV', short: 'PRV', icon: 'M15 4L7 12l8 8' },
    { id: 'next', label: 'Next page', caption: 'NEXT', short: 'NXT', icon: 'M9 4l8 8-8 8' },
    { id: 'home', label: 'Home menu', caption: 'HOME', short: 'HOME', icon: 'M3 11l9-7 9 7M6 9.5V20h12V9.5' },
    { id: 'back', label: 'Back · up one menu level', caption: 'BACK', short: 'BACK', icon: 'M10 5l-7 7 7 7M3 12h18' },
    { id: 'details', label: 'Show details / overview', caption: 'MORE', short: 'MORE', icon: 'M5 6h14M5 12h14M5 18h14' },
    { id: 'up', label: 'Up · select or scroll', caption: 'UP', short: 'UP', icon: 'M4 15l8-8 8 8' },
    { id: 'down', label: 'Down · select or scroll', caption: 'DOWN', short: 'DN', icon: 'M4 9l8 8 8-8' },
    { id: 'text-up', label: 'Text size larger', caption: 'TEXT +', short: 'A+',
      icon: 'M2 19L8 5l6 14M4.2 14.5h7.6M18 9v8M14 13h8' },
    { id: 'text-down', label: 'Text size smaller', caption: 'TEXT −', short: 'A-',
      icon: 'M2 19L8 5l6 14M4.2 14.5h7.6M14 13h8' },
    { id: 'bright', label: 'Screen brightness · 1 to 4', caption: 'BRT', short: 'BRT',
      icon: 'M12 8.5a3.5 3.5 0 1 0 .1 0M12 1.5v3M12 19.5v3M1.5 12h3M19.5 12h3M4.6 4.6l2 2M17.4 17.4l2 2M19.4 4.6l-2 2M6.6 17.4l-2 2' },
    { id: 'bright-up', label: 'Screen brighter · one level', caption: 'BRIGHT', short: 'BRT+',
      icon: 'M12 8.5a3.5 3.5 0 1 0 .1 0M12 1.5v3M12 19.5v3M1.5 12h3M19.5 12h3M4.6 4.6l2 2M17.4 17.4l2 2M19.4 4.6l-2 2M6.6 17.4l-2 2' },
    { id: 'bright-down', label: 'Screen dimmer · one level', caption: 'DIM', short: 'DIM',
      icon: 'M12 8.5a3.5 3.5 0 1 0 .1 0M12 2.5v2M12 19.5v2M2.5 12h2M19.5 12h2' },
    { id: 'confirm', label: 'Confirm the selected task', caption: 'DONE', short: 'DONE',
      icon: 'M4 12.5l5.5 5.5L20 6' },
    { id: 'plan-finish', label: 'Plan · finish the whole plan', caption: 'FINISH', short: 'FIN',
      icon: 'M6 21V3.5M6 4h12l-2.5 4 2.5 4H6' }
  ];

  /* The shipped profile, on the official clockwise numbering: top 1-5, right
     6-10, bottom 11-15 right to left, left 16-20 bottom to top. The rockers
     start unassigned - see the note above. */
  /* Menus are data, not a screen-specific set of if statements. Adding a new
     branch only adds a node here; the face, breadcrumb and Back all discover
     its parent and children from the same tree.

     Two levels, not three. The middle tier existed to split two screens apiece -
     Route held Navigation and System map, People held Crew on its own - so it
     cost a press on the way to everything and sorted nothing. Each category
     fits the five top buttons by itself: four screens at most, and the row has
     five. The tree still nests to any depth if a branch ever earns it. */
  /* Live leads (1.3.62): it is the menu used in the seat, and the other four
     are read between flights, so it takes the first button rather than the
     fifth. The four were trimmed the same day, by pages that showed the same
     thing twice or one thing on its own (Nicolas, 2026-12-18: "optimize menu
     structure specially anything pre live"): Contract folded into Mission,
     which already led with the same contract; Shopping into Checklist, now
     Plan, since both are plans made on the dashboard and both sat empty until
     one was; Fracture charge into Mining; Server into Session. Their ids stay
     in pageIds and lead to the page they joined (pageAlias). The Flight menu
     is Travel, so FLIGHT names one thing: Live's flight page. Its id stays
     'flight' for buttons saved to it. */
  const groups = [
    /* What is happening right now, each page needing a live source: the
       target panel is read off the screen, and landing comes from the game's
       telemetry (1.2.77). Called Combat until Landing joined it; the id stays,
       so a button saved to this menu still opens it. */
    /* WEAPONS (1.3.14) is the sixth, so it is on the menu's side column and
       on POWER's, which it grew out of; the top row holds five. */
    /* Live in two submenus and two pages (1.3.64). Eight pages on one row
       was "a mess of button" (Nicolas, 2026-12-18), so the ship's own
       systems and its stores each get a menu, and the two read in a fight -
       the target and the callouts - stay one press from Live. */
    /* Callouts left Live in 1.3.68 ("callout not needed", Nicolas,
       2026-12-19): every page a fight uses already shows each line on its
       callout strip as it is said. What goes is the page's list of the last
       eight, which he judged not worth a button. */
    { id: 'combat', title: 'Live', short: 'LIVE', icon: 'target', hint: 'Ship systems, stores and the target, as they happen',
      children: [
        { id: 'vessel', title: 'Ship systems', short: 'SHIP', icon: 'power', hint: 'Flight, power and shields',
          children: ['fly', 'power', 'shields'] },
        { id: 'stores', title: 'Stores', caption: 'STORES', short: 'STRS', icon: 'weapons', hint: 'Guns, where they sit, and the missiles',
          children: ['weapons', 'loadout', 'missiles'] },
        // QUANTUM (1.4.65): the jump from where it began to where it goes, timed.
        'target', 'quantum'] },
    // The map, since Live's crosshair beside it would make two of a kind.
    { id: 'flight', title: 'Travel', short: 'TRVL', icon: 'map', hint: 'Where you are, where to go, and what you fly',
      children: ['nav', 'map', 'services', 'ship', 'here'] },
    { id: 'operations', title: 'Operations', short: 'OPS', icon: 'task', hint: 'Mission, plan, event',
      children: ['task', 'act', 'event'] },
    { id: 'resources', title: 'Resources', short: 'RSRC', icon: 'cargo', hint: 'Cargo, money, mining',
      children: ['cargo', 'ledger', 'mine', 'money'] },
    { id: 'pilot', title: 'Pilot', short: 'PLT', icon: 'status', hint: 'Session and server, activity, crew and log',
      children: ['status', 'feed', 'crew', 'log'] },
  ];
  const titles = { home: 'Cockpit', nav: 'Navigation', task: 'Mission', act: 'Plan',
    cargo: 'Cargo & trade', contract: 'Contract', status: 'Session', feed: 'Activity', crew: 'Crew',
    money: 'Earnings', list: 'Shopping', ship: 'Ship', here: 'Local intel', ledger: 'Ledger', mine: 'Mining', map: 'System map', services: 'Nearest services', log: 'Log', event: 'Event progress',
    server: 'Server', target: 'Target', calls: 'Callouts', charge: 'Fracture charge', fly: 'Flight systems', power: 'Power', shields: 'Shields', weapons: 'Weapons', loadout: 'Loadout', missiles: 'Missiles', quantum: 'Quantum travel' };
  const menuNodes = {}, leafParents = {};
  function indexMenu(nodes, parentId = 'home') {
    for (const node of nodes) {
      const children = node.children.map(child => typeof child === 'string' ? child : child.id);
      menuNodes[node.id] = { ...node, children, parent: parentId };
      for (const child of node.children) {
        if (typeof child === 'string') leafParents[child] = node.id;
        else indexMenu([child], node.id);
      }
    }
  }
  indexMenu(groups);
  for (const node of Object.values(menuNodes)) commands.push({ id: node.id, label: 'Menu · ' + node.title,
    caption: node.caption || node.short, short: node.short, icon: commands.find(c => c.id === node.icon).icon });
  /* Named for what the pilot sees rather than for what the code does: these are
     the five top buttons, and what each one means is whatever the screen is
     offering in that position. "Context menu · option 3" described the
     mechanism to somebody who wanted the effect. */
  for (let slot = 1; slot <= 5; slot++) commands.push({ id: 'menu-' + slot,
    label: 'Menu position ' + slot + ' · follows the screen',
    caption: 'OPT ' + slot, short: 'M' + slot,
    icon: 'M4 6h16M4 12h16M4 18h16' });

  /* The left column follows the page as the top row does (1.2.80): an
     F/A-18 page puts its actions around the edge, and five were not enough
     for power - three systems up and down, max and reset. Top to bottom,
     which on the Cougar's numbering is 20 down to 16. */
  for (let slot = 1; slot <= 5; slot++) commands.push({ id: 'side-' + slot,
    label: 'Side position ' + slot + ' · follows the screen',
    caption: 'SIDE ' + slot, short: 'S' + slot,
    icon: 'M4 6h16M4 12h16M4 18h16' });
  /* The right column the same way (1.2.106), top to bottom 6 to 10, so the
     Live pages have both sides for their switches and the top row for the
     Live menu. Where a page has no action in that slot, the third is Done
     and the fifth More, which is what 8 and 10 were before. */
  for (let slot = 1; slot <= 5; slot++) commands.push({ id: 'right-' + slot,
    label: 'Right position ' + slot + ' · follows the screen' + (slot === 3 ? ' (Done elsewhere)' : slot === 5 ? ' (More elsewhere)' : ''),
    caption: 'RIGHT ' + slot, short: 'R' + slot,
    icon: 'M4 6h16M4 12h16M4 18h16' });

  /* Game actions a page can press (1.2.80), by the same actionmap/action id
     as the Controls page and the Stream Deck. Commands like any other, so
     setup can also put one on any button. The server resolves the key and
     presses it only while Star Citizen is the window in front. */
  /* Written by tools/sync-commands.mjs from commands.json: change them there. */
  const gameActions = [
    ['spaceship_power/v_engineering_assignment_shields_increase', 'Power · shields up one pip', 'SHLD +', 'SH+', 'M12 2.5 20 6v6c0 5-8 9.5-8 9.5S4 17 4 12V6zM18 9l2-2 2 2'],
    ['spaceship_power/v_engineering_assignment_shields_decrease', 'Power · shields down one pip', 'SHLD −', 'SH−', 'M12 2.5 20 6v6c0 5-8 9.5-8 9.5S4 17 4 12V6zM18 17l2 2 2-2'],
    ['spaceship_power/v_engineering_assignment_shields_max', 'Power · shields to max', 'SHLD MAX', 'SHMX', 'M12 2.5 20 6v6c0 5-8 9.5-8 9.5S4 17 4 12V6z'],
    ['spaceship_power/v_engineering_assignment_weapons_increase', 'Power · weapons up one pip', 'WPN +', 'WP+', 'M12 2.5v5M12 16.5v5M2.5 12h5M16.5 12h5M12 6.5a5.5 5.5 0 1 0 .1 0M18 9l2-2 2 2'],
    ['spaceship_power/v_engineering_assignment_weapons_decrease', 'Power · weapons down one pip', 'WPN −', 'WP−', 'M12 2.5v5M12 16.5v5M2.5 12h5M16.5 12h5M12 6.5a5.5 5.5 0 1 0 .1 0M18 17l2 2 2-2'],
    ['spaceship_power/v_engineering_assignment_weapons_max', 'Power · weapons to max', 'WPN MAX', 'WPMX', 'M12 2.5v5M12 16.5v5M2.5 12h5M16.5 12h5M12 6.5a5.5 5.5 0 1 0 .1 0'],
    ['spaceship_power/v_engineering_assignment_engine_increase', 'Power · engines up one pip', 'ENG +', 'EN+', 'M7 3h10v10l-3 3h-4l-3-3zM10 19l2 3 2-3M18 9l2-2 2 2'],
    ['spaceship_power/v_engineering_assignment_engine_decrease', 'Power · engines down one pip', 'ENG −', 'EN−', 'M7 3h10v10l-3 3h-4l-3-3zM10 19l2 3 2-3M18 17l2 2 2-2'],
    ['spaceship_power/v_engineering_assignment_engine_max', 'Power · engines to max', 'ENG MAX', 'ENMX', 'M7 3h10v10l-3 3h-4l-3-3zM10 19l2 3 2-3'],
    ['spaceship_power/v_engineering_assignment_reset', 'Power · balance the pips', 'RESET', 'RST', 'M4 12a8 8 0 1 0 2.4-5.7M4 4v4h4'],
    ['spaceship_power/v_power_toggle_shields', 'Power · shields on or off', 'SHLD', 'SHLD', 'M12 2.5 20 6v6c0 5-8 9.5-8 9.5S4 17 4 12V6z'],
    ['spaceship_power/v_power_toggle_thrusters', 'Power · engines on or off', 'ENG', 'ENG', 'M7 3h10v10l-3 3h-4l-3-3zM10 19l2 3 2-3'],
    ['spaceship_power/v_power_toggle_weapons', 'Power · weapons on or off', 'WPN', 'WPN', 'M12 2.5v5M12 16.5v5M2.5 12h5M16.5 12h5M12 6.5a5.5 5.5 0 1 0 .1 0'],
    ['spaceship_general/v_flightready', 'Ship · flight ready', 'FLT RDY', 'RDY', 'M12 3v8M6.3 6.3a8 8 0 1 0 11.4 0'],
    ['spaceship_movement/v_toggle_landing_system', 'Flight · landing gear up or down', 'GEAR', 'GEAR', 'M12 3v9M8 8l4 4 4-4M7 16.5a2.5 2.5 0 1 0 .1 0M17 16.5a2.5 2.5 0 1 0 .1 0'],
    ['spaceship_movement/v_vtol_toggle', 'Flight · VTOL on or off', 'VTOL', 'VTOL', 'M12 4v16M5 9l7-5 7 5M5 15l7 5 7-5'],
    ['lights_controller/v_lights', 'Flight · ship lights on or off', 'LIGHTS', 'LGT', 'M9 18h6M10 21h4M12 3a6 6 0 0 0-3.5 10.9c.6.5 1 1.2 1 2.1h5c0-.9.4-1.6 1-2.1A6 6 0 0 0 12 3z'],
    ['spaceship_movement/v_ifcs_vector_decoupling_toggle', 'Flight · decoupled mode on or off', 'DCPL', 'DCPL', 'M4 12h6M14 12h6M10 8l-4 4 4 4M14 8l4 4-4 4'],
    ['spaceship_movement/v_ifcs_toggle_gforce_safety', 'Flight · G-force safety on or off', 'G-SAFE', 'GSAF', 'M12 2.5 20 6v6c0 5-8 9.5-8 9.5S4 17 4 12V6zM14.5 9.5a3.5 3.5 0 1 0 0 5h-2'],
    ['spaceship_movement/v_ifcs_toggle_esp', 'Flight · ESP on or off', 'ESP', 'ESP', 'M12 6.5a5.5 5.5 0 1 0 .1 0M12 2.5v4M12 17.5v4M2.5 12h4M17.5 12h4'],
    ['spaceship_movement/v_ifcs_speed_limiter_toggle', 'Flight · speed limiter on or off', 'LIMIT', 'LIM', 'M4 17a8 8 0 1 1 16 0M12 17l4-6'],
    ['spaceship_movement/v_ifcs_proximity_assist_toggle', 'Flight · proximity assist on or off', 'PROX', 'PROX', 'M3 20h18M7 16a5 5 0 0 1 10 0M10 16a2 2 0 0 1 4 0'],
    ['spaceship_defensive/v_weapon_countermeasure_decoy_launch', 'Defence · launch decoys', 'DECOY', 'DCOY', 'M12 3v6M8 5l4 4 4-4M6 15a2 2 0 1 0 .1 0M12 18a2 2 0 1 0 .1 0M18 15a2 2 0 1 0 .1 0'],
    ['spaceship_defensive/v_weapon_countermeasure_noise_launch', 'Defence · deploy noise', 'NOISE', 'NOIS', 'M3 12h3l2-5 3 10 3-10 3 10 2-5h2'],
    ['spaceship_weapons/v_weapon_gimbals_state_toggle', 'Weapons · gimbals locked or free', 'GIMBAL', 'GMBL', 'M12 6.5a5.5 5.5 0 1 0 .1 0M12 2.5v4M12 17.5v4M2.5 12h4M17.5 12h4M12 11.2v1.6'],
    ['spaceship_weapons/v_weapon_preset_next', 'Weapons · next weapon group', 'GRP NEXT', 'GRP+', 'M4 7h10M4 12h10M4 17h10M17 9l3 3-3 3'],
    ['spaceship_weapons/v_weapon_preset_prev', 'Weapons · previous weapon group', 'GRP PREV', 'GRP-', 'M10 7h10M10 12h10M10 17h10M7 9l-3 3 3 3'],
    ['spaceship_weapons/v_weapon_staggered_fire_toggle', 'Weapons · staggered fire on or off', 'STAGGER', 'STGR', 'M4 8h5M7 12h5M10 16h5M15 8h5M17 12h3M19 16h1'],
    ['spaceship_defensive/v_shield_raise_level_forward', 'Shields · raise the front face', 'FRONT', 'FRNT', 'M12 4v16M6 10l6-6 6 6'],
    ['spaceship_defensive/v_shield_raise_level_back', 'Shields · raise the rear face', 'REAR', 'REAR', 'M12 4v16M6 14l6 6 6-6'],
    ['spaceship_defensive/v_shield_raise_level_left', 'Shields · raise the left face', 'LEFT', 'LEFT', 'M4 12h16M10 6l-6 6 6 6'],
    ['spaceship_defensive/v_shield_raise_level_right', 'Shields · raise the right face', 'RIGHT', 'RGHT', 'M4 12h16M14 6l6 6-6 6'],
    ['spaceship_defensive/v_shield_raise_level_up', 'Shields · raise the top face', 'TOP', 'TOP', 'M4 20h16M12 16V4M6 10l6-6 6 6'],
    ['spaceship_defensive/v_shield_raise_level_down', 'Shields · raise the bottom face', 'BOTTOM', 'BTM', 'M4 4h16M12 8v12M6 14l6 6 6-6'],
    ['seat_general/v_toggle_all_doors', 'Ship · open or close all doors', 'DOORS', 'DOOR', 'M4 22V3h16v19M9 22V7l11-4M13 14v3'],
    ['spaceship_quantum/v_toggle_qdrive_engagement', 'Quantum · quantum mode on or off', 'QT MODE', 'QT', 'M4 10a2 2 0 1 0 .1 0M18.5 7.5a4.5 4.5 0 1 0 .1 0M18.5 10.5a1.5 1.5 0 1 0 .1 0M7 12h6.5M10.5 9l3 3-3 3'],
    ['seat_general/v_toggle_all_doorlocks', 'Ship · lock or unlock all doors', 'LOCKS', 'LOCK', 'M4 10h16v12H4zM8 10V6a4 4 0 0 1 8 0v4'],
    ['seat_general/v_open_all_doors', 'Ship · open all doors', 'OPEN', 'OPEN', 'M4 22V3h16v19M9 22V7l11-4'],
    ['seat_general/v_close_all_doors', 'Ship · close all doors', 'CLOSE', 'CLSE', 'M4 22V3h16v19M8 12h8'],
    ['spaceship_docking/v_dock_toggle_view', 'Ship · docking camera', 'DOCK CAM', 'DCAM', 'M3 7h5l2-3h5l2 3h4v14H3zM12 9a4 4 0 1 0 .1 0'],
    ['spaceship_target_hailing/v_target_hail', 'Ship · hail the target', 'HAIL', 'HAIL', 'M4 9.5h3.5L12 5.5v13l-4.5-4H4zM15.5 9a4 4 0 0 1 0 6'],
    ['spaceship_movement/v_master_mode_cycle_long', 'Ship · cycle master mode (NAV / SCM)', 'MASTER', 'MSTR', 'M4 12a8 8 0 1 0 16 0M12 4v8'],
    ['spaceship_movement/v_toggle_jump_request', 'Ship · request a jump', 'JUMP', 'JUMP', 'M3 12h13M12 6l6 6-6 6M20 4v16'],
    ['seat_general/v_light_amplification_toggle', 'Ship · night vision', 'NIGHT VIS', 'NV', 'M2 12s4-7 10-7 10 7 10 7-4 7-10 7S2 12 2 12zM12 9a3 3 0 1 0 .1 0'],
    ['spaceship_movement/v_transform_deploy', 'Ship · expand configuration', 'EXPAND', 'EXPD', 'M4 12h16M8 8l-4 4 4 4M16 8l4 4-4 4'],
    ['spaceship_movement/v_transform_retract', 'Ship · retract configuration', 'RETRACT', 'RTRC', 'M4 12h16M8 8l4 4-4 4M16 8l-4 4 4 4'],
    ['seat_general/v_eject', 'Ship · eject (the game\'s hold applies)', 'EJECT', 'EJCT', 'M12 3l7 9H5zM5 17h14v3H5z'],
    ['spaceship_general/v_self_destruct', 'Ship · self destruct (the game\'s hold applies)', 'SELF DESTR', 'SD', 'M12 3.4 21 19.4H3zM12 9.6v4.2M12 16.4v.4'],
    ['spaceship_mining/v_mining_use_consumable1', 'Mining · module 1', 'MOD 1', 'M1', 'M4 20.5 12 12.5M6.2 8.2c3-3 8.2-4.1 12.2-3'],
    ['spaceship_mining/v_mining_use_consumable2', 'Mining · module 2', 'MOD 2', 'M2', 'M4 20.5 12 12.5M6.2 8.2c3-3 8.2-4.1 12.2-3'],
    ['spaceship_mining/v_mining_use_consumable3', 'Mining · module 3', 'MOD 3', 'M3', 'M4 20.5 12 12.5M6.2 8.2c3-3 8.2-4.1 12.2-3'],
    ['spaceship_power/v_power_set_shields_on', 'Power · shields on', 'SHLD ON', 'SHON', 'M12 2.5 20 6v6c0 5-8 9.5-8 9.5S4 17 4 12V6z'],
    ['spaceship_power/v_power_set_shields_off', 'Power · shields off', 'SHLD OFF', 'SHOF', 'M12 2.5 20 6v6c0 5-8 9.5-8 9.5S4 17 4 12V6zM5 5l14 14'],
    ['spaceship_power/v_power_set_weapons_on', 'Power · weapons on', 'WPN ON', 'WPON', 'M12 2.5v5M12 16.5v5M2.5 12h5M16.5 12h5'],
    ['spaceship_power/v_power_set_weapons_off', 'Power · weapons off', 'WPN OFF', 'WPOF', 'M12 2.5v5M12 16.5v5M2.5 12h5M16.5 12h5M5 5l14 14'],
    ['spaceship_power/v_power_set_thrusters_on', 'Power · engines on', 'ENG ON', 'ENON', 'M7 3h10v10l-3 3h-4l-3-3z'],
    ['spaceship_power/v_power_set_thrusters_off', 'Power · engines off', 'ENG OFF', 'ENOF', 'M7 3h10v10l-3 3h-4l-3-3zM5 5l14 14'],
    ['spaceship_defensive/v_shield_reset_level', 'Shields · balance the faces', 'BALANCE', 'BAL', 'M4 12a8 8 0 1 0 2.4-5.7M4 4v4h4'],
  ];
  // Actions the game has moved to another map, for a button saved before it did.
  const movedActions = {
    'game:spaceship_general/v_toggle_all_doors': 'game:seat_general/v_toggle_all_doors',
    'game:spaceship_general/v_toggle_all_doorlocks': 'game:seat_general/v_toggle_all_doorlocks',
    'game:spaceship_general/v_open_all_doors': 'game:seat_general/v_open_all_doors',
    'game:spaceship_general/v_close_all_doors': 'game:seat_general/v_close_all_doors',
  };
  /* end of tools/sync-commands.mjs */
  for (const [action, label, caption, short, icon] of gameActions)
    commands.push({ id: 'game:' + action, label, caption, short, icon, game: action });

  const sideDefaults = { 20: 'side-1', 19: 'side-2', 18: 'side-3', 17: 'side-4', 16: 'side-5' };
  const rightDefaults = { 6: 'right-1', 7: 'right-2', 8: 'right-3', 9: 'right-4', 10: 'right-5' };
  const defaults = { 1: 'menu-1', 2: 'menu-2', 3: 'menu-3', 4: 'menu-4', 5: 'menu-5',
    12: 'down', 13: 'home', 14: 'up', 15: 'back', ...rightDefaults, ...sideDefaults };
  const menuNode = id => menuNodes[id] || null;
  const parent = id => menuNodes[id]?.parent || leafParents[id] || 'home';
  const title = id => menuNodes[id]?.title || titles[id] || titles.home;
  const validScreen = id => id === 'home' || !!menuNodes[id] || pageIds.includes(id);
  function menuItems(screen) {
    /* Home is the five categories. Navigation rode the fifth slot while there
       were four, as the page a pilot wants most; Combat took it in 1.1.3, and
       Navigation is Flight's first page, a press further. */
    if (screen === 'home') return groups.map(g => g.id);
    return menuNodes[screen]?.children || menuNodes[parent(screen)]?.children || [];
  }
  /* The map is an instrument rather than a sibling-picker. Its five top
     buttons name the things the pilot can do to the radar now; Home still
     reaches every flight page through the normal Flight menu. */
  const g = action => 'game:' + action;
  /* The Live pages (1.2.83, laid out the standard way since 1.2.106): the
     top row is the Live menu, as on every other page, and the switches go
     down both sides. Every edge button is one switch of the ship, its legend
     boxed while the game says it is on, and a press flips it. Left is top to
     bottom 20 to 16, right 6 to 10. */
  const pageSides = {
    fly: [g('spaceship_movement/v_ifcs_toggle_gforce_safety'), g('spaceship_movement/v_ifcs_toggle_esp'), g('spaceship_movement/v_ifcs_speed_limiter_toggle'),
      g('spaceship_movement/v_ifcs_proximity_assist_toggle'), g('seat_general/v_light_amplification_toggle')],
    power: [g('spaceship_defensive/v_weapon_countermeasure_decoy_launch'), g('spaceship_defensive/v_weapon_countermeasure_noise_launch'),
      g('spaceship_weapons/v_weapon_gimbals_state_toggle'), 'weapons',
      // The ship's doors (1.3.20), boxed while open. The fourth button is
      // the way to WEAPONS, so LOCKS sits beside DOORS on that page instead.
      g('seat_general/v_toggle_all_doors')],
    // The same three as POWER, where a pilot already finds them, then the
    // doors and their locks (1.3.20), boxed while open / locked.
    weapons: [g('spaceship_defensive/v_weapon_countermeasure_decoy_launch'), g('spaceship_defensive/v_weapon_countermeasure_noise_launch'),
      g('spaceship_weapons/v_weapon_gimbals_state_toggle'), g('seat_general/v_toggle_all_doors'), g('seat_general/v_toggle_all_doorlocks')],
    // LOADOUT and MSL (1.3.60) are WEAPONS drawn on the ship, so they keep its buttons.
    missiles: [g('spaceship_defensive/v_weapon_countermeasure_decoy_launch'), g('spaceship_defensive/v_weapon_countermeasure_noise_launch'),
      g('spaceship_weapons/v_weapon_gimbals_state_toggle'), g('seat_general/v_toggle_all_doors'), g('seat_general/v_toggle_all_doorlocks')],
    loadout: [g('spaceship_defensive/v_weapon_countermeasure_decoy_launch'), g('spaceship_defensive/v_weapon_countermeasure_noise_launch'),
      g('spaceship_weapons/v_weapon_gimbals_state_toggle'), g('seat_general/v_toggle_all_doors'), g('seat_general/v_toggle_all_doorlocks')],
    // QUANTUM (1.4.65): quantum mode on and off, beside the jump it starts.
    quantum: [g('spaceship_quantum/v_toggle_qdrive_engagement'), null, null, null, null],
    // Each face on the side it raises, front over back: left and right sit level.
    shields: [g('spaceship_defensive/v_shield_raise_level_forward'), g('spaceship_defensive/v_shield_raise_level_left'),
      g('spaceship_defensive/v_shield_raise_level_back'), null, null],
  };
  const pageRights = {
    /* PLAN (1.4.67): FINISH under DONE ends the whole plan, as the
       dashboard's Finish does - "plan in the mfd dont allow us to close all
       plan" (Nicolas, 2026-12-29). DONE and DETAILS keep their slots. */
    act: [null, null, null, 'plan-finish', null],
    fly: [g('spaceship_movement/v_toggle_landing_system'), g('spaceship_movement/v_vtol_toggle'), g('lights_controller/v_lights'),
      g('spaceship_movement/v_ifcs_vector_decoupling_toggle'), null],
    power: [g('spaceship_power/v_power_toggle_thrusters'), g('spaceship_power/v_power_toggle_shields'), g('spaceship_power/v_power_toggle_weapons'),
      g('spaceship_general/v_flightready'), null],
    shields: [g('spaceship_defensive/v_shield_raise_level_up'), g('spaceship_defensive/v_shield_raise_level_right'),
      g('spaceship_defensive/v_shield_raise_level_down'), g('spaceship_defensive/v_shield_reset_level'), null],
    // The fifth steps WEAPONS, LOADOUT (the guns on the ship), MSL (the
    // missiles on it) and round again (1.3.60), as the jet's stores pages do.
    weapons: [g('spaceship_power/v_power_toggle_weapons'), g('spaceship_weapons/v_weapon_preset_next'), g('spaceship_weapons/v_weapon_preset_prev'),
      g('spaceship_weapons/v_weapon_staggered_fire_toggle'), 'loadout'],
    loadout: [g('spaceship_power/v_power_toggle_weapons'), g('spaceship_weapons/v_weapon_preset_next'), g('spaceship_weapons/v_weapon_preset_prev'),
      g('spaceship_weapons/v_weapon_staggered_fire_toggle'), 'missiles'],
    missiles: [g('spaceship_power/v_power_toggle_weapons'), g('spaceship_weapons/v_weapon_preset_next'), g('spaceship_weapons/v_weapon_preset_prev'),
      g('spaceship_weapons/v_weapon_staggered_fire_toggle'), 'weapons'],
  };
  /* The game actions the two pages press, for setup to find the ones with
     no key and offer them free ones in one go. */
  const pageGameActions = () => [...new Set(Object.values(pageRights).concat(Object.values(pageSides)).flat()
    .filter(c => typeof c === 'string' && c.startsWith('game:')).map(c => c.slice(5)))];
  /* Pages that were retired, to where a button or a frame saved on them now
     goes: Landing became FLIGHT, Shields and Ship systems folded into POWER. */
  /* Shields came back as a page of its own in 1.2.106, so it is no longer
     an alias for POWER. */
  /* body: BODY had a page of its own in 1.2.122-1.2.123; since 1.2.124 it is
     what FLIGHT shows out of the seat, so a frame left on it opens FLIGHT. */
  /* The four folded in 1.3.62 (see groups): a button, a deck key or a frame
     left on one opens the page it joined. */
  /* calls: Callouts, retired in 1.3.68; Target shows each line on its strip as it is said. */
  const pageAlias = { land: 'fly', systems: 'power', body: 'fly', contract: 'task', list: 'act', charge: 'mine', server: 'status', calls: 'target' };
  const retired = id => !!pageAlias[id];
  const commandAlias = { ...movedActions, contract: 'task', list: 'act', charge: 'mine', server: 'status', calls: 'target', 'mission-contract': 'task', 'mission-list': 'act' };
  const contextualItems = screen => screen === 'map'
    ? ['nav', 'map-prev', 'map-next', 'map-pois', 'map-here']
    : screen === 'task'
      // Contract is this page and Shopping is Plan since 1.3.62, so the row
      // keeps the two that go somewhere else.
      ? ['mission-map', 'mission-done', 'event', 'home']
      : menuItems(screen);
  /* A page with its own side actions uses them; anywhere else the side
     column carries the menu's sixth to tenth entries (1.2.81), so a category
     can hold ten screens with a button each, as an F/A-18 page would. */
  const contextualSide = screen => pageSides[screen] || menuItems(screen).slice(5, 10);
  const contextualRight = screen => pageRights[screen] || [];
  function previewPage(id) {
    if (pageIds.includes(id)) return id;
    const next = menuItems(id)[0];
    return next ? previewPage(next) : null;
  }
  function trail(id) {
    const path = [id];
    while (path[0] !== 'home') path.unshift(parent(path[0]));
    return path;
  }
  // The label and the press resolve through the same menu, including unused slots.
  function resolveCommand(id, screen) {
    if (pageAlias[id]) return pageAlias[id];
    if (/^side-[1-5]$/.test(id || '')) return contextualSide(screen)[Number(id.slice(-1)) - 1] || null;
    if (/^right-[1-5]$/.test(id || '')) {
      const slot = Number(id.slice(-1));
      return contextualRight(screen)[slot - 1] || (slot === 3 ? 'confirm' : slot === 5 ? 'details' : null);
    }
    if (!/^menu-[1-5]$/.test(id || '')) return id;
    return contextualItems(screen)[Number(id.slice(-1)) - 1] || null;
  }
  /* A frame that has never been used opens on something worth reading, not on
     the menu. Two frames both starting at Home showed the same list twice and
     wasted the second one - which is the whole reason there are two. */
  function restoreScreen(preferences, fallback = 'home') {
    if (pageAlias[preferences?.screen]) return pageAlias[preferences.screen];
    if (validScreen(preferences?.screen)) return preferences.screen;
    if (Number.isInteger(preferences?.page) && pageIds[preferences.page]) return pageAlias[pageIds[preferences.page]] || pageIds[preferences.page];
    return validScreen(fallback) ? fallback : 'home';
  }
  const longPages = ['act', 'feed', 'crew', 'list', 'ledger', 'mine', 'map', 'log', 'status', 'task'];
  /* Pages whose picture is the whole of what the rows list - a bar per
     place, a bar per list - so the overview is the picture alone. */
  const pictureOnly = ['mine'];
  function readingView(id, rows, details, pictured = false) {
    // The cargo qualifier must travel with both views, never disappear behind More.
    const qualifier = rows.filter(r => r[0] === 'NOT A MANIFEST');
    const body = rows.filter(r => r[0] !== 'NOT A MANIFEST');
    /* A page showing a picture keeps its headline under it and the rest
       behind More details: the picture is the overview. Only when one is
       drawn - a page with nothing to draw says why in its rows, as before. */
    if (pictured) {
      const head = pictureOnly.includes(id) ? 0 : 1;
      const rest = body.slice(head);
      return { rows: [...(details ? rest : body.slice(0, head)), ...qualifier], more: rest.length > 0 };
    }
    const limit = qualifier.length ? 2 : 3;
    const split = !longPages.includes(id) && body.length > limit;
    return { rows: [...(split ? (details ? body.slice(limit) : body.slice(0, limit)) : body), ...qualifier], more: split };
  }

  /* Which commands do nothing on the page in front of the pilot. Only three are
     ever in doubt: Up and Down have nothing to move on a page that already
     fits, and Done has nothing to confirm anywhere but Act. A page button never
     dims - a way out that disappears is worse than one that is redundant. */
  /* How many ledger entries a page holds. Three rather than the four it used
     to cap at, because an entry wraps to three lines on a real opening and the
     fourth was already off the bottom — which was the whole complaint: the list
     said there were more and gave you no way to reach them. */
  /* The same rule the dashboard's ledger table uses. Raw class names arrive
     underscored, and on a panel that is one unbreakable token: it cannot wrap,
     so it takes a whole line to itself and pushes the entry below it off. */
  const prettyItem = name => String(name || '').replace(/_/g, ' ');

  const LEDGER_PAGE = 3;

  /* A window onto a list longer than the frame, carrying the numbers needed to
     say where in it the pilot is. Paged rather than scrolled: a cockpit frame
     has no scrollbar and nothing to drag one with, UP and DOWN are the entire
     vocabulary, and "4-6 of 95" is a position that a scroll offset cannot
     state. */
  function pageOf(list, offset, size) {
    const all = Array.isArray(list) ? list : [];
    const span = Math.max(1, Math.round(size) || 1);
    const last = Math.max(0, (Math.ceil(all.length / span) - 1) * span);
    const start = clamp(integer(offset, 0), 0, last);
    return { items: all.slice(start, start + span), start, span, last,
      end: Math.min(start + span, all.length), total: all.length };
  }

  /* Null means "this screen is not paged, scroll it instead", so the panel has
     one place to ask rather than a list of screen names in the input handler. */
  function pageStep(pageId, view, direction) {
    if (pageId !== 'ledger') return null;
    const page = pageOf(view?.extra?.ledger, view?.offset, LEDGER_PAGE);
    // Clamped, not wrapped. Running off the end of a ledger back to today
    // would look exactly like nothing having happened.
    return clamp(page.start + direction * page.span, 0, page.last);
  }

  function pageLabel(pageId, view) {
    if (pageId !== 'ledger') return null;
    const page = pageOf(view?.extra?.ledger, view?.offset, LEDGER_PAGE);
    return page.total > page.span ? `${page.start + 1}-${page.end} of ${page.total}` : null;
  }

  function dormant(pageId, context) {
    const idle = [];
    const tasks = context?.tasks || 0;
    if (!(context?.scrollable || context?.paged || (pageId === 'act' && tasks > 1))) idle.push('up', 'down');
    if (!(pageId === 'act' && tasks > 0)) idle.push('confirm');
    if (!(pageId === 'act' && context?.plan)) idle.push('plan-finish');
    return idle;
  }

  /* A stored map is the whole answer, so a button the pilot cleared stays
     cleared. Only a missing or unreadable map falls back to the defaults -
     otherwise unassigning a button would quietly reassign it on the next
     reload, which is the one way a custom profile could not be trusted. */
  /* A cleared button is kept as null (1.2.80) rather than dropped, because
     dropped is also what every button looked like before the side column
     existed: a profile saved before 1.2.80 gets the side slots on 16-20, and
     one where the pilot cleared them keeps them clear. */
  function buttons(stored) {
    if (!stored || typeof stored !== 'object') return { ...defaults };
    const map = {};
    const has = n => Object.prototype.hasOwnProperty.call(stored, n) || Object.prototype.hasOwnProperty.call(stored, String(n));
    for (let n = 1; n <= BUTTONS; n++) {
      // A button saved on a page folded away (1.3.62) keeps working: it is
      // stored as the page it joined rather than dropped as unknown.
      const id = commandAlias[stored[n] ?? stored[String(n)]] || (stored[n] ?? stored[String(n)]);
      if (typeof id === 'string' && commands.some(c => c.id === id)) map[n] = id;
      else if (has(n) && (id === null || id === '')) map[n] = null;
      else if (!has(n) && (sideDefaults[n] || rightDefaults[n])) map[n] = sideDefaults[n] || rightDefaults[n];
    }
    /* A profile saved before the right column (1.2.106) has nothing on 6, 7
       or 9, and Done and More on 8 and 10, which were the defaults. Those two
       become the right slots, which are still Done and More on every page
       that has no switch there; a profile that ever had the column keeps
       whatever the pilot chose. */
    if (![6, 7, 9].some(has)) {
      if (map[8] === 'confirm') map[8] = 'right-3';
      if (map[10] === 'details') map[10] = 'right-5';
    }
    return map;
  }
  /* A 220 px opening leaves an edge button about six characters. The long
     caption is what to read on a full-size panel; the short one is what
     survives a small one, because clipping CNTRCT to "CNTRC" is worse than
     either of them. */
  /* One glyph per kind of reading, so a page scans as a HUD rather than as a
     list of sentences. Keyed off the label because the labels are a closed
     vocabulary written in this file - and anything unmapped gets the neutral
     mark rather than a blank, so a column of icons stays a column. */
  const glyphs = [
    [/LOCATION|PLACE|SEEN HERE|WAKE UP/, 'M12 21.2s6.8-6.4 6.8-11.2a6.8 6.8 0 1 0-13.6 0c0 4.8 6.8 11.2 6.8 11.2zM12 7.6a2.4 2.4 0 1 0 .1 0'],
    [/NEXT STOP|DESTINATION|PLAN UNAVAILABLE|FLIGHT PLAN|ROUTE/, 'M3 12h13M12 6l6 6-6 6'],
    [/SHIP|WHAT IT IS FOR/, 'M12 2.6c2.7 2.7 4.2 6.4 4.2 10l-4.2 3.8-4.2-3.8c0-3.6 1.5-7.3 4.2-10zM12 9.6a1.6 1.6 0 1 0 .1 0'],
    [/RATE|EARNED|GOAL|AUEC|BOUGHT|SOLD|PRICED/, 'M12 3v18M8.5 7.4h6a2.5 2.5 0 0 1 0 5h-4.6a2.5 2.5 0 0 0 0 5h6.1'],
    [/SERVICES/, 'M14.6 6.2a4.2 4.2 0 0 0-5.7 5.2L3.6 16.7l2.9 2.9 5.3-5.3a4.2 4.2 0 0 0 5.2-5.7l-2.6 2.6-2.1-2.1z'],
    [/TASK|STOP|CROSS OFF|CONFIRM|ON YOUR LIST/, 'M4.5 5.5h15v13h-15zM8.5 12l2.5 2.5 4.5-5'],
    [/CONTRACT|OBJECTIVES|ISSUER|TAKEN|ALSO OPEN/, 'M6.5 3h7l4 4v14h-11zM13.5 3v4h4M9.5 12h5M9.5 16h5'],
    [/SESSION|ELAPSED|TAKEN/, 'M12 3a9 9 0 1 0 .1 0M12 7.2V12l3.4 2'],
    [/PILOT|CREW|FLOOR|DISBANDED|NOBODY/, 'M12 11.4a3.4 3.4 0 1 0 .1 0M5 20.4c0-3.2 3.1-5.4 7-5.4s7 2.2 7 5.4'],
    [/CARGO|LOAD|COUNTER|MANIFEST|SCU/, 'M3.5 8 12 4.2 20.5 8v8L12 19.8 3.5 16zM3.5 8l8.5 3.8L20.5 8M12 11.8v8'],
    [/CONTRACT DONE|BOUGHT|SOLD|FEED|NOTHING YET/, 'M4 18a13 13 0 0 1 13 0M5 13.5a9 9 0 0 1 12 0M5.5 9.2a14 14 0 0 1 13.5 0'],
    [/SCREEN|NO SCREENSHOT/, 'M3.5 5h17v11h-17zM9 20h6M12 16v4'],
    [/DEATH|INCAPACIT|THIS SESSION/, 'M12 3.4 21 19.4H3zM12 9.6v4.2M12 16.4v.4'],
    [/MINE|ROCK|RANKED|NEARBY/, 'M4 20.5 12 12.5M6.2 8.2c3-3 8.2-4.1 12.2-3-1 4-2.1 9.2-5.1 12.2M14.2 6.2l4 4'],
    [/WARNINGS/, 'M12 3.4 21 19.4H3zM12 9.6v4.2M12 16.4v.4'],
    [/SHIELD|FACES/, 'M12 2.5 20 6v6c0 5-8 9.5-8 9.5S4 17 4 12V6z'],
    [/SYSTEMS|PIPS|POWER/, 'm13 2-8 12h6l-1 8 9-12h-7z'],
    [/LAST SENT/, 'M3 12h13M12 6l6 6-6 6'],
    [/RADAR ALTITUDE|VERTICAL SPEED|LANDING/, 'M12 3v11M8 10l4 4 4-4M4 20.5h16'],
    [/GEAR|LANDED|VTOL|PROXIMITY/, 'M12 3v9m-7-4 7 4 7-4M5 8v9m14-9v9M5 19.5h.01M19 19.5h.01M12 15.5h.01'],
    [/SPEED/, 'M4 17a8 8 0 1 1 16 0M12 17l4.5-5.5'],
  ];
  const rowIcon = label => (glyphs.find(([test]) => test.test(String(label || '')))
    || [, 'M6.5 12h11'])[1];

  const caption = (id, compact) => {
    const command = commands.find(c => c.id === id);
    return command ? (compact && command.short) || command.caption : null;
  };

  /* What a confirmation was armed against, rather than where the cursor was.
     The plan is re-read every five seconds, so an index that meant "load 32 SCU"
     when the pilot armed it can mean "refuel" by the time they press again. */
  const taskId = task => task
    ? [task.tripId, task.stopId, task.actionId || task.kind].join('/') : null;
  const sameTask = (a, b) => taskId(a) !== null && taskId(a) === taskId(b);
  const icon = id => commands.find(c => c.id === id)?.icon || null;

  /* The makers with a logo file in web/assets/manufacturers. A copy of app.js's
     MANUFACTURERS, because the panel cannot load fourteen thousand lines of
     dashboard to read sixteen names - and a copy is only safe because a test
     loads both files and fails when they disagree. Do not add a code here
     without adding the PNG. */
  const makers = {
    DRAK: 'Drake Interplanetary', ANVL: 'Anvil Aerospace', RSI: 'Roberts Space Industries',
    MISC: 'MISC', ORIG: 'Origin Jumpworks', AEGS: 'Aegis Dynamics',
    CRUS: 'Crusader Industries', CNOU: 'Consolidated Outland', TMBL: 'Tumbril',
    ESPR: 'Esperia', BANU: 'Banu', KRIG: 'Kruger Intergalactic',
    ARGO: 'ARGO Astronautics', AOPO: 'Aopoa', GATS: 'Gatac', MRAI: 'Mirai',
  };

  /* Which maker a ship name announces, by code and by name, longest match
     first - "Consolidated Outland" has to beat "Consolidated". The logs used to
     write the code ("DRAK Corsair") and the community dataset now resolves the
     real name ("Drake Corsair"), so both have to hit; matching the code alone
     is the bug that once left every maker whose code is not its name without a
     badge. `table` is the community code-to-name map when it is available, and
     may only teach new aliases for codes that already have a logo. */
  function makerOf(shipName, table) {
    if (!shipName) return null;
    const alias = new Map();
    const learn = (from, code) => { if (from) alias.set(String(from).toLowerCase(), code); };
    for (const [code, name] of Object.entries({ ...makers, ...(table || {}) })) {
      if (!(code in makers)) continue;
      learn(code, code); learn(name, code); learn(String(name).split(' ')[0], code);
    }
    const words = String(shipName).trim().split(/\s+/);
    for (let take = Math.min(3, words.length); take >= 1; take--) {
      const code = alias.get(words.slice(0, take).join(' ').toLowerCase());
      if (code) return { code, name: makers[code], model: words.slice(take).join(' ') || shipName };
    }
    return null;
  }

  function effect(id) {
    if (typeof id === 'string' && id.startsWith('game:')) return { game: id.slice(5) };
    const page = pageIds.indexOf(pageAlias[id] || id);
    if (page >= 0) return { page };
    if (menuNodes[id] || id === 'home' || id === 'back') return { menu: id };
    if (/^menu-[1-5]$/.test(id || '')) return { slot: Number(id.slice(-1)) };
    return ({ prev: { cycle: -1 }, next: { cycle: 1 }, details: { details: true },
      up: { scroll: -1 }, down: { scroll: 1 },
      'text-up': { text: 1 }, 'text-down': { text: -1 },
      'bright-up': { brightness: 1 }, 'bright-down': { brightness: -1 },
      bright: { cycleBright: true },
      'map-prev': { radar: -1 }, 'map-next': { radar: 1 },
      'map-pois': { pois: true }, 'map-here': { radarHere: true },
      'mission-map': { mission: 'map' }, 'mission-done': { mission: 'act' },
      'mission-contract': { mission: 'task' }, 'mission-list': { mission: 'act' },
      confirm: { confirm: true }, 'plan-finish': { finish: true } })[id] || null;
  }
  function action(button, stored) {
    if (!Number.isInteger(button) || button < 1 || button > BUTTONS) return null;
    return effect(buttons(stored)[button]);
  }

  /* What the pilot wrote on one instruction, in their own words and units.
     Shared so the Task summary and the Act list cannot drift apart. */
  function describe(item) {
    const amount = item?.quantity != null
      ? `${item.quantity}${item.unit ? ' ' + item.unit : ''}` : '';
    return [item?.kind && say(item.kind), amount, item?.text].filter(Boolean).join(' · ');
  }

  /* The outstanding work at the next stop, as a list a cursor can walk. A stop
     with no unfinished instruction becomes the single item, because crossing
     the stop off is then the only thing left to confirm there. */
  function tasks(briefing) {
    const stop = briefing?.stops?.[0];
    if (!stop) return [];
    const open = (stop.actions || []).filter(a => !a.done);
    if (open.length === 0)
      return [{ kind: 'stop', tripId: briefing.tripId, stopId: stop.id, place: stop.place,
        label: stop.note || say('Nothing written for this stop') }];
    return open.map(a => ({ kind: 'action', tripId: briefing.tripId, stopId: stop.id,
      actionId: a.id, place: stop.place, label: describe(a) }));
  }

  /* Everything the plan still says to put aboard. Quantities are added up only
     where the pilot wrote SCU on them; anything else is counted separately
     rather than folded into a total that would be measuring two things. */
  function plannedLoad(briefing) {
    let scu = 0, stops = 0, unmeasured = 0;
    for (const stop of briefing?.stops || []) {
      const open = (stop.actions || []).filter(a => !a.done && (a.kind === 'load' || a.kind === 'buy'));
      if (!open.length) continue;
      stops++;
      for (const a of open) {
        if (a.unit === 'SCU' && Number.isFinite(Number(a.quantity))) scu += Number(a.quantity);
        else unmeasured++;
      }
    }
    return { scu, stops, unmeasured };
  }

  /* A top-down plan of the system you are standing in, from the community
     starmap's own body coordinates - real geometry rather than an even ring.
     Coordinates come back normalised to the outermost body, so the renderer
     needs no idea how many gigametres it is drawing.

     It marks a body, never a point. The logs name the place you are at and the
     body it sits on; where you are on that body is not something Game.log ever
     says, and a dot placed on a surface would be an invention. The caption says
     so on the panel itself. */
  function mapView(atlas, state, briefing, requestedFocus = 0) {
    const s = state || {};
    if (!atlas) return { note: say('Loading the star map…') };
    const system = s.locationSystem || '';
    const positions = atlas.positions?.[system.toLowerCase()];
    if (!system) return { note: say('No system identified in the logs yet') };
    if (!positions || !Object.keys(positions).length)
      return { system, note: say('No body positions for {system}', { system }) };

    const bodyOf = id => id ? (atlas.nodes || []).find(n => n.rawId === id)?.body || null : null;
    const here = s.locationBody || null;

    /* The whole plan, in the order it will be flown, rather than only the next
       hop. A quantum destination goes in front of it: it is where the ship is
       actually pointed, and the plan resumes from wherever it puts you. */
    const planned = (briefing?.stops || []).map(stop => bodyOf(stop.placeId));
    const ahead = [];
    if (s.travelling) { const jump = bodyOf(s.travellingToId); if (jump) ahead.push(jump); }
    ahead.push(...planned);

    // Consecutive repeats are one place, not a leg of no length: two stops at
    // the same body is two jobs, one arrival.
    const route = [];
    for (const body of [here, ...ahead])
      if (body && positions[body] && route[route.length - 1] !== body) route.push(body);
    const elsewhere = ahead.filter(body => !body || !positions[body]).length;

    /* Straight-line, body centre to body centre. It is not a flight path and
       not a quantum route - the game plots those and never writes them down -
       so the caption says what the number is before the pilot trusts it. */
    const legs = [];
    for (let i = 1; i < route.length; i++) {
      const a = positions[route[i - 1]], b = positions[route[i]];
      const dx = a.x - b.x, dy = a.y - b.y;
      legs.push({ from: route[i - 1], to: route[i], gm: Math.sqrt(dx * dx + dy * dy) / 1e9 });
    }
    const gm = legs.reduce((total, leg) => total + leg.gm, 0);
    const next = route[1] || null, target = route[route.length - 1] || null;

    const entries = Object.entries(positions);
    const far = Math.max(...entries.map(([, p]) => Math.sqrt(p.x * p.x + p.y * p.y))) || 1;
    const focusNames = [...new Set([next, here, ...route, ...entries.map(([name]) => name)].filter(Boolean))];
    const focusIndex = clamp(integer(requestedFocus, 0), 0, Math.max(0, focusNames.length - 1));
    const focus = focusNames[focusIndex] || null;
    const bodies = entries.map(([name, p]) => {
      const radius = Math.sqrt(p.x * p.x + p.y * p.y) / far;
      return { name, x: p.x / far, y: p.y / far, radius,
        here: name === here, next: name === next,
        onRoute: route.indexOf(name) > 0, focused: name === focus };
    });

    // Moons sit within a rounding of their planet's orbit, so one ring each
    // would draw the same circle four times over a 150 px panel.
    const rings = [...new Set(bodies.map(b => Math.round(b.radius * 50) / 50))].filter(r => r > .04);
    const note = [system.toUpperCase(), focus ? say('radar lock · {body}', { body: focus }) : null,
      // "Not a fix" reads as a caveat about the position, which is not what is
      // being disclaimed: the position is as good as the logs get. It is the
      // line and its distance that are direct rather than flown.
      // In open space the marked body is the log's last, not where the ship is.
      here && s.where?.kind === 'space' ? say('last known {body}', { body: here }) : null,
      here ? say('direct line, not the route flown') : say('body not identified'),
      elsewhere ? sayn(elsewhere, '{count} stop outside this system', '{count} stops outside this system') : null]
      .filter(Boolean).join(' · ');
    return { system, here, next, target, bodies, rings, legs, gm, elsewhere, note,
      focus, focusIndex, focusNames };
  }

  const radarFocus = (view, index, direction) => {
    const count = view?.focusNames?.length || 0;
    if (!count) return 0;
    return (integer(index, 0) + integer(direction, 0) % count + count) % count;
  };
  const radarHere = view => Math.max(0, (view?.focusNames || []).indexOf(view?.here));

  /* The distance the plan adds up to, for the Nav rows. Named for what it
     measures: a straight line between body centres, which is the only thing
     the coordinates support. */
  function routeLine(map) {
    if (!map?.legs?.length) return null;
    const total = map.gm >= 100 ? map.gm.toFixed(0) : map.gm.toFixed(1);
    return map.legs.length === 1
      ? say('{distance} Gm to {body}', { distance: total, body: map.target })
      : say('{distance} Gm to {body} over {count} legs', { distance: total, body: map.target, count: map.legs.length });
  }

  /* The two frames have jobs before a pilot touches either one. They remain
     ordinary pages after that - saved screen choice always wins - but their
     identity should explain why one opened on a radar and the other on work. */
  /* Follow the action (1.1.17): one frame turns to Target in a fight and to
     Charge at a rock, then goes back. Pure, so the rules are tested rather than
     flown: what the live reading wants on the glass, and one step of the
     switch's memory - where it came from, when it went, when the reason left. */
  /* 1.2.28: Target no longer outstays the lock. It used to stay while
     "a hostile was locked in the last half minute" and then twenty seconds
     more - most of a minute of NOTHING LOCKED on the frame a pilot glances at
     - and a single press during the fight cancelled the trip back altogether.
     Now an empty Target goes back a few seconds after the lock does, on any
     frame that saw the lock: to the page the fight took it from, the page
     the pilot came from, or the frame's own default page. */
  /* 1.3.68: only a lock. A missile warning (1.1.17) and the stream's MISL
     and HIT lights (1.2.107) used to turn the frame to Target too, which then
     said NOTHING LOCKED in the middle of a fight - "we should only go to that
     page if we target something" (Nicolas, 2026-12-19). The warning is still
     said and still on the strip; the page waits for something to show. */
  const FOLLOW_HANDS_OFF = 5000, FOLLOW_RETURN = 20000, TARGET_GONE = 6000;
  const followWant = (live, now, telemetry = null) => {
    // Down (1.2.141): nothing on the ship pages helps a pilot who cannot fly;
    // the bleed-out is on the body's.
    if (downedWanted(telemetry)) return 'downed';
    if (live?.available && live.enabled) {
      if (live.status?.combat?.target) return 'target';
      if (live.status?.fracture?.active) return 'mine';
    }
    // Landing (1.2.77) needs no screen reading: the game's telemetry says it.
    if (landingWanted(telemetry)) return 'fly';
    // Out of the seat (1.2.122): the ship pages have nothing to say, the body does.
    return bodyWanted(telemetry) ? 'body' : null;
  };
  /* "If we are in telemetry on the Live, we should also switch to on foot
     stats" (Nicolas, 2026-12-04): on foot or in EVA, by the game's own
     locomotion state, never guessed from a missing ship. */
  const bodyWanted = t => ['ON_FOOT', 'EVA'].includes(telemetryValues(t)?.['actor.state.locomotion']);
  /* Down (1.2.141): the server holds the stream's ACTOR_DOWNED event until a
     spawn, a death or a seat says it is over (TelemetryDowned), because a
     page polling a few times a second would miss a one-frame event. Not yet
     seen in a real stream. */
  const downedWanted = t => !!telemetryValues(t) && !!t.downedAt;
  /* FLIGHT's button and title say BODY while it shows the pilot, and the
     ship's switches around it stand down: gear and VTOL mean nothing on foot. */
  const BODY_ICON = 'M12 3.2a2.6 2.6 0 1 0 .1 0M7 9.5h10l-1.6 6H13.4L14 21h-4l.6-5.5H8.6z';
  const flyIsBody = t => bodyWanted(t) || downedWanted(t);

  /* Landing from the game's telemetry (1.2.77). The surface instruments are
     only there near a planet, and away from one radar altitude is a number
     that is not a height (docs/telemetry.md). The first real 5.0 evening
     (2026-12-20, 31,799 frames in a ship) sent it in every frame: 12,943
     times float.MaxValue, 4,779 times about 5.946e10 m (59 million km, a
     distance to nothing the pilot could land on), and otherwise a height
     from 0.66 m to 22.6 km, with a single frame of 127 km. Nothing came
     between 127 km and 59 million km. So a radar altitude is a height only
     under RADAR_CEILING: 250 km, the top of the high tape's largest scale,
     so every height kept is one the tape can draw - ten times the highest
     steady reading, and five orders of magnitude under the smallest
     "no ground". The height above sea level is left as sent. */
  const LAND_BELOW = 300, GEAR_WARN_BELOW = 100, NO_READING = 3e38, RADAR_CEILING = 250e3;
  const telemetryValues = t => (t?.enabled && t.link === 'streaming' && t.values) || null;
  /* How long a frame is the game's state now: Freshness.Frame, held to it
     by a test. The server already drops an older frame's values; this is
     for a page whose last answer is itself getting old. One figure for every
     page since 1.4.74. PIPS_STALE below is longer because it ages a look at
     the screen, not a frame (Freshness.Screen). */
  const FRESH_MS = 2000;
  /* The values of a reading that is still the game's state, else null. */
  const liveValues = (t, receivedAt, now = Date.now()) => feedHealth('telemetry', t, receivedAt, now) === 'live' ? telemetryValues(t) : null;
  /* Where a reading starts to matter (1.4.74): ReadingLevels.cs under the same
     names, held to it by a test, so the glass, the deck and the voice turn at
     the same figure. Fractions of full are "below", the count is "at or
     below"; a watch level is amber under it and red under half of it. */
  const LEVELS = { hydrogenLow: .2, quantumFuelLow: .2, boostLow: .2, shieldWatch: .5, hullWatch: .5, healthWatch: .75, oxygenWatch: .5, foodWatch: .3, countermeasuresLow: 3 };
  /* The words round the server's place (NowWhere, 1.4.76), one copy for Now
     and the cockpit display. "On foot in Open space" is no sentence, and a
     planet with nothing named on it is where you are at, not in. */
  const footText = (where, place, eva) => where?.kind === 'space' ? (eva ? say('EVA in open space') : say('On foot in open space'))
    : where?.kind === 'body' ? say('On foot at {place}', { place }) : say('On foot in {place}', { place });
  const atText = (where, place) => (where?.kind === 'space' ? say('In open space') : say('At {place}', { place }));
  /* The log's last named place, where the game names none now: said as where
     the pilot was, and by whom. Null when there is a place to show. */
  const lastKnownText = where => (where?.lastKnown ? say('last known {place}, game log', { place: where.lastKnown }) : null);
  /* The server's one answer to closed, menu, loading or playing (1.4.74,
     GameStateNow). Closed only when it says so: a server with no Game.log to
     follow says nothing, and nothing is not closed. */
  const gameClosed = state => state?.gameState === 'closed';
  const gamePlaying = state => state?.gameState === 'playing';
  /* 'menu' or 'loading' when the game itself says so, else null. The log knows
     the menus too, but less surely, and the pages word that differently. */
  const gameOut = state => state?.game && ['menu', 'loading'].includes(state.gameState) ? state.gameState : null;
  /* An Arena Commander mode's name out of its record name, or null in the universe. */
  const arenaMode = state => /^EA_/.test(state?.game?.mode || '') && !gameClosed(state)
    ? state.game.mode.slice(3).replace(/_/g, ' ').replace(/([a-z])([A-Z0-9])/g, '$1 $2').trim() : null;
  /* Which live feed a menu legend depends on, and whether it is coming in:
     'on', 'off', or null for a page that reads the logs and has no feed to
     be on or off. A lamp on every legend that lit for any text at all was lit
     beside "No ship identified"; a lamp is only worth having where dark means
     something the pilot can fix in Settings. A menu has one only when every
     page in it is live (Live, not Resources for its one Fracture charge
     page), and is lit when any of them is. */
  const feedPages = { fly: 'telemetry', power: 'telemetry', shields: 'telemetry', weapons: 'telemetry', loadout: 'telemetry', missiles: 'telemetry', quantum: 'telemetry', target: 'screen', charge: 'screen' };
  function feedHealth(kind, reading, receivedAt, now) {
    if (!reading) return 'waiting';
    const elapsed = receivedAt == null ? 0 : Math.max(0, now - receivedAt);
    if (kind === 'screen') {
      if (!reading.available) return 'unavailable';
      if (!reading.enabled) return 'off';
      const frame = Date.parse(reading.status?.lastFrameAt);
      // Allow several whole-screen capture attempts before expiring a reading.
      if (elapsed >= 6000) return 'stale';
      if (reading.status?.state === 'waiting' || reading.status?.state === 'unavailable') return reading.status.state;
      if (Number.isFinite(frame) && now - frame >= 8000) return 'stale';
      return 'live';
    }
    if (!reading.enabled) return 'off';
    if (reading.link === 'stalled' || elapsed + (reading.ageMs ?? 0) > FRESH_MS) return 'stale';
    if (reading.link !== 'streaming' || reading.ageMs === null) return 'waiting';
    return 'live';
  }

  function liveFeed(id, { telemetry, live } = {}) {
    // A build without telemetry (1.2.112) has no switch to fix a dark lamp with.
    if (feedPages[id] === 'telemetry') return telemetry?.available === false ? null : telemetryValues(telemetry) ? 'on' : 'off';
    if (feedPages[id] === 'screen') return live?.available && live.enabled && (!live.health || live.health === 'live') ? 'on' : 'off';
    const states = (menuNodes[id]?.children || []).map(child => liveFeed(child, { telemetry, live })).filter(Boolean);
    const children = menuNodes[id]?.children || [];
    return !states.length || states.length < children.length ? null : states.includes('on') ? 'on' : 'off';
  }
  const landing = t => {
    const v = telemetryValues(t);
    if (!v || !v['vehicle.state.class_name']) return null;
    const radar = v['vehicle.state.flight.instruments.radar_altitude'];
    const altitude = v['vehicle.state.flight.instruments.altitude'];
    return {
      radar: typeof radar === 'number' && radar < RADAR_CEILING ? radar : null,
      // Height above sea level: drawn only when the radar has none and this
      // has one. The real stream sent it in 9,610 of 31,799 frames, from
      // 1.1 to 32 km, and left it out the rest of the time.
      altitude: typeof altitude === 'number' && altitude < NO_READING ? altitude : null,
      // proto3 leaves a zero out: a missing climb rate near the ground is level.
      climb: Number(v['vehicle.state.flight.instruments.vertical_speed_indicator']) || 0,
      speed: Number(v['vehicle.state.flight.instruments.speed']) || 0,
      landed: v['vehicle.state.flight.state.is_landed'] === true,
      gear: v['vehicle.state.flight.state.gear'] || null,
      vtol: v['vehicle.state.flight.state.vtol'] || null,
      prox: v['vehicle.state.annunciators.prox'] || null,
    };
  };
  /* Near the ground and coming down, or near it with the gear out and not
     climbing: the approach and a hover over the pad. Landing only (1.2.107):
     until then the gear still down just after lift-off counted too, and the
     frame turned to FLIGHT on every take-off, which the pilot did not want -
     a ship climbing away has nothing to land on. A ship sitting on a pad, or
     skimming at height with the gear up, is left alone as before. */
  const landingWanted = t => {
    const l = landing(t);
    if (!l || l.landed || l.radar === null || l.radar > LAND_BELOW) return false;
    if (l.climb > 0.5) return false;
    return l.climb < -0.5 || l.gear === 'DEPLOYED' || l.gear === 'DEPLOYING';
  };
  const lit = state => typeof state === 'string' && /^(MINOR|MAJOR)/.test(state);
  const inShip = t => telemetryValues(t)?.['vehicle.state.class_name'] ? telemetryValues(t) : null;

  /* FLIGHT is the page a pilot leaves up (1.4.16): "if one MFD is target,
     the other is your flight" (Nicolas, 2026-12-19). It shows one of three
     views, chosen here from the stream and held so a moment's change does
     not reshuffle the glass:
     - landing: the approach (landingWanted), the dial-and-tape picture, held
       LANDING_HOLD after the approach stops counting, since a hover over the
       pad crosses the climb threshold back and forth;
     - fight: "really fighting a target versus flying around" (Nicolas). Only
       evidence of an engagement counts - a lock read off the screen, the MISL
       or HIT lamp lit, the shield level falling SHIELD_DROP below its recent
       best while the generators are on, or the hull falling HULL_DROP below
       its own. Gunnery or missile mode alone is still flying around. Entered
       at once, left after FIGHT_QUIET without any of them: the Target card's
       twenty seconds (TARGET_POP_RETURN), so a lock lost in a turn is not the
       end of the fight;
     - cruise: everything else.
     A collision also takes hull, so a scrape counts as a fight; the stream
     does not say what did the damage. */
  const FIGHT_QUIET = 20000, LANDING_HOLD = 5000, SHIELD_DROP = 0.03, HULL_DROP = 0.005;
  const flightIdle = () => ({ view: 'cruise', why: null, fightAt: null, landingAt: null, ship: null, shieldBest: null, hullBest: null, lamps: {}, terrain: null });
  /* A reading's recent best: it follows a value up (a shield recharging) and
     marks a fall of at least `drop` below it, then starts again from there,
     so a slow drain over many frames is caught as surely as one big hit. */
  const fallFrom = (best, value, drop) => {
    if (value === null) return { best: null, fell: false };
    if (best !== null && best - value >= drop) return { best: value, fell: true };
    return { best: best === null ? value : Math.max(best, value), fell: false };
  };
  function flightStep(memory, { telemetry, locked = false, now = Date.now() } = {}) {
    const m = memory || flightIdle();
    const v = inShip(telemetry);
    const ship = v ? String(v['vehicle.state.class_name']) : m.ship;
    // Another ship starts afresh: its shields are not the last one's falling.
    const same = !!v && ship === m.ship;
    const level = v && v['vehicle.state.shields.level'] !== undefined ? Number(v['vehicle.state.shields.level']) : null;
    const health = v && v['vehicle.state.health'] !== undefined ? Number(v['vehicle.state.health']) : null;
    // Shields turned off fall to nothing without a shot fired.
    const shields = fallFrom(same ? m.shieldBest : null, v && v['vehicle.state.power.shield_generators'] === true && Number.isFinite(level) ? level : null, SHIELD_DROP);
    const hull = fallFrom(same ? m.hullBest : null, Number.isFinite(health) ? health : null, HULL_DROP);
    const why = locked ? 'lock'
      : v && lit(v['vehicle.state.annunciators.misl']) ? 'missile'
      : v && lit(v['vehicle.state.annunciators.hit']) ? 'hit'
      : shields.fell ? 'shields' : hull.fell ? 'hull' : null;
    const fightAt = why ? now : v && !same ? null : m.fightAt;
    const fight = fightAt !== null && now - fightAt < FIGHT_QUIET;
    const landingAt = landingWanted(telemetry) ? now : m.landingAt;
    const landingNow = landingAt !== null && now - landingAt < LANDING_HOLD;
    return { view: landingNow ? 'landing' : fight ? 'fight' : 'cruise', why: why || (fight ? m.why : null),
      fightAt, landingAt, ship, shieldBest: v ? shields.best : m.shieldBest, hullBest: v ? hull.best : m.hullBest,
      // When each lamp took its state (1.4.25), for flightAlerts' steady cautions.
      lamps: v ? lampStep(same ? m.lamps : null, v, now) : m.lamps || {},
      // Sinking too fast to stop before the ground (1.4.42), for flightAlerts' PULL UP.
      terrain: v ? terrainStep(same ? m.terrain : null, v, now) : null };
  }

  /* The warning lamps FLIGHT pops at its foot (1.4.16): only the lit ones,
     "not all there at the same time" (Nicolas). Named in words, warning
     before caution, flashing before steady, then by what threatens the ship
     soonest. A lamp the stream did not send is neither lit nor off: proto3
     leaves UNSPECIFIED out, so it is counted as not sent. */
  const LAMP_WORDS = { misl: 'MISSILE', hit: 'HIT', prox: 'PROXIMITY', shld: 'SHIELDS', thr: 'THRUSTERS', pwr: 'POWER', cool: 'COOLING', qdrv: 'QUANTUM', wpn: 'WEAPONS', radr: 'RADAR' };
  const LAMP_URGENCY = ['misl', 'hit', 'prox', 'shld', 'thr', 'pwr', 'cool', 'qdrv', 'wpn', 'radr'];
  /* The same lamps in a sentence's words, for the Now page and the logbook. */
  const LAMP_PLAIN = { misl: 'Missile', hit: 'Hit', prox: 'Proximity', shld: 'Shields', thr: 'Thrusters', pwr: 'Power', cool: 'Cooling', qdrv: 'Quantum', wpn: 'Weapons', radr: 'Radar' };
  /* Steady cautions (1.4.25). On the first real 5.0 evening (2026-12-19) at
     least one lamp was lit in 89% of the 31,799 in-ship frames, and FLIGHT's
     band, the cockpit display and the Now page all showed it lit: weapons
     MINOR_ON stood in 6 runs, median 151 s and longest 549 s, shields
     MINOR_ON in 8, median 96 s. A lamp that has stood that long is the
     ship's state, not news. So a steady caution pops when it lights, as
     before, and once it has stood CAUTION_NEWS it leaves the boxes and is
     said in one quiet line instead. Said quietly rather than dropped: the
     stream does not say why weapons stood for nine minutes, and a pilot who
     looks should still find it. A warning (MAJOR) and anything flashing
     always pop - thrusters' and proximity's MAJOR runs were seconds long
     (median 6.5 s and 3.3 s) - and a lamp that changes state is news again.
     Kept in flightStep's memory, which every page already steps, so the
     band, the chips and the Now page share one clock and one rule. */
  const CAUTION_NEWS = 10000;
  /* A warning stays up for WARNING_HOLD after the game last showed it
     (1.4.28). On 2026-12-19 proximity lit MAJOR 41 times, a median 0.8 s
     each, 24 of them under a second, and 20 of the 40 relit within 2 s of
     going out: every relight popped a fresh warning, the same flicker the
     Target page had before 1.4.24. Held, a flapping lamp reads as one
     warning that lasts as long as the flapping does. It holds when the lamp
     drops to a caution too - shields went MAJOR, MINOR and out inside a
     tenth of a second during the missile at 05:31:34 UTC - so a warning
     never steps down and back up. Two seconds is the relight gap that
     caught half the flaps; a real warning that ends shows 2 s late, which
     on a missile is the side to err on. */
  const WARNING_HOLD = 2000;
  const lampStep = (before, v, now) => {
    const out = {};
    for (const k of LAMP_URGENCY) {
      const s = v['vehicle.state.annunciators.' + k];
      if (typeof s !== 'string') continue;
      const since = before?.[k]?.state === s ? before[k].since : now;
      const was = before?.[k]?.warning;
      const warning = /^MAJOR/.test(s) ? { state: s, at: now } : was && now - was.at < WARNING_HOLD ? was : null;
      const held = warning && warning.state !== s ? warning.state : null;
      out[k] = { state: s, since, standing: !held && s === 'MINOR_ON' && now - since >= CAUTION_NEWS, warning, held };
    }
    return out;
  };
  /* PULL UP on the glass (1.4.42), the picture of the callout the voice has
     said since 1.4.30, by the same rule (TelemetryWatch.TerrainCloses, where
     the figures behind it are written down): sinking at TERRAIN_SINK m/s or
     more and needing over TERRAIN_G to stop before the ground. Held
     TERRAIN_HOLD before it shows, because the radar altitude read 21.7 m for
     one 50 ms frame on leaving quantum on 2026-12-19, and kept up
     WARNING_HOLD after the last frame inside like any other warning. It is
     not a lamp: the game sends none for this, so it needs flightStep's
     memory and is never shown without it.

     Held means the height was seen to fall (1.4.52), not that the page kept
     looking: a page steps the same reading more than once (its poll, then its
     one-second tick), and a stalled stream hands every poll the same frame,
     so counted in looks that one 21.7 m frame showed PULL UP for two seconds.
     The hold runs from the first reading inside to a later one that is lower,
     by at least half of what TERRAIN_SINK covers in that time, which also
     keeps a ship sinking down a slope at a steady height quiet; a reading
     higher than the last starts it again. TelemetryWatch holds the same way. */
  const TERRAIN_SINK = 30, TERRAIN_G = 0.75, TERRAIN_HOLD = 300;
  const terrainCloses = v => {
    const radar = Number(v['vehicle.state.flight.instruments.radar_altitude']);
    const sink = Number(v['vehicle.state.flight.instruments.vertical_speed_indicator']);
    return v['vehicle.state.flight.state.is_landed'] !== true && radar > 0 && radar < RADAR_CEILING
      && sink <= -TERRAIN_SINK && sink * sink / (2 * radar) >= TERRAIN_G * 9.81;
  };
  const terrainStep = (before, v, now) => {
    let from = null, proven = false;
    if (terrainCloses(v)) {
      const radar = Number(v['vehicle.state.flight.instruments.radar_altitude']), was = before?.from;
      if (!was || radar > was.last) from = { since: now, first: radar, last: radar };
      else if (radar === was.last) { from = was; proven = before.proven === true; }
      else {
        const held = now - was.since;
        from = { since: was.since, first: was.first, last: radar };
        proven = before.proven === true || (held >= TERRAIN_HOLD && was.first - radar >= TERRAIN_SINK / 2 * held / 1000);
      }
    }
    const shownAt = proven ? now : before?.shownAt ?? null;
    return { from, proven, shownAt, on: shownAt !== null && now - shownAt < WARNING_HOLD };
  };
  /* `flight` is flightStep's memory; without it nothing is standing and every
     lit lamp pops, as before 1.4.25. */
  function flightAlerts(v, flight = null) {
    const reading = k => v['vehicle.state.annunciators.' + k];
    const sent = LAMP_URGENCY.filter(k => typeof reading(k) === 'string' && reading(k) !== 'UNSPECIFIED').length;
    // The memory speaks only for the frame it was stepped on.
    const known = k => flight?.lamps?.[k] && flight.lamps[k].state === reading(k) ? flight.lamps[k] : null;
    const state = k => known(k)?.held || reading(k);
    const stands = k => known(k)?.standing === true;
    const all = LAMP_URGENCY.map((k, order) => ({ k, s: state(k), order })).filter(x => lit(x.s));
    const on = all.filter(x => !stands(x.k))
      .map(x => ({ id: x.k, name: say(LAMP_WORDS[x.k]), level: /^MAJOR/.test(x.s) ? 'warning' : 'caution', flash: /_FLASHING$/.test(x.s), order: x.order }))
      .sort((a, b) => (a.level === b.level ? 0 : a.level === 'warning' ? -1 : 1) || Number(b.flash) - Number(a.flash) || a.order - b.order)
      .map(({ order, ...rest }) => rest);
    const standing = all.filter(x => stands(x.k)).map(x => ({ id: x.k, name: say(LAMP_WORDS[x.k]), word: LAMP_PLAIN[x.k] }));
    // First: nothing a lamp says is more urgent than the ground.
    if (flight?.terrain?.on) on.unshift({ id: 'terrain', name: say('PULL UP'), level: 'warning', flash: true });
    return { sent, lit: on, standing };
  }

  /* The ship in motion (1.4.14, shared 1.4.17): decoration that only says
     what a reading already says. Bands rather than a continuous pace, since
     a pace that changed every frame would make the streaks stutter: the
     speed's place on the speed gauge's own scale in fifths, the climb as
     none, slow or fast either way, boost only while moving. Moved here from
     the Now page so the Now panel and the cockpit display cannot disagree;
     `input` is { speed, ratio, climb, boost, heading }, `look` 'still' stops
     everything but the heading, which is a reading. */
  function motion(input, look = '') {
    if (!input) return null;
    const heading = input.heading ?? null;
    if (look === 'still') return { band: 0, climb: 0, boost: false, heading, still: true };
    const band = input.speed < 1 ? 0 : Math.max(1, Math.min(5, Math.ceil(input.ratio * 5)));
    const rate = Math.abs(input.climb ?? 0);
    const climb = rate < .5 ? 0 : Math.sign(input.climb) * (rate >= 20 ? 2 : 1);
    return { band, climb, boost: band > 0 && !!input.boost, heading, still: false };
  }

  /* How an edge button's switch stands (1.2.83): "on", "off" or "moving",
     read by the server from the same frame the deck's lamps use, or null
     when the game has not said - no ship, no telemetry, a value not sent.
     Null draws the legend plain, exactly as without telemetry. */
  function switchState(command, t) {
    if (typeof command !== 'string' || !command.startsWith('game:') || !inShip(t)) return null;
    return t.lit?.[command.slice(5)] || null;
  }
  /* A count a button carries on its legend: decoys and noise left. */
  function switchFigure(command, t) {
    if (typeof command !== 'string' || !command.startsWith('game:') || !inShip(t)) return null;
    const f = t.figures?.[command.slice(5)];
    return f?.text ? { text: f.text, warn: !!f.warn } : null;
  }

  /* The centre of FLIGHT and POWER (1.2.83): big figures, a caution panel,
     gauges - only what the game sends, nothing to read twice. Without a
     ship the centre is one line saying why, and the buttons still press. */
  const lampState = state => /^MAJOR/.test(state || '') ? 'major' : /^MINOR/.test(state || '') ? 'minor'
    : state === 'NOMINAL' ? 'nominal' : 'off';
  /* The speed dial's full scale: the first round figure the speed sits
     comfortably under, so a hover reads on a 50 m/s dial and a NAV-mode
     cruise on a 1500 one rather than both on one useless scale. */
  const SPEED_SCALES = [50, 100, 250, 500, 1000, 1500, 2500];
  const speedScale = speed => SPEED_SCALES.find(s => Math.abs(Number(speed) || 0) <= s * .92) || SPEED_SCALES[SPEED_SCALES.length - 1];
  /* Radar altitude on the tape: logarithmic from 0 to 1000 m, so the last
     30 m of a landing get as much room as the 300 m above them. */
  const ALT_TOP = 1000;
  const altitudeAt = metres => Math.log10(1 + Math.max(0, Math.min(ALT_TOP, metres))) / Math.log10(1 + ALT_TOP);
  /* Above the tape (1.2.106) it turns into a height in kilometres on a
     linear scale, picked the way the speed dial's is: 18 km reads on a 25 km
     tape, a descent from orbit on a 100 km one. The landing tape only means
     something near the ground; up there the question is how high. */
  const HIGH_SCALES = [5, 10, 25, 50, 100, 250];
  const highScale = metres => HIGH_SCALES.find(km => metres / 1000 <= km * .92) || HIGH_SCALES[HIGH_SCALES.length - 1];
  /* A height as a figure and the unit it is in, never more than five
     characters whatever arrives: the figure "59462263.0 km" that filled the
     MFD on the first real 5.0 evening came from a formatter that only knew
     metres and kilometres. A height above sea level is not capped (the game
     has only ever sent 1.1 to 32 km), so the larger units are there for it. */
  const heightParts = metres => {
    const m = Number(metres);
    if (!Number.isFinite(m)) return ['—', ''];
    const a = Math.abs(m), sign = m < 0 ? '−' : '';
    if (a < 999.5) return [String(Math.round(m)), 'm'];
    if (a < 9999.5) return [sign + (a / 1e3).toFixed(2), 'km'];
    if (a < 999950) return [sign + (a / 1e3).toFixed(1), 'km'];
    if (a < 999950e3) return [sign + (a / 1e6).toFixed(1), 'Mm'];
    if (a < 999950e6) return [sign + (a / 1e9).toFixed(1), 'Gm'];
    return [sign + '>999', 'Gm'];
  };
  const heightText = metres => heightParts(metres)[0];
  const heightUnit = metres => heightParts(metres)[1];
  const GUN_RANK = { off: 0, powered: 1, ready: 2 };
  const LAMPS = ['pwr', 'wpn', 'thr', 'shld', 'cool', 'qdrv', 'radr', 'prox', 'hit', 'misl'];
  // Systems with no button of their own: an off one is news worth a line.
  const QUIET_SYSTEMS = [['powerplants', 'Power plant'], ['coolers', 'Coolers'], ['life_support', 'Life support'], ['sensors', 'Sensors']];
  /* The shield faces as this page raised them (1.2.106). The game sends no
     face levels, so this is the record of what was pressed since the last
     Balance: each raise counts one step on its face, up to three, which is as
     far as the picture can show a difference. It is never a reading, and the
     page says so in its caption. */
  const SHIELD_RAISE = 'spaceship_defensive/v_shield_raise_level_';
  const SHIELD_FACE = { forward: 'front', back: 'back', left: 'left', right: 'right', up: 'top', down: 'bottom' };
  const shieldFaces = () => ({ front: 0, back: 0, left: 0, right: 0, top: 0, bottom: 0, last: null });
  // The stream's faces by count, in the order the protos give (1.4.15).
  const SHIELD_ORDER = { 1: ['all'], 2: ['front', 'back'], 4: ['front', 'back', 'left', 'right'] };
  function shieldStep(memory, action) {
    if (action === 'spaceship_defensive/v_shield_reset_level') return shieldFaces();
    const face = typeof action === 'string' && action.startsWith(SHIELD_RAISE) ? SHIELD_FACE[action.slice(SHIELD_RAISE.length)] : null;
    if (!face) return memory || shieldFaces();
    const next = { ...(memory || shieldFaces()) };
    next[face] = Math.min(3, next[face] + 1);
    next.last = face;
    return next;
  }
  /* A gun as the telemetry names it, GATS_BallisticGatling_S3_967422019700:
     its class with this ship's instance number on the end. The number goes,
     six digits at least so a class ending _01 keeps its own. */
  const weaponClass = raw => String(raw || '').replace(/_\d{6,}$/, '');
  /* Until the game's own name arrives from the server, or where it has none:
     the class read as words, maker code and size off - "Ballistic Gatling". */
  const weaponLabel = cls => {
    const parts = cls.split('_').filter(p => !/^S\d+$/i.test(p));
    if (parts.length > 1 && /^[A-Z]{3,5}$/.test(parts[0])) parts.shift();
    return parts.join(' ').replace(/([a-z])([A-Z])/g, '$1 $2').toUpperCase();
  };
  const weaponSize = cls => { const m = /_S(\d+)(?:_|$)/i.exec(cls); return m ? Number(m[1]) : null; };
  /* WEAPONS (1.3.14): every gun the stream lists, which of them are powered
     and ready, which the current weapon group fires, and the settings the
     game reports beside them. proto3 leaves a false out, so a gun whose
     flag is missing is a gun whose flag is off. */
  function weaponsModel(v, names) {
    const has = k => v[k] !== undefined;
    const guns = [];
    for (let i = 0; has(`weapons.weapons[${i}].name`); i++) {
      const raw = String(v[`weapons.weapons[${i}].name`]);
      const cls = weaponClass(raw);
      const known = names?.[raw] || null;
      const ready = v[`weapons.weapons[${i}].ready_to_fire`] === true;
      const powered = ready || v[`weapons.weapons[${i}].is_powered`] === true;
      guns.push({ raw, cls, name: known?.name ? String(known.name).toUpperCase() : weaponLabel(cls),
        size: Number.isFinite(known?.size) && known.size > 0 ? known.size : weaponSize(cls),
        state: ready ? 'ready' : powered ? 'held' : 'off', group: v[`weapons.weapons[${i}].contained_in_preset`] === true });
    }
    const counts = [];
    for (let i = 0; has(`weapons.countermeasures[${i}].type`); i++) {
      const amount = Number(v[`weapons.countermeasures[${i}].amount`]) || 0;
      counts.push({ label: say(String(v[`weapons.countermeasures[${i}].type`])), value: String(amount), warn: amount <= LEVELS.countermeasuresLow });
    }
    const preset = typeof v['weapons.preset_name'] === 'string' && v['weapons.preset_name'].trim() ? v['weapons.preset_name'].trim() : null;
    return {
      kind: 'weapons',
      powered: v['vehicle.state.power.weapons'] === true,
      guns, ready: guns.filter(gun => gun.state === 'ready').length,
      group: preset,
      gimbalsLocked: v['weapons.settings.gimbals_locked'] === true,
      stagger: v['weapons.settings.staggered_fire'] === true,
      counts,
    };
  }
  /* LOADOUT (1.3.60): the telemetry's guns put where the ship model has
     them. The stream names each gun but not the port it sits on, so:
     - a gun goes to the model's guns of its own class;
     - a gun of a class the model does not carry (the pilot changed it from
       the game's fit) goes to a leftover gun port of its size, and says so;
     - guns of one class share one state when the stream cannot say which
       is which: alike, each is drawn as that state; differing, each shows
       the count ("2/4") rather than a position the stream never gave;
     - a model gun no stream gun reaches is drawn dim - most often a manned
       turret's, which is not the pilot's to fire;
     - a stream gun with no port left is listed under the picture.
     Racks carry the missiles fitted in the game files: the stream sends no
     missiles at all, so their count is the fit, never what is left. */
  /* A station's short name, the way the jet's stores page says 9X or 120C:
     the game's name without the word for what kind of weapon it is, which
     the box already says - Revenant Gatling is REVENANT, M4A Cannon is M4A,
     Marksman I Missile is MARKSMAN I. */
  const KIND_WORDS = /\s+(cannon|repeater|gatling|scattergun|missile|torpedo|bomb|rifle|laser|ballistic|distortion|mass driver|neutron|tachyon|launcher)\b.*$/i;
  const stationWord = name => {
    const short = String(name || '').replace(KIND_WORDS, '').trim() || String(name || '');
    return (short.length > 13 ? short.slice(0, 12) + '…' : short).toUpperCase();
  };
  function loadoutPlan(guns, points) {
    const key = cls => String(cls || '').toLowerCase();
    const gunPoints = (points || []).filter(p => p.kind === 'gun');
    const buckets = new Map();
    const bucket = k => { if (!buckets.has(k)) buckets.set(k, { points: [], guns: [], swapped: false }); return buckets.get(k); };
    for (const p of gunPoints) bucket(key(p.cls)).points.push(p);
    const left = [];
    for (const gun of guns || []) {
      const b = buckets.get(key(gun.cls));
      if (b && b.points.length) b.guns.push(gun); else left.push(gun);
    }
    // Swapped guns: by size, onto ports no gun of their own class reached.
    const free = [...buckets.values()].filter(b => b.guns.length === 0);
    const unplaced = [];
    for (const gun of left) {
      const size = gun.size;
      const b = free.find(f => f.guns.length < f.points.length && f.points.every(p => weaponSize(p.cls) === size) && (f.guns.length === 0 || key(f.guns[0].cls) === key(gun.cls)));
      if (b) { b.guns.push(gun); b.swapped = true; } else unplaced.push(gun);
    }
    const out = [];
    for (const b of buckets.values()) {
      const states = new Set(b.guns.map(g => g.state + (g.group ? '+' : '')));
      const ready = b.guns.filter(g => g.state === 'ready').length;
      b.points.forEach((p, i) => {
        const gun = b.guns[Math.min(i, b.guns.length - 1)];
        const listed = i < b.guns.length;
        out.push({ kind: 'gun', x: p.x, y: p.y, port: p.port,
          name: gun ? gun.name : (p.name ? String(p.name).toUpperCase() : weaponLabel(weaponClass(p.cls))),
          size: gun ? gun.size : weaponSize(p.cls),
          state: !listed ? 'unlisted' : states.size === 1 ? gun.state : 'mixed',
          group: listed && states.size === 1 && gun.group,
          count: listed && states.size > 1 ? `${ready}/${b.guns.length}` : null,
          swapped: listed && b.swapped });
      });
    }
    const racks = (points || []).filter(p => p.kind === 'rack').map(p => {
      const by = new Map();
      for (const m of p.missiles || []) { const n = m.name || weaponLabel(weaponClass(m.cls)); by.set(n, (by.get(n) || 0) + 1); }
      // The missiles' size, not the rack's: an S3 rack of four carries S1s,
      // and the S1 is what the pilot is firing.
      const sizes = [...new Set((p.missiles || []).map(m => weaponSize(weaponClass(m.cls))).filter(Boolean))];
      return { kind: 'rack', x: p.x, y: p.y, port: p.port, name: p.name, size: sizes.length === 1 ? sizes[0] : null, rackSize: weaponSize(p.cls),
        at: (p.missiles || []).filter(m => Number.isFinite(m.x)).map(m => ({ x: m.x, y: m.y })),
        missiles: [...by].map(([name, n]) => ({ name, count: n })), total: (p.missiles || []).length };
    });
    return { guns: out, racks, unplaced,
      missiles: racks.reduce((n, r) => n + r.total, 0) };
  }
  /* The guns the page needs names for: the telemetry's own entity names, so
     the server is asked once per loadout rather than once a frame. */
  function weaponNamesWanted(t) {
    const v = inShip(t);
    if (!v) return [];
    const out = [];
    for (let i = 0; v[`weapons.weapons[${i}].name`] !== undefined; i++) out.push(String(v[`weapons.weapons[${i}].name`]));
    return [...new Set(out)];
  }
  /* Star Citizen 5.0's own readings (1.3.44), from the PTU exe of
     2026-12-11; none has been seen in a frame yet, so each is drawn as sent
     and labelled where its meaning is the field's name and nothing more.
     A plain float with no max (health, shield level, a face) is a fraction
     while it stays within 0..1, and a figure as sent above that. */
  const asShare = n => Number.isFinite(n) ? (n <= 1.0001 ? { ratio: Math.max(0, n), text: `${Math.round(Math.max(0, n) * 100)}%` }
    : { ratio: null, text: String(Math.round(n)) }) : null;
  const MASTER_WORDS = { NAVIGATION: 'NAV', SCM: 'SCM', STEALTH: 'STEALTH' };
  const QT_WORDS = { ALIGNING: 'QT ALIGNING', TRAVELING: 'QT TRAVELLING', COOLDOWN: 'QT COOLDOWN' };
  // The drive in any state the protos name, for FLIGHT's space slot (1.4.16): IDLE is "ready, no travel in progress".
  const QT_DRIVE = { OFF: 'OFF', IDLE: 'READY', ALIGNING: 'ALIGNING', TRAVELING: 'TRAVELLING', COOLDOWN: 'COOLDOWN' };
  const distanceText = m => m >= 1e9 ? `${(m / 1e9).toFixed(2)} Gm` : m >= 1e6 ? `${(m / 1e6).toFixed(1)} Mm` : m >= 1000 ? `${Math.round(m / 1000)} km` : `${Math.round(m)} m`;
  const clockText = s => `${Math.floor(s / 60)}:${String(Math.floor(s % 60)).padStart(2, '0')}`;
  function quantumModel(v) {
    const q = 'vehicle.state.quantum_travel.';
    const word = QT_WORDS[v[q + 'state']];
    if (!word) return null;
    const spool = Number(v[q + 'spool_ratio']) || 0, cal = Number(v[q + 'calibration_ratio']) || 0;
    const eta = Number(v[q + 'eta_seconds']), left = Number(v[q + 'remaining_distance_m']);
    return {
      state: say(word),
      spool: Math.round(Math.max(0, Math.min(1, spool)) * 100),
      calibration: Math.round(Math.max(0, Math.min(1, cal)) * 100),
      destination: v[q + 'destination.display_name'] || null,
      eta: eta > 0 ? clockText(eta) : null,
      distance: left > 0 ? distanceText(left) : null,
    };
  }
  /* QUANTUM (1.4.65): one jump, from where it began to where it goes, with
     its clock large. The stream gives the drive's state, destination, ETA and
     distance left fifteen times a second; where the jump began, and how far
     it was, the server keeps (TelemetryQuantumLeg), because in flight the
     location shrinks to the system. The bar is the distance covered, not the
     time: the drive slows at both ends, so time would run ahead of the ship. */
  const QT_SWITCH_FROM = 10, QT_ARRIVED_SHOW = 8000;
  const legEnded = (leg, now) => leg?.endedAt ? now - Date.parse(leg.endedAt) : null;
  function quantumPage(v, leg, now) {
    const q = 'vehicle.state.quantum_travel.';
    const state = v[q + 'state'];
    const live = state === 'ALIGNING' || state === 'TRAVELING';
    const ended = legEnded(leg, now);
    const phase = live ? (state === 'ALIGNING' ? 'aligning' : 'travelling')
      : leg && ended !== null && ended < QT_ARRIVED_SHOW ? (leg.arrived ? 'arrived' : 'stopped') : 'idle';
    const eta = Number(v[q + 'eta_seconds']), left = Number(v[q + 'remaining_distance_m']);
    const total = Number(leg?.startMetres);
    const ours = leg && (live ? !leg.endedAt : phase !== 'idle');
    const progress = phase === 'travelling' && total > 0 && left >= 0 ? Math.max(0, Math.min(1, 1 - left / total))
      // Stopped short has no last distance to set against the whole: no bar.
      : phase === 'arrived' ? 1 : null;
    return {
      kind: 'quantum', phase,
      drive: say(QT_DRIVE[state] || 'OFF'),
      from: ours ? leg.from || null : null,
      system: (ours ? leg.system : null) || null,
      to: (live ? v[q + 'destination.display_name'] : null) || (ours ? leg.to : null) || null,
      progress,
      eta: phase === 'travelling' && eta > 0 ? clockText(eta) : null,
      left: phase === 'travelling' && left > 0 ? distanceText(left) : null,
      total: ours && total > 0 ? distanceText(total) : null,
      took: phase === 'arrived' || phase === 'stopped' ? clockText(Math.max(0, (Date.parse(leg.endedAt) - Date.parse(leg.travelledAt || leg.startedAt)) / 1000)) : null,
      spool: Math.round(Math.max(0, Math.min(1, Number(v[q + 'spool_ratio']) || 0)) * 100),
      calibration: Math.round(Math.max(0, Math.min(1, Number(v[q + 'calibration_ratio']) || 0)) * 100),
      // The last jump, for a page opened between jumps.
      last: phase === 'idle' && leg?.endedAt ? { from: leg.from || null, to: leg.to || null, arrived: !!leg.arrived, at: leg.endedAt } : null,
    };
  }
  /* Follow the action's quantum reason (1.4.65): a jump long enough to read,
     and its arrival for QT_ARRIVED_SHOW after. A two-second hop across a
     station's pad would turn the page and back before it could be read. */
  const quantumWanted = (t, now = Date.now()) => {
    const v = inShip(t);
    if (!v) return null;
    const leg = t.quantumLeg;
    if (v['vehicle.state.quantum_travel.state'] === 'TRAVELING') {
      const longest = Math.max(Number(leg?.startEta) || 0, Number(v['vehicle.state.quantum_travel.eta_seconds']) || 0);
      return longest >= QT_SWITCH_FROM ? 'quantum' : null;
    }
    const ended = legEnded(leg, now);
    return ended !== null && ended < QT_ARRIVED_SHOW && Number(leg.startEta) >= QT_SWITCH_FROM ? 'quantum' : null;
  };
  // CrimeStat as the stream counts it; proto3 leaves a clean record out.
  const crimeStat = v => Number(v['actor.state.crime_stat']) || 0;
  function instrument(screen, t, weaponNames = null, flight = null, now = Date.now()) {
    /* SHIELDS (1.2.106) is the ship with its six faces, drawn from what the
       page pressed: the game sends whether the shields have power, never how
       the faces stand. Its buttons work without telemetry, so the picture
       does too, with the shields' power left unsaid. */
    if (screen === 'shields') return shieldsModel(t?.enabled && t.link === 'streaming' ? inShip(t) : null);
    if (screen !== 'fly' && screen !== 'power' && screen !== 'weapons' && screen !== 'loadout' && screen !== 'missiles' && screen !== 'quantum') return null;
    // A build without telemetry (1.2.112) is a page of switches: no
    // instrument to wait for, and no Settings switch to send the pilot to.
    if (t?.available === false) return { message: say('The buttons around this page press these switches in the game.') };
    if (!t?.enabled) return { message: say('Turn on game telemetry in Settings to see the ship here. The buttons work without it.') };
    if (t.link === 'stale') return { message: say('Ship telemetry is stale. Waiting for a fresh frame.') };
    if (t.link !== 'streaming') return { message: say('Waiting for the game’s telemetry.') };
    // Out of the seat FLIGHT is the pilot (1.2.124): "when not flying the
    // flying should become body" (Nicolas, 2026-12-04).
    if (screen === 'fly' && flyIsBody(t)) return bodyModel(telemetryValues(t), { downed: downedWanted(t) });
    const v = inShip(t);
    if (!v) return { message: say('Not in a ship.') };
    const has = k => v[k] !== undefined;
    if (screen === 'quantum') return quantumPage(v, t.quantumLeg, now);
    if (screen === 'weapons') return weaponsModel(v, weaponNames);
    if (screen === 'loadout' || screen === 'missiles')
      return { ...weaponsModel(v, weaponNames), kind: 'loadout', show: screen === 'missiles' ? 'missiles' : 'guns', ship: String(v['vehicle.state.class_name']) };
    if (screen === 'fly') {
      const l = landing(t);
      const gearUpLow = !l.landed && l.gear === 'RETRACTED' && l.radar !== null && l.radar < GEAR_WARN_BELOW && l.climb < -0.5;
      const warnings = [];
      if (gearUpLow) warnings.push(say('GEAR UP'));
      /* PROXIMITY was a chip here until 1.4.16; it is a lamp, so it now pops
         at the foot with the other lit lamps rather than being said twice. */
      /* Flight modes the page has no button for (1.2.141), beside FLYING.
         Decoupled reads ifcs_coupled the way the deck's DCPL lamp does, only
         where the ship sends the switch at all (enabled is there whenever it
         does, docs/telemetry.md). Cruise takes active - cruise held now -
         which is a reading of the field's name: no recording has it on. */
      const set = 'vehicle.state.flight.settings.';
      const modes = [];
      // NAV / SCM / STEALTH, 5.0's master mode (1.3.44).
      if (MASTER_WORDS[v['vehicle.state.master_mode.mode']]) modes.push(say(MASTER_WORDS[v['vehicle.state.master_mode.mode']]));
      if (crimeStat(v) > 0) warnings.push(say('CS {level}', { level: crimeStat(v) }));
      if (v[set + 'ifcs_coupled.enabled'] === true && v[set + 'ifcs_coupled.active'] !== true) modes.push(say('DECOUPLED'));
      if (v[set + 'ifcs_cruise_mode.active'] === true) modes.push(say('CRUISE'));
      const g = Number(v['vehicle.state.flight.instruments.g_meter.current']) || 0;
      const gMax = Number(v['vehicle.state.flight.instruments.g_meter.max']) || 0;
      /* The height that is there (1.4.16): radar near the ground, else the
         height above sea level, else none - in open space the page gives the
         room to the quantum drive. proto3 leaves a zero climb out, so near a
         planet a missing climb is level. */
      const height = l.radar !== null ? { metres: l.radar, radar: true } : l.altitude !== null ? { metres: l.altitude, radar: false } : null;
      const heading = Number(v['vehicle.state.flight.instruments.heading']);
      let guns = 0, ready = 0;
      for (let i = 0; has(`weapons.weapons[${i}].name`); i++) { guns++; if (v[`weapons.weapons[${i}].ready_to_fire`] === true) ready++; }
      const qtState = v['vehicle.state.quantum_travel.state'];
      return {
        kind: 'flight',
        // Which of the three pictures (see flightStep); stateless callers get
        // the approach when there is one and the cruise page otherwise.
        view: flight?.view || (landingWanted(t) ? 'landing' : 'cruise'),
        why: flight?.view === 'fight' ? flight.why || null : null,
        quantum: quantumModel(v),
        status: l.landed ? say('LANDED') : say('FLYING'),
        modes,
        tiles: [
          { label: say('SPEED'), value: String(Math.round(l.speed)), unit: 'm/s' },
          { label: say('RADAR ALT'), value: l.radar === null ? '—' : heightText(l.radar), unit: l.radar === null ? '' : heightUnit(l.radar) },
          { label: say('V/S'), value: l.radar === null ? '—' : `${l.climb > 0 ? '+' : ''}${l.climb.toFixed(1)}`, unit: l.radar === null ? '' : 'm/s' },
          { label: 'G', value: g.toFixed(1), unit: '' },
        ],
        warnings,
        // The same readings as numbers, for the drawn instruments (1.2.84).
        gauge: {
          speed: l.speed, radar: l.radar, climb: l.climb, landed: l.landed, gear: l.gear,
          g, gMax,
          gearUpLow,
          speedScale: speedScale(l.speed),
          /* High above the landing tape: by radar, else by the height above
             sea level when the radar has nothing. */
          high: l.radar !== null && l.radar > ALT_TOP ? { metres: l.radar, radar: true, scale: highScale(l.radar) }
            : l.radar === null && l.altitude !== null && l.altitude > ALT_TOP ? { metres: l.altitude, radar: false, scale: highScale(l.altitude) }
            : null,
        },
        /* The packed page's readings (1.4.16). The ship and its faces are
           the SHIELDS page's own model, so the two pages cannot disagree. */
        shields: shieldsModel(v),
        hull: hullOf(v),
        height,
        climb: height ? l.climb : null,
        heading: Number.isFinite(heading) && has('vehicle.state.flight.instruments.heading') ? Math.round(heading) % 360 : null,
        boost: fuelBar(v, say('BOOST'), 'vehicle.state.flight.instruments.boost.reserves', LEVELS.boostLow),
        hydrogen: fuelBar(v, say('HYDROGEN'), 'vehicle.state.flight.instruments.hydrogen_fuel', LEVELS.hydrogenLow),
        quantumFuel: fuelBar(v, say('QT FUEL'), 'vehicle.state.flight.instruments.quantum_fuel', LEVELS.quantumFuelLow),
        guns: guns ? { ready, count: guns } : null,
        counts: countermeasures(v),
        // The drive's state whatever it is doing, for the space slot: QT_WORDS
        // above only name a jump under way.
        drive: QT_DRIVE[qtState] ? { word: say(QT_DRIVE[qtState]), ...(quantumModel(v) || {}) } : null,
        alerts: flightAlerts(v, flight),
      };
    }
    const bar = (label, key, low) => fuelBar(v, label, key, low);
    const counts = countermeasures(v);
    // Weapons: how many guns are ready of how many the frame lists.
    let guns = 0, ready = 0;
    /* And each one by name (1.2.141): "1 of 2 ready" says a gun is out, the
       row says which. The server names the class (TelemetryGuns); a class it
       could not name is shown as the class. proto3 leaves false out, so only
       a true is ready, powered or in the preset. */
    const weapons = [];
    for (let i = 0; has(`weapons.weapons[${i}].name`); i++) {
      guns++;
      const isReady = v[`weapons.weapons[${i}].ready_to_fire`] === true;
      if (isReady) ready++;
      const cls = String(v[`weapons.weapons[${i}].name`]).replace(/_\d{6,}$/, '');
      const size = /_S(\d+)(?:_|$)/i.exec(cls)?.[1] || null;
      weapons.push({ name: t.gunNames?.[cls] || cls.replace(/_/g, ' '), size: size ? 'S' + size : null,
        state: isReady ? 'ready' : v[`weapons.weapons[${i}].is_powered`] === true ? 'powered' : 'off',
        inPreset: v[`weapons.weapons[${i}].contained_in_preset`] === true });
    }
    const on = k => v['vehicle.state.power.' + k] === true;
    const off = QUIET_SYSTEMS.filter(([k]) => v['vehicle.state.power.' + k] !== true).map(([, name]) => say(name));
    return {
      kind: 'power',
      hull: hullOf(v),
      // A lamp the game flashes flashes here too (1.3.59), as on the deck.
      lamps: LAMPS.map(k => ({ label: k.toUpperCase(), state: lampState(v['vehicle.state.annunciators.' + k]),
        flash: /_FLASHING$/.test(v['vehicle.state.annunciators.' + k] || '') })),
      bars: [bar(say('HYDROGEN'), 'vehicle.state.flight.instruments.hydrogen_fuel', LEVELS.hydrogenLow),
        bar(say('QUANTUM'), 'vehicle.state.flight.instruments.quantum_fuel', LEVELS.quantumFuelLow),
        bar(say('BOOST'), 'vehicle.state.flight.instruments.boost.reserves', LEVELS.boostLow)].filter(Boolean),
      counts,
      off: off.length ? say('Off: {systems}', { systems: off.join(', ') }) : null,
      /* A gun that is out first: the row scrolls on a small opening, and the
         one worth a glance is the one that will not fire. The picture's dots
         are lit ready-first, not by mount, so no order is lost. */
      weapons: weapons.map((w, i) => ({ w, i })).sort((a, b) => GUN_RANK[a.w.state] - GUN_RANK[b.w.state] || a.i - b.i).map(x => x.w),
      // The firing preset as the game numbers it; its name is never sent (docs/telemetry.md).
      preset: weapons.length ? Number(v['weapons.preset_index']) || 0 : null,
      // What the ship picture lights (1.2.84).
      ship: { engines: on('engines'), shields: on('shield_generators'), weapons: on('weapons'), guns, ready },
    };
  }

  // A fuel or boost level as POWER's rings and FLIGHT's bars draw it; a level not sent is no bar.
  function fuelBar(v, label, key, low) {
    if (v[key] === undefined) return null;
    const ratio = Math.max(0, Math.min(1, Number(v[key]) || 0));
    return { label, ratio, text: `${Math.round(ratio * 100)}%`, warn: ratio < low };
  }
  function countermeasures(v) {
    const counts = [];
    for (let i = 0; v[`weapons.countermeasures[${i}].type`] !== undefined; i++) {
      const amount = Number(v[`weapons.countermeasures[${i}].amount`]) || 0;
      counts.push({ label: say(String(v[`weapons.countermeasures[${i}].type`])), value: String(amount), warn: amount <= LEVELS.countermeasuresLow });
    }
    return counts;
  }
  // The hull as 5.0 reports it (1.3.44): amber under half, red under a quarter, where TelemetryWatch calls it.
  function hullOf(v) {
    const share = v['vehicle.state.health'] !== undefined ? asShare(Number(v['vehicle.state.health'])) : null;
    return share && { ...share, level: share.ratio === null ? 'plain' : share.ratio < LEVELS.hullWatch / 2 ? 'danger' : share.ratio < LEVELS.hullWatch ? 'warn' : 'ok' };
  }
  function shieldsModel(v) {
    const power = v ? v['vehicle.state.power.shield_generators'] : undefined;
    /* 5.0 (1.3.44) sends the shield's level and its faces as numbers:
       the reading the page always lacked. Which face is which was not
       known then, so they were numbered. The official protos (SDK 5.0.4,
       types.proto) now say it: "in face order: Front, Back, Left, Right.
       Count depends on the ship's shield layout: 1 (bubble), 2
       (front/back) or 4 (quadrant)". A count the protos describe is
       named (1.4.15); any other stays numbered, as before. Top and
       bottom are never sent: those two stay as pressed. */
    const faces = [];
    for (let i = 0; v && v[`vehicle.state.shields.faces[${i}]`] !== undefined; i++) faces.push(asShare(Number(v[`vehicle.state.shields.faces[${i}]`])));
    const names = faces.every(f => f && f.ratio !== null) ? SHIELD_ORDER[faces.length] : null;
    // The hull's own outline is drawn for a spacecraft only: the game's icon
    // of a ground vehicle is a small side view, which would sit sideways.
    const kind = v ? v['vehicle.state.type'] : null;
    const cls = v && kind !== 'GROUND' && kind !== 'GRAVLEV' && kind !== 'BOAT' ? String(v['vehicle.state.class_name'] || '') : '';
    return { kind: 'shields', powered: power === true ? true : power === false ? false : null,
      level: v && v['vehicle.state.shields.level'] !== undefined ? asShare(Number(v['vehicle.state.shields.level'])) : null,
      faces: faces.filter(Boolean).map((f, i) => (names ? { ...f, name: names[i] } : f)),
      ship: cls || null };
  }

  /* BODY (1.2.122): the overlay's You card on the glass. The four gauges are
     rings coloured with the strip's watch levels (LEVELS: health 75%,
     oxygen 50%, food and water 30%; red under half of each), so a ring turns
     when the strip starts naming it. Food and water are the game's hunger
     and thirst, which count down from 100 as the pilot gets hungry. Only
     what the frame carried; a gauge without a max is the number as sent. */
  const BODY_GAUGES = [['health', 'HEALTH', 'actor.vitals.health', LEVELS.healthWatch], ['oxygen', 'OXYGEN', 'actor.vitals.oxygen', LEVELS.oxygenWatch],
    ['nutrition', 'FOOD', 'actor.vitals.hunger', LEVELS.foodWatch], ['hydration', 'WATER', 'actor.vitals.thirst', LEVELS.foodWatch]];
  function bodyModel(v, { downed = false } = {}) {
    const has = k => v[k] !== undefined && v[k] !== null;
    const rings = [];
    for (const [kind, label, path, watch] of BODY_GAUGES) {
      const current = Number(v[path + '.current']), max = Number(v[path + '.max']);
      if (!has(path + '.current') || !Number.isFinite(current)) continue;
      if (!(max > 0)) { rings.push({ kind, label: say(label), ratio: null, text: String(Math.round(current)), level: 'plain' }); continue; }
      const ratio = clamp(current / max, 0, 1);
      rings.push({ kind, label: say(label), ratio: Math.round(ratio * 100) / 100, text: `${Math.round(ratio * 100)}%`,
        level: ratio < watch / 2 ? 'danger' : ratio < watch ? 'warn' : 'ok' });
    }
    const where = { ON_FOOT: 'ON FOOT', EVA: 'EVA', SEATED: 'SEATED' }[v['actor.state.locomotion']];
    const role = v['actor.state.crew_role'] ? String(v['actor.state.crew_role']).replace(/_/g, ' ') : null;
    // -273.15 is the game's placeholder while the world loads (docs/telemetry.md).
    const outside = Number(v['actor.environment.external_temperature']);
    const air = v['actor.environment.breathable_atmosphere'];
    /* Radiation (1.2.141), as the rate the stream sends. proto3 leaves a zero
       out, so with the environment in the frame (its temperature is always
       there) a missing rate is none. Nothing above zero has been recorded
       yet, so the figure is shown as sent, with no unit put to it. */
    const envSent = has('actor.environment.external_temperature');
    const radiation = has('actor.environment.ambient_radiation_rate') ? Number(v['actor.environment.ambient_radiation_rate'])
      : envSent ? 0 : null;
    const warnings = rings.filter(r => r.level === 'danger').map(r => say('{gauge} LOW', { gauge: r.label }));
    if (downed) warnings.unshift(say('DOWNED'));
    if (air === false) warnings.push(say('NO AIR'));
    if (crimeStat(v) > 0) warnings.push(say('CS {level}', { level: crimeStat(v) }));
    if (radiation > 0) warnings.push(say('RADIATION'));
    return {
      kind: 'body',
      status: [where && say(where), role && say(role)].filter(Boolean).join(' · ') || say('YOU'),
      warnings,
      rings,
      heart: has('actor.vitals.heart_rate') ? Math.round(Number(v['actor.vitals.heart_rate'])) : null,
      temperature: has('actor.vitals.body_temperature.current') ? Number(v['actor.vitals.body_temperature.current']).toFixed(1) : null,
      gravity: has('actor.vitals.gravity') ? Number(v['actor.vitals.gravity']).toFixed(2) : null,
      outside: has('actor.environment.external_temperature') && outside > -273 ? Math.round(outside) : null,
      air: air === true ? true : air === false ? false : null,
      radiation: radiation === null || !Number.isFinite(radiation) ? null : Math.round(radiation * 100) / 100,
      downed,
    };
  }

  /* Pictures for the pages read from the logs and the screen (1.2.98): the
     same idea as FLIGHT and POWER - read at a glance rather than line by
     line - for Target, Nav, Cargo and Fracture charge. Each draws only what
     the page's own rows already know; the rows stay, behind More details,
     and the first of them stays under the picture as the headline. Null
     when there is nothing to draw, and the rows then say why. */
  /* Range on Target's dial: logarithmic to 10 km, so the last kilometre of
     a merge gets as much of the dial as the nine before it. */
  const RANGE_TOP = 10;
  const rangeAt = km => Math.log10(1 + Math.max(0, Math.min(RANGE_TOP, km)) * 9) / Math.log10(1 + RANGE_TOP * 9);
  /* Closing or opening, from the range the panel read a few seconds apart.
     The screen gives range and nothing about direction, so this is the one
     thing about the merge that can be worked out rather than read: a
     difference of two readings at least CLOSURE_SPAN apart. A drift under
     CLOSURE_STILL is called holding, because two OCR reads of one range
     can differ in the last digit. */
  const CLOSURE_SPAN = 2500, CLOSURE_STILL = 5;
  function closure(trail) {
    const list = (trail || []).filter(p => Number.isFinite(p?.km) && Number.isFinite(p?.at));
    if (list.length < 2) return null;
    const newest = list[list.length - 1];
    const older = [...list].reverse().find(p => newest.at - p.at >= CLOSURE_SPAN);
    if (!older) return null;
    const rate = (newest.km - older.km) * 1000 / ((newest.at - older.at) / 1000);
    return { rate: Math.round(Math.abs(rate)), dir: Math.abs(rate) < CLOSURE_STILL ? 'holding' : rate < 0 ? 'closing' : 'opening' };
  }
  const kilo = n => `${(n / 1000).toFixed(1)}K`;
  /* PIPS (1.3.53): read off the game's POWER MANAGEMENT screen through the
     pilot's mark, the one figure on the telemetry pages the game does not
     send (Nicolas, 2026-12-18). Said to be off the screen, greyed with its
     age once older than PIPS_STALE, and never made up: a ship with no mark
     gets a pointer to Settings, a copy not reading the screen gets nothing. */
  const PIPS_STALE = 5000;
  function powerPips(live, now = Date.now()) {
    const p = live?.enabled ? live.power : null;
    if (!p) return null;
    if (!p.marked) return { hint: say('Mark the power screen in Log → Read from the game to see its pips here.') };
    const at = p.readAt ? Date.parse(p.readAt) : NaN;
    const age = Number.isFinite(at) ? Math.max(0, now - at) : null;
    const r = p.reading;
    return {
      columns: (r?.columns || []).map(c => ({ name: say(c.name), lit: c.lit, total: c.total ?? null, off: !c.lit })),
      output: r && r.output != null && r.outputOf != null ? `${r.output}/${r.outputOf}` : null,
      age: age === null ? null : Math.round(age / 1000),
      stale: age === null || age > PIPS_STALE,
      why: p.why || null,
    };
  }

  /* The Live menu's line for a telemetry page (1.3.62): the page's own
     reading in a few words, where five of its eight lines all said "Game
     telemetry coming in". Built from the same model the page draws, so the
     line cannot say what the page does not. Null when there is no reading,
     and the menu says whether the feed is in instead. */
  function liveLine(id, t, weaponNames = null) {
    const m = feedPages[id] === 'telemetry' ? instrument(id, t, weaponNames) : null;
    if (!m || m.message) return null;
    const counts = list => (list || []).map(c => c.label + ' ' + c.value);
    const join = parts => parts.filter(Boolean).join(' · ') || null;
    switch (m.kind) {
      // The worst lit lamp with the warnings (1.4.16): PROXIMITY used to be one of them.
      case 'flight': return join([m.status, m.tiles?.[0] && `${m.tiles[0].value} m/s`, ...(m.modes || []), ...(m.warnings || []), m.alerts?.lit?.[0]?.name]);
      case 'body': return join([m.status, ...(m.warnings || [])]);
      case 'quantum': return m.phase === 'travelling' ? join([m.to ? '→ ' + m.to : null, m.eta])
        : m.phase === 'aligning' ? join([say('ALIGNING'), say('CAL {p}%', { p: m.calibration })])
        : say('QT {state}', { state: m.drive });
      case 'power': return join([m.hull && say('HULL {value}', { value: m.hull.text }),
        m.off || say('All systems on')]);
      case 'shields': return m.level ? say('SHIELDS {value}', { value: m.level.text })
        : m.powered === true ? say('SHIELDS ON') : m.powered === false ? say('SHIELDS OFF') : null;
      case 'weapons': return join([m.guns.length ? say('{ready}/{n} RDY', { ready: m.ready, n: m.guns.length }) : null,
        m.powered ? null : say('WPN OFF'), ...counts(m.counts)]);
      case 'loadout': return m.show === 'missiles'
        // The fit comes off the ship model, which only the page loads.
        ? say('As fitted · not a live count')
        : join([m.guns.length ? say('{ready}/{n} RDY', { ready: m.ready, n: m.guns.length }) : null, say('on the ship')]);
      default: return null;
    }
  }
  function pageInstrument(screen, { state, briefing, live, map, now, trail, extra } = {}) {
    const s = state || {};
    if (screen === 'target') {
      const target = live?.enabled ? live?.status?.combat?.target : null;
      if (!target) return null;
      return {
        kind: 'target',
        stance: ['hostile', 'friendly', 'neutral'].includes(target.stance) ? target.stance : null,
        hull: ['sound', 'damaged', 'critical'].includes(target.hull) ? target.hull : null,
        rangeKm: Number.isFinite(target.rangeKm) ? target.rangeKm : null,
        speedMs: target.disabled ? null : Number.isFinite(target.speedMs) ? target.speedMs : null,
        disabled: !!target.disabled,
        closure: Number.isFinite(target.rangeKm) ? closure(trail) : null,
        signature: [['EM', target.em], ['IR', target.ir], ['CS', target.crossSection]]
          .map(([label, value]) => ({ label, value: Number.isFinite(value) ? kilo(value) : '—' })),
      };
    }
    if (screen === 'nav') {
      /* Bodies along the plan, spaced by the straight-line gigametres
         between them that the System map already draws. The legs are body
         centre to body centre, never the route flown, and the strip's
         caption says so as the map's does. */
      const legs = map?.legs || [];
      const stop = (briefing?.stops || []).find(item => !item.done) || null;
      // In open space the legs still start at the log's last body, the only
      // one there are coordinates for: named as that, and as sure as the log.
      const space = s.where?.kind === 'space';
      const nodes = legs.length
        ? [{ name: space ? say('Last: {body}', { body: map.here }) : map.here, gm: 0 }, ...legs.map(leg => ({ name: leg.to, gm: leg.gm }))]
        : [{ name: s.where?.place || null, gm: null }, ...(stop?.place ? [{ name: stop.place, gm: null }] : [])];
      if (!nodes[0].name && nodes.length < 2 && !s.travelling) return null;
      // The game's own word is a full fix; only the log's place is a guess.
      const confidence = s.where?.source === 'game' && !(space && legs.length) ? 3 : { High: 3, Medium: 2, Low: 1 }[space ? s.confidence : s.where?.confidence] || 0;
      return {
        kind: 'route',
        travelling: !!s.travelling,
        destination: s.travelling ? s.travellingTo || null : stop?.place || null,
        here: s.where?.place || null,
        nodes: nodes.slice(0, 5),
        more: Math.max(0, nodes.length - 5),
        gm: legs.length ? map.gm : null,
        direct: legs.length > 0,
        confidence,
        elsewhere: map?.elsewhere || 0,
      };
    }
    if (screen === 'cargo') {
      // What is planned to go aboard at each stop still to come, and what
      // the counters took and paid out this session - never the hold.
      const stops = [];
      for (const stop of briefing?.stops || []) {
        const open = (stop.actions || []).filter(a => !a.done && (a.kind === 'load' || a.kind === 'buy'));
        if (!open.length) continue;
        let scu = 0, unmeasured = 0;
        for (const a of open) {
          if (a.unit === 'SCU' && Number.isFinite(Number(a.quantity))) scu += Number(a.quantity);
          else unmeasured++;
        }
        stops.push({ place: stop.place || say('Stop'), scu, unmeasured });
      }
      const cargo = s.cargo;
      if (!stops.length && !cargo) return null;
      return {
        kind: 'cargo',
        stops: stops.slice(0, 5),
        more: Math.max(0, stops.length - 5),
        bought: cargo?.boughtScu ?? null,
        sold: cargo?.soldScu ?? null,
      };
    }
    if (screen === 'charge' || screen === 'mine') {
      const fracture = live?.enabled ? live?.status?.fracture : null;
      // Mining shows the charge while a rock is being cracked (1.3.62), and
      // its ranked places the rest of the time.
      if (fracture?.active) return {
        kind: 'charge',
        zone: fracture.state === 'in' ? 'in' : fracture.state === 'above' ? 'above' : 'below',
        fill: Math.max(0, Math.min(1, Number(fracture.fill) || 0)),
        belowBy: Number.isFinite(fracture.belowBy) ? fracture.belowBy : null,
        cracked: Number(fracture.cracked) || 0,
      };
      if (screen === 'charge') return null;
    }
    if (screen === 'task') {
      /* The job in hand as two pictures: how far through the contract the
         journal says you are, and where you are along the plan's stops. */
      const mission = missionCard(s, briefing, { extra, now });
      const all = briefing?.stops || [];
      if (!mission.contract && !all.length) return null;
      const next = all.findIndex(stop => !stop.done);
      return {
        kind: 'mission',
        // Contract's "also open" (1.3.62), now this page's.
        open: (s.contracts || []).length,
        objectives: mission.contract?.steps > 0 ? { done: mission.contract.stepsDone || 0, count: mission.contract.steps } : null,
        stops: all.slice(0, 8).map((stop, i) => ({ place: stop.place || say('Stop'), done: !!stop.done, next: i === next })),
        more: Math.max(0, all.length - 8),
        stopAt: next < 0 ? all.length : next + 1,
        stopCount: all.length,
        stopsDone: all.filter(stop => stop.done).length,
        reward: mission.reward,
        activeFor: mission.activeFor,
      };
    }
    if (screen === 'contract') {
      const open = s.contracts || [];
      if (!open.length) return null;
      const c = open[0];
      return {
        kind: 'contract',
        done: c.steps > 0 ? c.stepsDone || 0 : null,
        count: c.steps > 0 ? c.steps : null,
        taken: elapsed(c.since, now),
        open: open.length,
      };
    }
    if (screen === 'event') {
      /* Each bar of the campaign, filled to the points the logbook's
         completed contracts reach and ticked at every tier. A floor, since
         contracts finished before the logs on this PC are not in it. */
      const events = extra?.events;
      const event = events?.available ? currentEvent(events) : null;
      const main = eventTrack(event);
      if (!main) return null;
      const bar = track => {
        const tiers = (track.tiers || []).map(t => Number(t.minPoints) || 0).filter(p => p > 0).sort((a, b) => a - b);
        const top = Math.max(1, tiers[tiers.length - 1] || 0, Number(track.points) || 0);
        return { name: String(track.name || say('Progress')).toUpperCase(), points: Number(track.points) || 0, top, tiers,
          next: track.nextTier != null ? Number(track.nextTier) : null,
          reached: tiers.filter(p => p <= (Number(track.points) || 0)).length };
      };
      return {
        kind: 'event',
        title: event.title,
        bars: [main, ...(event.tracks || []).filter(t => t !== main)].slice(0, 3).map(bar),
      };
    }
    if (screen === 'money') {
      /* Cash on hand as the screen last showed it (or carried forward and
         called an estimate), the rate the page quotes, and the last fourteen
         days of money the logs priced: in above the line, out below. */
      const money = extra?.earnings, wallet = extra?.wallet, ledger = extra?.ledger;
      if (!money && !Array.isArray(ledger)) return null;
      const rate = money ? (money.basis === 'recent' ? money.window : money.lifetime) : null;
      const day = at => { const d = new Date(at); return `${d.getFullYear()}-${d.getMonth() + 1}-${d.getDate()}`; };
      const today = new Date(now ?? Date.now());
      const days = [];
      for (let i = 13; i >= 0; i--) {
        const d = new Date(today.getFullYear(), today.getMonth(), today.getDate() - i);
        days.push({ key: day(d), label: String(d.getDate()), in: 0, out: 0 });
      }
      const byKey = new Map(days.map(d => [d.key, d]));
      for (const entry of Array.isArray(ledger) ? ledger : []) {
        const slot = entry?.at && byKey.get(day(entry.at));
        const amount = Number(entry?.amount);
        if (!slot || !Number.isFinite(amount)) continue;
        if (amount > 0) slot.in += amount; else slot.out -= amount;
      }
      return {
        kind: 'money',
        cash: wallet?.read ? { amount: wallet.read.movementsSince > 0 ? wallet.read.estimate : wallet.read.balance, estimate: wallet.read.movementsSince > 0 } : null,
        perHour: rate?.perHour > 0 ? rate.perHour : null,
        days: days.map(({ label, in: got, out }) => ({ label, in: got, out })),
        priced: Array.isArray(ledger),
      };
    }
    if (screen === 'mine') {
      const mining = briefing?.mining || [];
      if (!mining.length) return null;
      return {
        kind: 'mine',
        places: mining.slice(0, 5).map(place => ({ name: String(place.place), here: !!place.here,
          system: place.here ? null : place.system || null, perRock: Number(place.perRock) || 0, best: place.best || null })),
      };
    }
    if (screen === 'ship') {
      /* The ship you are in, out of the Garage's own list of the ships the
         logs saw you fly: its class gives the silhouette, the install gives
         its size, the logs its sorties and hours. Matched by name, loosely,
         since the log writes "MISC_Hull_B" where telemetry says "MISC Hull B". */
      if (!s.ship) return null;
      const loose = name => String(name || '').toLowerCase().replace(/[_\s]+/g, ' ').trim();
      const ships = extra?.hangar?.ships || [];
      const own = ships.find(x => loose(x.name) === loose(s.ship) || loose(x.className) === loose(s.ship)) || null;
      const claim = briefing?.claim, focus = briefing?.focus;
      return {
        kind: 'ship',
        name: s.ship,
        cls: own?.className || null,
        icon: !!own?.icon,
        size: own?.length ? { length: own.length, beam: own.beam, height: own.height } : null,
        sorties: own?.sorties ?? null,
        hours: own?.hours ?? null,
        // The tables often give the same word as label and career.
        role: [...new Set([focus?.label, focus?.career, focus?.role, s.shipFromGame ? s.shipRole : null]
          .filter(Boolean).map(word => String(word).toUpperCase()))],
        claim: claim && (claim.expeditedMinutes || claim.standardMinutes)
          ? { fast: Number(claim.expeditedMinutes) || null, cost: Number(claim.expeditedCost) || null, slow: Number(claim.standardMinutes) || null } : null,
      };
    }
    if (screen === 'status') {
      /* The session on a clock face: where the hour hand was when the logs
         saw it start, and where it is now, so the arc between is the
         evening. Then what it cost - deaths and incapacitations - and where
         the next wake-up is likely to be. */
      if (!s.sessionStarted) return null;
      const start = new Date(s.sessionStarted).getTime(), until = now ?? Date.now();
      if (!Number.isFinite(start) || until < start) return null;
      const wake = wakeUpAt(extra?.respawn);
      return {
        kind: 'session',
        inGame: !!s.inGame,
        rules: s.gameRules || null,
        start, now: until,
        minutes: Math.floor((until - start) / 60000),
        deaths: Number(s.deaths) || 0,
        downs: Number(s.incapacitations) || 0,
        wake: wake ? wake.place : null,
      };
    }
    if (screen === 'list' || screen === 'act') {
      const jobs = extra?.jobs;
      const open = Array.isArray(jobs) ? jobs.filter(job => !job.done) : [];
      if (!open.length) return null;
      return {
        kind: 'lists',
        lists: open.slice(0, 5).map(job => ({ title: String(job.title), pinned: !!job.pinned, have: Number(job.haveCount) || 0,
          count: Number(job.totalCount) || 0, where: job.destination || null })),
        more: Math.max(0, open.length - 5),
      };
    }
    return null;
  }

  /* Fewer page changes (1.2.123). "We keep changing the HUD screen, so I'm
     pondering if we should switch as much as we do" (Nicolas, 2026-12-04):
     a landing and a walk to the hold was four page changes in a minute
     without a press, and a frame that moves on its own is a frame the pilot
     cannot trust at a glance. Real cockpits rarely page a display under the
     pilot; they light the option and let the pilot press it. So:
     - Each reason is a tick in MFD setup. Only the fight (a lock, a missile,
       a hit) turns the page out of the box; landing, mining and on foot
       light the button that leads there instead (cue), one press away.
     - A reason has to last (arm) before it moves the page: a step out of
       the seat to the hold is not a walk.
     - Once the frame has gone back to the pilot's page, nothing but the
       fight takes it again for FOLLOW_SETTLE.
     - A pilot who presses off a page the frame chose keeps the page they
       chose for as long as that reason lasts (declined), through gaps
       shorter than the reason's own grace: a lock dropped in a turn is the
       same fight. Before this only BODY worked that way.
     gone is how long the reason may lapse before the frame goes back (and
     before a declined reason counts as over); a fight's return is the
     lock's own rule below. */
  const FOLLOW_SETTLE = 15000, CUE_BLINK = 8000;
  const FOLLOW_REASONS = {
    target: { tick: 'fight', arm: 0, gone: TARGET_GONE },
    charge: { tick: 'mining', arm: 1000, gone: FOLLOW_RETURN },
    fly: { tick: 'landing', arm: 3000, gone: FOLLOW_RETURN },
    // On foot is its own reason with its own tick, but FLIGHT is its page (1.2.124).
    body: { tick: 'foot', arm: 5000, gone: 0, page: 'fly' },
    // Down (1.2.141) is danger, so the fight's tick: it turns the page at once.
    downed: { tick: 'fight', arm: 0, gone: 0, page: 'fly' },
    // Quantum travel (1.4.65) holds the page through ARRIVED itself
    // (quantumWanted), so it gives it back the moment it lets go.
    quantum: { tick: 'quantum', arm: 1000, gone: 0 },
  };
  const reasonPage = want => FOLLOW_REASONS[want]?.page || want;
  const FOLLOW_TICKS = ['fight', 'landing', 'mining', 'foot', 'quantum'];
  // Quantum by default (1.4.65): asked for by name, and it turns the frame
  // that does not follow the fight, so the two never pull at one glass.
  const FOLLOW_SWITCH_DEFAULT = ['fight', 'quantum'];
  const followSwitches = list => Array.isArray(list) ? FOLLOW_TICKS.filter(t => list.includes(t)) : FOLLOW_SWITCH_DEFAULT.slice();

  /* auto: the page the fight or the rock chose; back: where it came from;
     on: the page this memory is about; held: whether a lock was seen while
     Target was up, which is what makes an empty Target worth leaving. The
     rest outlives a trip: wanting/wantSince how long the reason has lasted,
     declined the reason the pilot pressed away from, movedAt the frame's
     last move of its own. */
  const followIdle = () => ({ auto: null, back: null, at: 0, lostAt: null, held: false, on: null,
    wanting: null, wantSince: null, declined: null, declinedLostAt: null, movedAt: -Infinity });
  const tripOver = (m, extra = {}) => ({ ...followIdle(), wanting: m.wanting, wantSince: m.wantSince,
    declined: m.declined, declinedLostAt: m.declinedLostAt, movedAt: m.movedAt, ...extra });
  const followStep = (memory, { want, locked = false, screen, now, lastPress, previous = null, home = null, switches = FOLLOW_SWITCH_DEFAULT }) => {
    let m = { ...followIdle(), ...(memory || {}) };
    if (want !== m.wanting) m = { ...m, wanting: want, wantSince: want ? now : null };
    // A declined reason lasts through a short lapse, then is over.
    if (m.declined) {
      if (want === m.declined) m = { ...m, declinedLostAt: null };
      else {
        const lost = m.declinedLostAt ?? now;
        m = now - lost >= (FOLLOW_REASONS[m.declined]?.gone ?? 0) ? { ...m, declined: null, declinedLostAt: null } : { ...m, declinedLostAt: lost };
      }
    }
    // The page changed and not by this: the pilot went somewhere on purpose,
    // and nothing remembered about the old page applies to the new one. Off
    // a page the frame chose, while its reason lasts, is a no to that reason.
    if (m.on !== null && m.on !== screen) {
      const no = m.auto && m.on === reasonPage(m.auto) && want === m.auto;
      m = tripOver(m, no ? { declined: want, declinedLostAt: null } : {});
    }
    m = { ...m, on: screen };
    let cue = null;
    if (want && want !== m.declined) {
      if (screen === reasonPage(want))
        return { memory: { ...m, lostAt: null, held: m.held || (screen === 'target' && locked) }, go: null, cue: null };
      const reason = FOLLOW_REASONS[want] || { tick: want, arm: 0, gone: 0 };
      if (switches.includes(reason.tick)) {
        const danger = want === 'target' || want === 'downed';
        // From one page the frame chose to the next is no surprise; leaving
        // the pilot's own page again just after giving it back is.
        const settled = danger || m.auto || now - m.movedAt >= FOLLOW_SETTLE;
        // Mid-press is no time to move the page under the thumb.
        if (now - m.wantSince >= reason.arm && settled && now - lastPress >= FOLLOW_HANDS_OFF)
          return { memory: { ...m, auto: want, back: m.auto ? m.back : screen, at: now, lostAt: null,
            held: want === 'target' && locked, on: reasonPage(want), movedAt: now }, go: reasonPage(want), cue: null };
        // Coming: whatever the frame chose before stays up meanwhile.
        return { memory: { ...m, lostAt: null }, go: null, cue: null };
      }
      cue = reasonPage(want);
    }
    const backTo = page => page && page !== screen && validScreen(page) ? page : home;
    if (screen === 'target') {
      if (locked) return { memory: { ...m, held: true, lostAt: null }, go: null, cue };
      // Opened by hand onto nothing: the pilot is looking, not fighting.
      if (!m.held && m.auto !== 'target') return { memory: m, go: null, cue };
      // A lock dropped for a second in a turn is not the end of a fight.
      const lostAt = m.lostAt ?? now;
      if (now - lostAt < TARGET_GONE || now - lastPress < FOLLOW_HANDS_OFF) return { memory: { ...m, lostAt }, go: null, cue };
      return { memory: tripOver(m, { movedAt: now }), go: backTo(m.auto === 'target' ? m.back : previous), cue };
    }
    if (!m.auto) return { memory: m, go: null, cue };
    // A rock between bursts of the laser is still the rock being worked.
    // Sitting down is not a pause: BODY goes back at once.
    const lostAt = m.lostAt ?? now;
    if (now - lostAt < (FOLLOW_REASONS[m.auto]?.gone ?? FOLLOW_RETURN)) return { memory: { ...m, lostAt }, go: null, cue };
    return { memory: tripOver(m, { movedAt: now }), go: backTo(m.back), cue };
  };
  /* The button a cue lights: the page's own if it is on the frame, else the
     nearest menu on the way to it, else Home - always one press closer. */
  const cueCommand = (page, commands) => {
    if (!page || !pageIds.includes(page)) return null;
    const path = trail(page);
    for (let i = path.length - 1; i >= 0; i--) if (commands.includes(path[i])) return path[i];
    return null;
  };
  const cueBlinks = (memory, now) => !!memory?.wantSince && now - memory.wantSince < CUE_BLINK;
  /* What one step of Follow the action did, for its own record (1.2.141):
     a switch, a page given back, a button cued, or the pilot pressing away
     from a page the frame chose. Kept by the server (MfdFollowLog) so the
     settle times can be set from evenings flown rather than guessed. A cue
     is counted when it starts, not on every reading it stays lit. */
  /* MFD setup's line about the record (1.2.141): what the frame did over a
     window, in the words the ticks use, and the one figure that says a
     setting is wrong - turns the pilot pressed away from within ten seconds.
     Null with nothing kept, so the page shows nothing rather than zeros. */
  const FOLLOW_WORDS = { fight: 'fight', landing: 'landing', mining: 'mining charge', foot: 'on foot', quantum: 'quantum travel' };
  function followRecordText(summary) {
    const reasons = summary?.reasons || [];
    if (!reasons.length) return null;
    const turned = reasons.filter(r => r.switches).map(r => `${say(FOLLOW_WORDS[r.reason] || r.reason)} ${r.switches}`);
    const cued = reasons.reduce((n, r) => n + (r.cues || 0), 0);
    const parts = [sayn(summary.evenings, 'Last {days} days, {count} evening flown', 'Last {days} days, {count} evenings flown', { days: summary.days, count: summary.evenings })];
    parts.push(summary.switches
      ? sayn(summary.switches, 'the frame turned the page once ({reasons})', 'the frame turned the page {count} times ({reasons})', { count: summary.switches, reasons: turned.join(', ') })
      : say('the frame never turned the page'));
    if (summary.switches) parts.push(summary.quickNo
      ? sayn(summary.quickNo, '{count} you pressed away from within 10 s', '{count} you pressed away from within 10 s', { count: summary.quickNo })
      : say('none pressed away from within 10 s'));
    if (cued) parts.push(sayn(cued, 'a button was lit once instead', 'a button was lit {count} times instead', { count: cued }));
    return parts.join(' · ') + '.';
  }
  const tickOf = want => want ? FOLLOW_REASONS[want]?.tick || null : null;
  const followEvents = (before, { memory, go, cue }, { want = null, cueBefore = null } = {}) => {
    const out = [];
    const b = before || followIdle();
    if (go) out.push(memory.auto && go === reasonPage(memory.auto)
      ? { kind: 'switch', reason: tickOf(memory.auto), page: go }
      : { kind: 'back', reason: tickOf(b.auto), page: go });
    if (memory.declined && memory.declined !== b.declined)
      out.push({ kind: 'declined', reason: tickOf(memory.declined), page: reasonPage(memory.declined) });
    if (cue && cue !== cueBefore) out.push({ kind: 'cue', reason: tickOf(want), page: cue });
    return out;
  };

  /* Callouts on the glass (1.2.28): every line the voice says - a callout, a
     copilot reply - is put up on the frame that follows the action for a few
     seconds, then the page underneath is back as it was. Drawn over the page
     rather than navigated to, so there is no page to remember or return to
     and a press goes to the page as it always did. The first reading only
     sets where "new" starts: a frame opened mid-evening has not just heard
     everything said since teatime. */
  const CALLOUT_SHOW = 6000;
  const calloutIdle = () => ({ seen: null, lines: [], until: 0 });
  const calloutStep = (memory, { heard, now }) => {
    const m = memory || calloutIdle();
    const list = (Array.isArray(heard) ? heard : []).filter(h => h?.text && Number.isFinite(Date.parse(h.at)));
    const newest = list.length ? Math.max(...list.map(h => Date.parse(h.at))) : null;
    if (m.seen === null) return { ...m, seen: newest ?? 0 };
    const fresh = list.filter(h => Date.parse(h.at) > m.seen).sort((a, b) => Date.parse(b.at) - Date.parse(a.at));
    if (!fresh.length) return m;
    const still = m.until > now ? m.lines : [];
    return { seen: newest, lines: [...fresh.map(h => ({ text: h.text, at: h.at })), ...still].slice(0, 3), until: now + CALLOUT_SHOW };
  };
  const calloutShowing = (memory, now) => !!memory && memory.until > now && memory.lines.length > 0;
  /* On the pages read live in the moment - Target, Callouts, Charge - the
     line goes in a strip where the breadcrumb and title were, and the
     readings stay in sight (1.2.30). A recorded fight with a line every four
     or five seconds kept the full card up from the lock to the kill, so the
     hull, range and speed the Target page exists for were never seen. */
  const CALLOUT_STRIP_PAGES = ['target', 'mine', 'fly', 'power', 'shields', 'weapons', 'loadout', 'missiles', 'quantum'];
  const calloutStrip = screen => CALLOUT_STRIP_PAGES.includes(screen);

  const panelRole = panel => panel === 'right'
    ? { label: 'MISSION', defaultScreen: 'task' }
    : { label: 'NAV', defaultScreen: 'nav' };

  const contractWords = value => new Set((String(value || '').toLowerCase().match(/[a-z0-9]{4,}/g) || []));
  const sameContract = (contract, screen) => {
    if (!contract?.name || !screen?.selectedTitle) return false;
    const a = contractWords(contract.name), b = contractWords(screen.selectedTitle);
    let shared = 0;
    for (const word of a) if (b.has(word)) shared++;
    return shared >= 2 || (a.size === 1 && shared === 1);
  };

  /* One view model for the right-hand MFD. Log-derived contract progress is
     authoritative; reward and text objectives are only borrowed from a recent
     Contracts screenshot when its selected title matches that open contract. */
  function missionCard(state, briefing, view = {}) {
    const s = state || {};
    const stop = (briefing?.stops || []).find(item => !item.done) || null;
    const contract = (s.contracts || [])[0] || null;
    const next = (stop?.actions || []).find(action => !action.done) || null;
    const screenshots = view.extra?.screenLog?.readings || [];
    const contractScreen = screenshots.map(reading => reading.contracts)
      .find(reading => sameContract(contract, reading)) || null;
    const reward = contractScreen?.selectedReward;
    return {
      contract, stop, next,
      destination: stop?.place || null,
      progress: contract?.steps > 0 ? say('{done} of {count} objectives done', { done: contract.stepsDone, count: contract.steps }) : null,
      reward: Number.isFinite(Number(reward)) ? Number(reward) : null,
      objectives: contractScreen?.objectives || [],
      activeFor: contract?.since ? elapsed(contract.since, view.now) : null,
      tripTitle: briefing?.tripTitle || null,
    };
  }

  /* The hangar's cargo transfer clock (1.2.145). The log writes the purchase
     and nothing after it; the kiosk's confirmation and the Fleet Manager
     show the clock, and the server keeps the end they gave. Counted down
     from the server's seconds plus how long ago the snapshot came, never
     from this device's own clock, which need not agree with the PC's. */
  const transferClock = seconds => {
    const s = Math.max(0, Math.ceil(Number(seconds) || 0));
    const h = Math.floor(s / 3600), m = Math.floor((s % 3600) / 60), r = s % 60;
    const two = n => String(n).padStart(2, '0');
    return h ? `${h}:${two(m)}:${two(r)}` : `${m}:${two(r)}`;
  };
  const transferLeft = (t, sinceMs = 0) => Math.max(0, (Number(t?.left) || 0) - Math.max(0, sinceMs) / 1000);
  /* The header's chip, on every page: the soonest load still running, or
     READY once every one the server still lists has run out. */
  function transferChip(transfers, sinceMs = 0) {
    const list = Array.isArray(transfers) ? transfers : [];
    if (!list.length) return null;
    const running = list.filter(t => !t.done && transferLeft(t, sinceMs) > 0)
      .sort((a, b) => transferLeft(a, sinceMs) - transferLeft(b, sinceMs));
    if (running.length) {
      const left = transferLeft(running[0], sinceMs);
      return { text: say('CARGO {clock}', { clock: transferClock(left) }), done: false, left,
        title: running[0].ship || say('Cargo transfer') };
    }
    return { text: say('CARGO READY'), done: true, left: 0, title: list[0].ship || say('Cargo transfer') };
  }
  /* One transfer as a CARGO row: the ship, the clock, and the cargo when the
     log's purchase lines up with it. */
  function transferLine(t, sinceMs = 0) {
    const left = transferLeft(t, sinceMs);
    const verb = t.sell ? (left > 0 ? 'unloading' : 'unloaded') : (left > 0 ? 'loading' : 'loaded');
    const cargo = t.commodity && t.scu ? say('{scu} SCU {commodity}', { scu: Number(t.scu).toLocaleString(), commodity: t.commodity }) : null;
    return [t.ship || say('Ship not named'),
      left > 0 ? say('ready in {clock}', { clock: transferClock(left) }) : say('ready'),
      cargo ? `${say(verb)} ${cargo}` : null,
      t.place || null].filter(Boolean).join(' · ');
  }

  function loadLine(load) {
    if (!load.stops) return say('No load or purchase planned');
    const parts = [];
    if (load.scu) parts.push(`${load.scu} SCU`);
    if (load.unmeasured) parts.push(say('{count} with no SCU figure', { count: load.unmeasured }));
    return sayn(load.stops, '{load} across {count} stop · planned, not detected', '{load} across {count} stops · planned, not detected', { load: parts.join(' + ') });
  }

  /* The dashboard may pin an event before a pilot has flown a contract for it.
     That deliberate choice wins; otherwise an open journal contract is the
     clearest signal, followed by the most recently seen event. The MFD has no
     picker because five bezel buttons are for flying, not browsing campaigns. */
  function currentEvent(events) {
    const all = events?.events || [];
    const tracked = all.find(event => event.id === events?.tracked);
    if (tracked) return tracked;
    const open = (events?.open || [])[0];
    const inJournal = all.find(event => event.title === open?.event);
    if (inJournal) return inJournal;
    return [...all].filter(event => event.lastSeen)
      .sort((a, b) => new Date(b.lastSeen) - new Date(a.lastSeen))[0] || all[0] || null;
  }

  function eventTrack(event) {
    return event?.tracks?.find(track => track.overall) || event?.tracks?.[0] || null;
  }

  function eventNext(track) {
    if (!track?.nextTier) return say('Every listed tier reached');
    const index = (track.tiers || []).findIndex(tier => tier.minPoints === track.nextTier) + 1;
    return say('{points} pts to Tier {tier} ({total} pts)', { points: Number(track.toNext || 0).toLocaleString(), tier: index, total: Number(track.nextTier).toLocaleString() });
  }

  /* A row is [label, value, timestamp, mark]. The mark is how the display is
     told which line the cursor is on, so the selection rule lives here with
     the rest of the page logic rather than in the renderer. */
  function rows(page, state, briefing, briefingUnavailable = false, view = {}) {
    // A page folded into this one (1.3.62) lends its rows by name.
    const of = id => rows(pageIds.indexOf(id), state, briefing, briefingUnavailable, view);
    const s = state || {};
    const stop = briefing?.stops?.[0];
    const planMissing = briefingUnavailable
      ? [['PLAN UNAVAILABLE', say('Cannot read the flight plan. Check the dashboard connection.')]]
      : !briefing ? [['FLIGHT PLAN', say('Loading your tracked plan…')]] : null;
    switch (pageIds[page]) {
      // Drawn as an instrument instead (instrument() above).
      case 'fly': case 'power': case 'shields': case 'weapons': case 'loadout': case 'missiles': case 'quantum': return [];
      /* Where you are going, then where you are. A nav page exists for the
         first of those and it had been sitting third - below the plan, under
         the map, off the bottom of a 480 px panel that left 53 pixels of
         readings. The distance rides on that same line rather than taking one
         of its own: it is a property of the destination, not a fact beside it. */
      case 'nav': {
        const legs = view.map?.legs?.length || 0, far = view.map?.gm;
        const reach = legs ? ` · ${far >= 100 ? far.toFixed(0) : far.toFixed(1)} Gm`
          + (legs > 1 ? ` ${say('over {count} legs', { count: legs })}` : '') : '';
        return [
          [s.travelling ? 'QUANTUM DESTINATION' : (briefingUnavailable ? 'PLAN UNAVAILABLE' : 'NEXT STOP'),
            s.travelling ? (s.travellingTo || say('Destination not identified')) + reach
              : briefingUnavailable ? say('Open the dashboard to check your route.')
                : !briefing ? say('Loading your tracked plan…')
                  : stop?.place ? stop.place + reach : say('No outstanding stop in the tracked plan')],
          ['LOCATION', s.where?.place || say('Location not yet identified')],
          ['SERVER', !s.shard ? say('Server not yet identified')
            : `${s.shardSeenName || s.shardShort || s.shard}${s.shardSeenName ? ` · ${s.shard}` : ''}`
              + (s.shardDisposition === 'avoid' ? ` · ${say('marked avoid')}` : s.shardDisposition === 'good' ? ` · ${say('marked good')}` : '')],
          ['SHIP', s.ship || say('No ship identified in the logs')],
          ['LOCATION SOURCE', s.where?.source === 'game' ? [say('From the game'), lastKnownText(s.where)].filter(Boolean).join(' · ') : s.where ? say('{confidence} confidence · game logs', { confidence: say(s.where.confidence || 'Unknown') }) : say('Waiting for a location signal')]
        ];
      }
      case 'task': {
        if (planMissing) return planMissing;
        const mission = missionCard(s, briefing, view);
        if (!mission.contract && !mission.stop)
          return [['NO OUTSTANDING STOP', say('Track a flight plan or accept a contract to show work here.')]];
        // What Contract said that this page did not: the journal's steps,
        // the issuer, when it was taken and how many more are open.
        const contract = (s.contracts || []).length
          ? of('contract').filter(r => r[0] !== 'CONTRACT' && !(r[0] === 'OBJECTIVES' && mission.progress)) : [];
        const status = [mission.progress,
          mission.reward !== null ? `${Math.round(mission.reward).toLocaleString()} aUEC` : null]
          .filter(Boolean).join(' · ');
        return [
          [mission.contract ? 'ACTIVE MISSION' : 'NEXT STOP', mission.contract?.name || mission.destination],
          ...(mission.destination ? [['DESTINATION', mission.destination]] : []),
          ...(status ? [['PROGRESS / REWARD', status]] : []),
          ...mission.objectives.slice(0, 2).map((objective, index) => [`SCREEN OBJECTIVE ${index + 1}`, objective]),
          ...(mission.activeFor ? [['ACTIVE FOR', mission.activeFor]] : []),
          ...(mission.stop ? [['NEXT ACTION', mission.next ? describe(mission.next)
            : mission.stop.note || say('Travel to this stop')]] : []),
          ...(mission.tripTitle ? [['PLAN', mission.tripTitle]] : []),
          ...contract
        ];
      }
      case 'act': {
        if (planMissing) return planMissing;
        const list = tasks(briefing);
        // Shopping folded in (1.3.62): the lists follow the plan's work, and
        // stand alone when there is none. The cursor walks the work only.
        const open = (view.extra?.jobs || []).filter(job => !job.done);
        const shopping = open.length ? of('list') : [];
        if (!list.length) return shopping.length ? shopping : [['NOTHING PLANNED',
          say('Track a flight plan or make a shopping list in the dashboard to see it here.')]];
        const selected = clamp(integer(view.selected, 0), 0, list.length - 1);
        // The confirmation is no longer the last row: it used to scroll out of
        // sight behind the very list it was asking about. It has a fixed strip
        // of its own now - see actionLine.
        return [
          ['STOP', list[0].place],
          ...list.map((task, i) => [
            task.kind === 'stop' ? 'CROSS OFF THE STOP' : `TASK ${i + 1} OF ${list.length}`,
            task.label, null,
            i !== selected ? null : view.armed ? 'armed' : 'cursor']),
          ...shopping
        ];
      }
      case 'cargo': {
        const cargo = s.cargo, last = cargo?.last;
        const transfers = Array.isArray(s.transfers) ? s.transfers : [];
        return [
          // First while it runs: the one thing on this page with a deadline.
          ...transfers.slice(0, 2).map(t => ['CARGO TRANSFER', transferLine(t), t.readAt]),
          ['PLANNED LOAD', briefingUnavailable ? say('Cannot read the flight plan.')
            : !briefing ? say('Loading your tracked plan…') : loadLine(plannedLoad(briefing))],
          ['LAST COUNTER', last
            ? [say(last.sell ? 'Sold {scu} SCU' : 'Bought {scu} SCU', { scu: last.scu }), last.commodity, last.shop,
              `${Math.round(last.amount).toLocaleString()} aUEC`].filter(Boolean).join(' · ')
            : say('No commodity counter used in this session'), last?.at],
          ['THIS SESSION', cargo
            ? say('{bought} SCU bought · {sold} SCU sold', { bought: cargo.boughtScu, sold: cargo.soldScu })
            : say('Nothing bought or sold at a commodity counter yet')],
          // The last kiosk the price book heard (1.2.135): standing at one,
          // this is the pilot's word that the prices landed.
          ['PRICES READ', s.prices
            ? [s.prices.place || say('Place unknown'),
              s.prices.sell ? say('{count} sell', { count: s.prices.sell }) : null,
              s.prices.buy ? say('{count} buy', { count: s.prices.buy }) : null].filter(Boolean).join(' · ')
            : say('No kiosk read yet'), s.prices?.to],
          // The run being flown (1.2.138): the one thing to do next, and
          // the kiosk to open for it.
          // A loop (1.2.149) never ends: its row is labelled with the lap.
          ...(s.run ? [[s.run.lap ? say('LAP {lap}', { lap: s.run.lap }) : 'RUN', s.run.next === 'done'
            ? say('Run complete · {money} aUEC made', { money: Math.round(s.run.realized).toLocaleString() })
            : [say(s.run.next === 'sell' ? 'Sell {scu} SCU {commodity} at {place}' : 'Buy {scu} SCU {commodity} at {place}',
                { scu: s.run.units, commodity: s.run.commodity, place: s.run.place }),
              s.run.kiosk, say('{money} aUEC made', { money: Math.round(s.run.realized).toLocaleString() })]
              .filter(Boolean).join(' · ')]] : []),
          // The price recon (1.2.136), so the list ticks where the pilot is
          // looking: how far it has got, and where to fly next.
          ...(s.recon ? [['RECON', [
            say('{done} of {total} prices', { done: s.recon.done, total: s.recon.total }),
            s.recon.here ? say('{done} of {total} here', { done: s.recon.hereDone, total: s.recon.hereTotal }) : null,
            s.recon.next ? say('next {place}', { place: s.recon.next }) : say('every station checked')]
            .filter(Boolean).join(' · ')]] : []),
          // The dashboard's "Trade from here" card, folded in: it is a lead
          // about the counter you are standing at, which is this page's subject.
          ...(briefing?.trade?.length ? [['TRADE FROM HERE', briefing.trade.slice(0, 2)
            .map(t => say('{commodity} · +{margin}/SCU at {terminal}', { commodity: t.commodity, margin: Math.round(t.marginPerScu).toLocaleString(), terminal: t.sellTerminal }))
            .join('  |  ')]] : []),
          ['NOT A MANIFEST', say('Counter receipts and your plan. Never the hold.')]
        ];
      }
      case 'contract': {
        const open = s.contracts || [];
        if (!open.length) return [
          ['NO OPEN CONTRACT', say('Nothing accepted in this session that the logs have not since closed.')],
          ['SESSION ONLY', say('Earlier ones are in the logbook.')]];
        const c = open[0];
        // Without a text mod the game's own title is already "issuer · type ·
        // difficulty", so an issuer row would print the line above it twice.
        // Only what the title does not already carry earns the space.
        const about = [c.issuer, c.type, c.difficulty]
          .filter(part => part && !String(c.name).includes(part));
        return [
          ['CONTRACT', c.name],
          ['OBJECTIVES', c.steps > 0 ? say('{done} of {count} done', { done: c.stepsDone, count: c.steps })
            : say('The journal reported no objective steps for this one')],
          ...(about.length ? [['ISSUER', about.join(' · ')]] : []),
          ['TAKEN', say('This session'), c.since],
          ...(open.length > 1 ? [['ALSO OPEN', say('{count} more', { count: open.length - 1 })]] : [])
        ];
      }
      case 'event': {
        const events = view.extra?.events;
        if (!events) return [['EVENT PROGRESS', say('Reading your event journal…')]];
        if (!events.available) return [['EVENT DATA UNAVAILABLE',
          say('Read the installed game data in Settings to identify event tiers and contract points.')]];
        const event = currentEvent(events);
        if (!event) return [['NO EVENTS IN THIS PATCH',
          say('The installed game data lists no event campaigns.')]];
        const track = eventTrack(event);
        if (!track) return [['NO EVENT BARS',
          say('This campaign has no progress bars in the installed game data.')]];
        const label = events.tracked === event.id ? 'TRACKED EVENT'
          : (events.open || []).some(open => open.event === event.title) ? 'ACTIVE EVENT' : 'RECENT EVENT';
        const points = Number(track.points || 0).toLocaleString();
        const otherTracks = (event.tracks || []).filter(candidate => candidate !== track && candidate.nextTier != null)
          .slice(0, 2).map(candidate => [
            `${String(candidate.name || 'EVENT BAR').toUpperCase()} · NEXT`,
            say('{points} pts · {next}', { points: Number(candidate.points || 0).toLocaleString(), next: eventNext(candidate) })]);
        const fastest = track.fastest?.[0];
        const open = (events.open || []).find(candidate => candidate.event === event.title);
        return [
          [label, event.title],
          [`${String(track.name || 'PROGRESS').toUpperCase()} · FLOOR`,
            say('{points} pts from completed contracts in this logbook', { points })],
          ['NEXT TIER', eventNext(track)],
          ...otherTracks,
          ...(fastest ? [['FEWEST RUNS', say('{count} × {title} · {points} pts each', { count: fastest.needed, title: fastest.title, points: Number(fastest.points || 0).toLocaleString() })]] : []),
          ...(open ? [['IN YOUR JOURNAL', say('+{points} pts · {title}', { points: Number(open.points || 0).toLocaleString(), title: open.title })]] : []),
          ...(event.unrecognised ? [['NOT COUNTED', sayn(event.unrecognised, '{count} matching contract lacks a points entry.', '{count} matching contracts lack a points entry.')]] : [])
        ];
      }
      /* Session, Handle, "This session" and "Wake up at" all fold in here: two
         counters and a regen hint do not each earn a page, and this one already
         answers "what state am I in, and can I trust it". */
      case 'status': {
        const wake = wakeUpAt(view.extra?.respawn);
        return [
          ['SESSION', s.inGame ? (s.gameRules || say('In game')) : say('Menus / no active game session')],
          ['ELAPSED', elapsed(s.sessionStarted, view.now) || say('No session start recorded')],
          ['PILOT', s.handle || say('Waiting for pilot identity')],
          ['THIS SESSION', `${sayn(s.deaths || 0, '{count} death', '{count} deaths')} · `
            + sayn(s.incapacitations || 0, '{count} incapacitation', '{count} incapacitations')],
          ...(wake ? [['WAKE UP AT', wake.place, wake.at], ['HOW SURE', wake.why]] : []),
          // Server folded in (1.3.62): the shard and its notes, after the session.
          ...(s.shard ? of('server') : [['SHARD', s.inGame ? say('No placement has been logged yet this session.') : say('Not on a server')]]),
          ...(s.screen ? [['SCREEN READING', s.screen.summary, s.screen.shotAt]]
            : [['NO SCREENSHOT READING', say('Read a screenshot in the dashboard to add a cross-check.')]]),
        ];
      }
      /* The live timeline, newest first. The one page that answers "what just
         happened", which is the question a pilot has after looking away. */
      case 'feed': {
        const feed = s.recentEvents || [];
        if (!feed.length) return [['NOTHING YET',
          say('The log has said nothing this session. Entries appear here as the game writes them.')]];
        return feed.slice(0, 8).map(entry => [
          String(entry.kind || 'event').replace(/-/g, ' ').toUpperCase(),
          [entry.text, entry.detail].filter(Boolean).join(' · '), entry.at]);
      }
      /* Screenshots and copied locations are one history everywhere they are
         shown. The MFD keeps that history read-only; promotion to a POI is a
         deliberate dashboard action because the panel has no keyboard for a
         name or confirmation. */
      case 'log': {
        const log = view.extra?.screenLog;
        if (!log) return [['LOG', say('Reading screenshots and copied locations…')]];
        const pinned = new Set((log.pins || []).map(pin => String(pin.sourceAt || '')));
        const entries = [
          ...(log.readings || []).map(shot => ({ at: shot.shotAt, shot })),
          ...(log.clipboard || []).map(paste => ({ at: paste.at, paste }))
        ].sort((a, b) => new Date(b.at) - new Date(a.at));
        const pinRows = (log.pins || []).slice(0, 2).map(pin => [
          `POI · ${String(pin.category || 'General').toUpperCase()}`,
          pin.label || [pin.system, pin.believed].filter(Boolean).join(' · ') || say('Copied location'), pin.pinnedAt]);
        if (!entries.length && !pinRows.length)
          return [['NO LOG ENTRIES', say('Screenshots and copied locations appear here after the dashboard reads them.')]];
        const recentRows = entries.slice(0, Math.max(0, 8 - pinRows.length)).map(entry => {
          if (entry.paste) {
            const paste = entry.paste;
            const where = [paste.system, paste.believed].filter(Boolean).join(' · ');
            const gm = Number(paste.gigametres);
            const seen = Math.max(1, Number(paste.timesSeen) || 1);
            return [pinned.has(String(paste.at)) ? 'PINNED POI' : 'COPIED LOCATION',
              [Number.isFinite(gm) ? `${gm.toFixed(4)} Gm` : null, where || say('No session location recorded'),
                seen > 1 ? say('seen {count} times', { count: seen }) : null]
                .filter(Boolean).join(' · '), paste.at];
          }
          const shot = entry.shot;
          return [`SCREEN · ${String(shot.kind || 'reading').toUpperCase()}`,
            [shot.summary, shot.shot].filter(Boolean).join(' · '), shot.shotAt];
        });
        return [...pinRows, ...recentRows];
      }
      /* A floor and never a roster, exactly as the dashboard's Crew page has
         it: a party member who was already grouped up when you logged in and
         never dropped produces no toast at all, so absence means nothing. */
      case 'crew': {
        const party = s.party || [];
        // The one qualifier that survives on the frame: absence here means nothing,
        // and a pilot who reads this list as a roster is reading it wrong.
        const floor = ['A FLOOR', say('Absence means nothing.')];
        if (!party.length) return [['NOBODY NAMED', say('The party channel has not named anyone this session.')], floor];
        return [
          ...party.slice(0, 6).map(p => [String(p.handle).toUpperCase(), p.moment, p.at]),
          ...(s.partyDisbanded ? [['DISBANDED', say('The channel said the group broke up.')]] : []),
          floor
        ];
      }
      /* The server the matchmaker put you on, and what you know about it. The
         moment this page is worth reading is right after the loading screen:
         a note that says "two 30ks last time" is a reason to relog now, and a
         complaint an hour into a bunker run. The id is the name - the game
         writes no friendlier one to the log. */
      case 'server': {
        if (!s.shard) return [
          ['NO SHARD', s.inGame ? say('No placement has been logged yet this session.') : say('Not on a server - in the menus, or no game running.')],
          ['HOW THIS IS READ', say('The game writes one <Join PU> line when the matchmaker places you.')]];
        const before = s.shardVisitsBefore || 0;
        return [
          ['SHARD', s.shard],
          // The label the pilot saw in game and the good/avoid call are the two
          // things worth a glance at the loading screen - so they lead the note.
          ...(s.shardSeenName ? [['SEEN IN GAME', s.shardSeenName]] : []),
          ...(s.shardDisposition === 'avoid' ? [['YOUR CALL', say('Avoid - you marked this one')]]
            : s.shardDisposition === 'good' ? [['YOUR CALL', say('Good - you marked this one')]] : []),
          ['REGION', s.shardShort || say('Unknown region')],
          ['ON IT FOR', elapsed(s.shardSince, view.now) || say('Just placed')],
          ['BEEN HERE', before === 0 ? say('First time on this shard')
            : `${sayn(before, '{count} time before', '{count} times before')}${s.shardFavorite ? ` · ${say('favourite')}` : ''}`],
          ...(s.shardNote ? [['YOUR NOTE', s.shardNote]]
            : [['NO NOTE', say('Write one on the dashboard’s Servers page.')]])
        ];
      }
      case 'money': {
        const money = view.extra?.earnings;
        if (!money) return [['EARNINGS', say('Reading what the ledger recorded…')]];
        const rate = money.basis === 'recent' ? money.window : money.lifetime;

        /* Cash on hand leads, because it is the figure a pilot at a kiosk
           wants and the one Game.log never states. It comes from the game's
           telemetry, or without it from the last screenshot that showed the
           balance, and the page says which; the ledger carries it forward,
           the carried figure is called an estimate, and no reading yet is a
           sentence rather than a zero. `wallet` absent is the fetch not back
           yet, and says nothing rather than "no reading". */
        const wallet = view.extra?.wallet;
        const cash = wallet === undefined ? []
          : !wallet?.read ? [['CASH ON HAND', say('No balance yet - the game’s telemetry gives it, or a screenshot of a kiosk.')]]
          : wallet.read.movementsSince > 0
            ? [['CASH ON HAND', say('about {amount} · estimate', { amount: aUEC(wallet.read.estimate) })],
               ['LAST READ', wallet.read.source === 'telemetry'
                 ? sayn(wallet.read.movementsSince, '{amount} from the game, {count} movement logged since', '{amount} from the game, {count} movements logged since', { amount: aUEC(wallet.read.balance) })
                 : sayn(wallet.read.movementsSince, '{amount} on screen, {count} movement logged since', '{amount} on screen, {count} movements logged since', { amount: aUEC(wallet.read.balance) })]]
            : [['CASH ON HAND', (wallet.read.source !== 'telemetry' ? say('{amount} · from the last screenshot', { amount: aUEC(wallet.read.balance) })
                : wallet.read.live ? say('{amount} · live from the game', { amount: aUEC(wallet.read.balance) })
                  : say('{amount} · last read from the game', { amount: aUEC(wallet.read.balance) }))]];

        return [
          ...cash,
          ['TRADING RATE', rate?.perHour > 0 ? say('{amount} per hour', { amount: aUEC(rate.perHour) })
            : say('Too little recorded flying time to state a rate')],
          ['FROM', money.basis === 'recent' ? say('the last {count} days', { count: money.window.days }) : say('every session on record')],
          ['EARNED', rate ? aUEC(rate.earned) : say('Nothing recorded')],
          ...(money.goal
            ? [['GOAL', `${money.goal.name || say('Saving up')} · ${aUEC(money.goal.target)}`],
               ['AT THIS RATE', money.hoursToGoal != null
                 ? say('{time} of flying', { time: hours(money.hoursToGoal) }) : say('No rate to divide the goal by')]]
            : [['NO GOAL SET', say('Set one in the dashboard and the flying time to reach it shows here.')]]),
        ];
      }
      case 'list': {
        const jobs = view.extra?.jobs;
        if (!jobs) return [['SHOPPING LISTS', say('Reading your lists…')]];
        const open = jobs.filter(job => !job.done);
        if (!open.length) return [['NO LIST IN HAND',
          say('Make a shopping list in the dashboard and its progress shows here.')]];
        return [
          ...open.slice(0, 4).map(job => [
            (job.pinned ? '★ ' : '') + String(job.title).toUpperCase(),
            [say('{have} of {count} seen', { have: job.haveCount, count: job.totalCount }), job.destination].filter(Boolean).join(' · ')]),
        ];
      }
      /* What am I flying, what is it for, and what does losing it cost? All
         three come off the briefing the panel already had: focus and claim were
         being fetched every five seconds and thrown away. */
      case 'ship': {
        const focus = briefing?.focus, claim = briefing?.claim;
        return [
          ['SHIP', s.ship || say('No ship identified in the logs')],
          ...(focus ? [['WHAT IT IS FOR',
            [focus.label, focus.career, focus.role].filter(Boolean).join(' · ')]] : []),
          ...(claim
            ? [['CLAIM, PER THE TABLES', [
                claim.expeditedCost ? say('{amount} expedited', { amount: aUEC(claim.expeditedCost) }) : null,
                claim.expeditedMinutes ? `${Math.round(claim.expeditedMinutes)} min` : null
              ].filter(Boolean).join(' · ') || say('The tables carry no figure for this hull')],
              ['OR WAIT', claim.standardMinutes
                ? say('{minutes} min and no fee', { minutes: Math.round(claim.standardMinutes) }) : say('Not stated')]]
            : [['CLAIM, PER THE TABLES', say('Nothing for this hull.')]]),
        ];
      }
      /* The page for the moment after landing: what this place can do for you,
         what on your list it stocks, and what you left here last time. */
      case 'here': {
        if (planMissing) return planMissing;
        const services = briefing.services || [], shopping = briefing.shopping || [], stash = briefing.stash || [];
        return [
          ['PLACE', briefing.location || s.location || say('Not identified')],
          /* Only what is here. Naming all five with their statuses was five
             facts to say "none of them", and wrapped to four lines doing it. */
          ['SERVICES', !services.length ? say('Nothing the installed data can identify')
            : services.some(available)
              ? services.filter(available).map(v => v.name).join(' · ')
              : say('None of {count} listed here', { count: services.length })],
          ...(shopping.length ? [['ON YOUR LIST, IN STOCK', shopping.slice(0, 3)
            .map(i => `${i.name} · ${i.needed} ${i.unit} · ${aUEC(i.price)}`).join('  |  ')]] : []),
          ...(stash.length ? [['SEEN HERE BEFORE',
            stash.slice(0, 4).map(i => i.name).join(' · '), stash[0].lastSeen]] : []),
        ];
      }
      case 'services': {
        const services = view.extra?.nearestServices;
        if (!services) return [['NEAREST SERVICES', say('Reading the place directory…')]];
        return services.map(service => [service.label.toUpperCase(), service.message]);
      }
      case 'ledger': {
        const ledger = view.extra?.ledger;
        if (!ledger) return [['LEDGER', say('Reading what the logs priced…')]];
        if (!ledger.length) return [['NOTHING PRICED',
          say('No confirmed transaction in the last 30 days.')]];
        return [
          ...pageOf(ledger, view.offset, LEDGER_PAGE).items.map(entry => [
            String(entry.kind || 'entry').toUpperCase(),
            [prettyItem(entry.what), entry.amount != null
              ? `${entry.amount > 0 ? '+' : ''}${aUEC(entry.amount)}` : null,
              entry.where].filter(Boolean).join(' · '),
            entry.at]),
        ];
      }
      case 'mine': {
        // Fracture charge folded in (1.3.62): its rows lead while a rock is
        // cracking or a ping was just read, and stay away otherwise - a
        // machine with no screen reading has nothing to apologise for here.
        const fracture = view.extra?.live?.enabled ? view.extra.live.status?.fracture : null;
        const pinged = fracture?.ping && fracture.pingAt && (view.now ?? Date.now()) - new Date(fracture.pingAt).getTime() < 120000;
        const charge = fracture?.active || pinged ? of('charge') : [];
        if (charge.length && fracture?.active) return charge;
        if (planMissing) return [...charge, ...planMissing];
        const mining = briefing.mining || [];
        if (!mining.length) return [...charge, ['NOTHING RANKED', say('The deposit tables rank nothing here, or the community dataset is switched off.')]];
        if (charge.length) return [...charge, ...mining.slice(0, 4).map(place => [String(place.place).toUpperCase(),
          [say('{amount} a rock', { amount: aUEC(place.perRock) }), place.best].filter(Boolean).join(' · ')])];
        if (!mining.length) return [['NOTHING RANKED', say('The deposit tables rank nothing here, or the community dataset is switched off.')]];
        return [
          ...mining.slice(0, 4).map(place => [
            place.here ? String(place.place).toUpperCase()
              : `${String(place.place).toUpperCase()} · ${place.system || say('another system')}`,
            [say('{amount} a rock', { amount: aUEC(place.perRock) }), place.best].filter(Boolean).join(' · ')]),
          ...(mining.some(place => !place.here) ? [['NOT ALL NEARBY', say('Some are the best anywhere, not the best near you.')]] : []),
        ];
      }
      /* The ship in the cockpit's target panel, as live reading last saw it.
         The name when the game printed one; otherwise the hulls the
         cross-section fits, as a guess, because a hundred on the panel can be
         several hulls. Says why it is empty rather than going blank. */
      case 'target': {
        const live = view.extra?.live;
        if (!live) return [['TARGET', say('Asking the app what the screen shows…')]];
        if (!live.available) return [['TARGET', say('Only the Windows app can read the target panel.')]];
        if (!live.enabled) return [['TARGET', say('Live reading is off. Turn it on under Settings → Voice & callouts.')]];
        if (live.health === 'stale') return [['TARGET', say('Screen reading is stale. Waiting for a fresh frame.')]];
        if (live.health === 'waiting') return [['TARGET', live.status?.why || say('Waiting for a live frame.')]];
        const combat = live.status?.combat;
        const target = combat?.target;
        if (!target) return [['NO TARGET', combat?.locks
          ? sayn(combat.locks, '{count} lock this session, {hostile} hostile', '{count} locks this session, {hostile} hostile', { hostile: combat.hostileLocks || 0 })
          : say('Lock a ship and its panel is read every second.')]];
        /* Odds for an UNKNOWN are weights from the signature, the ships the
           log saw nearby and the faction - a guess, labelled ROUGH ODDS. */
        const odds = target.name ? [] : (target.candidates || []);
        const pct = c => `${Math.round((c.chance || 0) * 100)}%`;
        const stance = { hostile: 'HOSTILE', friendly: 'FRIENDLY', neutral: 'NEUTRAL' }[target.stance];
        return [
          [combat.combat ? say('TARGET · IN COMBAT') : 'TARGET',
            target.name || (odds.length && odds[0].chance >= 0.6
              ? say('Unknown · likely {hull} ({chance})', { hull: odds[0].name, chance: pct(odds[0]) }) : say('Unknown'))],
          ...(odds.length > 1 || (odds.length === 1 && odds[0].chance < 1)
            ? [[say('ROUGH ODDS'), odds.slice(0, 3).map(c => `${c.name} ${pct(c)}`).join(' · ')]] : []),
          ['STANCE', [stance ? say(stance) : say('Not read'), target.faction].filter(Boolean).join(' · ')],
          /* From the hologram's colour - white, orange, red - so it says
             how the hull looks, never a figure for its hit points. */
          ...(target.hull ? [[say('HULL · LOOKS'),
            say({ sound: 'SOUND', damaged: 'DAMAGED', critical: 'CRITICAL' }[target.hull] || 'NOT READ')]] : []),
          ['MOTION', [target.disabled ? say('Stopped after moving') : target.speedMs != null ? `${Math.round(target.speedMs)} m/s` : null,
            target.rangeKm != null ? `${target.rangeKm.toFixed(2)} km` : null].filter(Boolean).join(' · ') || say('Not read')],
          ['SIGNATURE', [target.em != null ? `EM ${(target.em / 1000).toFixed(1)}K` : null,
            target.ir != null ? `IR ${(target.ir / 1000).toFixed(1)}K` : null,
            target.crossSection != null ? `CS ${(target.crossSection / 1000).toFixed(1)}K` : null].filter(Boolean).join(' · ') || say('Not read')],
        ];
      }
      /* The fracture HUD's charge against the laser's optimal window, read
         off its pixels every second while a rock is being cracked. */
      case 'charge': {
        const live = view.extra?.live;
        if (!live) return [['CHARGE', say('Asking the app what the screen shows…')]];
        if (!live.available) return [['CHARGE', say('Only the Windows app can read the fracture HUD.')]];
        if (!live.enabled) return [['CHARGE', say('Live reading is off. Turn it on under Settings → Voice & callouts.')]];
        if (live.health === 'stale') return [['CHARGE', say('Screen reading is stale. Waiting for a fresh frame.')]];
        if (live.health === 'waiting') return [['CHARGE', live.status?.why || say('Waiting for a live frame.')]];
        const fracture = live.status?.fracture;
        // A ping read in the last two minutes leads while no rock is being cracked.
        const ping = fracture?.ping && fracture.pingAt && (view.now ?? Date.now()) - new Date(fracture.pingAt).getTime() < 120000 ? fracture.ping : null;
        // A wanted rock is starred, and the place a ping was read against is
        // given: a reading against every rock is a wider guess than one
        // against Daymar.
        const pingText = (p) => (p.matches || []).length
          ? p.matches.slice(0, 3).map(m => `${m.wanted ? '★ ' : ''}${m.count} × ${m.name}`).join(' · ')
          : say('No whole number of one rock');
        const pingRows = ping ? [[say('PING · {value}', { value: Math.round(ping.value).toLocaleString('en-US') }), pingText(ping)],
          ...(ping.place ? [[say('READ AGAINST'), ping.place.toUpperCase()]] : []),
          // The sweep so far, after the one leading: a field to come back to.
          ...(fracture.pings || []).slice(1, 4).map(p => [say('EARLIER · {value}', { value: Math.round(p.value).toLocaleString('en-US') }), pingText(p)])] : [];
        if (!fracture?.active) return [...pingRows, ['NOT FRACTURING', fracture?.cracked
          ? sayn(fracture.cracked, '{count} rock cracked this session', '{count} rocks cracked this session')
          : say('Fire the mining laser at a rock and its charge is read every second.')]];
        const fill = Math.round((fracture.fill || 0) * 100);
        return [
          [fracture.state === 'in' ? say('IN THE WINDOW') : fracture.state === 'above' ? say('OVERCHARGE') : say('CHARGING'),
            fracture.state === 'in' ? say('Hold it here')
              : fracture.state === 'above' ? say('Back off the power')
                : fracture.belowBy != null ? say('{bars} bars under the window', { bars: fracture.belowBy.toFixed(1) }) : say('Under the window')],
          ['CRACK', `${fill}%`],
          ['CRACKED', String(fracture.cracked || 0)],
        ];
      }
      case 'map': {
        const plan = view.map;
        if (!plan?.bodies) return [['MAP', plan?.note || say('No system to draw yet')]];
        return [
          ['LOCATION', s.where?.place || plan.here || say('Not identified')],
          ...(plan.focus ? [['RADAR LOCK', plan.focus]] : []),
          ...(plan.next ? [['NEXT STOP', plan.next + (plan.gm
            ? ` · ${plan.gm >= 100 ? plan.gm.toFixed(0) : plan.gm.toFixed(1)} Gm` : '')]] : [])
        ];
      }
      default: return [];
    }
  }

  /* The fixed strip under the readings on Act: what a press will do, what it
     is asking, or what it just did. Pinned rather than appended to the list,
     because the row that asked "confirm this?" used to scroll away behind the
     list it was asking about. Null anywhere it would say nothing. */
  /* What the Target page draws for a lock: the Garage's picture of the hull
     when it is named, or the likeliest at 60% (marked as a guess). The
     silhouette is the hull's own outline (1.4.48, /api/fleet/outline): its
     game icon, else the outline traced from its own 3D model, so a hull the
     files have no picture of - the Constellation Mk V Centaurus, the Hermes -
     is drawn as itself rather than as the plain mark. Only for target.class,
     which is a printed name or a guess at 60% or better; a closer call
     between several hulls has no class and keeps the mark. Which
     picture, and in what order to try them, is targetSteps below. A target
     nothing can name gets a plain ship mark. Every one of those is fixed for
     the hull, so the picture changes when the lock does and not otherwise:
     the live hologram it used to show was re-cut from every read and
     flickered on a lock that had not changed (1.2.3).
     Null with nothing locked, or with live reading off. */
  function targetPicture(live) {
    const target = live?.enabled ? live?.status?.combat?.target : null;
    if (!target) return null;
    const tone = target.stance === 'hostile' ? 'hostile' : 'neutral';
    if (target.class) {
      const cls = encodeURIComponent(target.class);
      return { kind: 'silhouette', cls: target.class, src: `/api/fleet/outline/${cls}`, paints: `/api/fleet/paints/${cls}`,
        tone, likely: Boolean(target.likely),
        note: target.likely ? say('Likely hull · not confirmed') : say('Hull as the panel names it') };
    }
    return { kind: 'mark', src: '', tone, likely: false, note: say('Hull not identified yet') };
  }

  /* The order the Target page tries pictures in, the Garage's own (1.2.6).
     The Garage leads with the game's render of the hull - the paint the
     pilot picked for it there, else the first paint the game lists - and
     the silhouette is its fallback; 1.2.3 had it the other way round, so the
     MFD showed a different ship picture from the Garage, and none for the 66
     of 318 hulls in the signature book whose class has no icon (the Golem,
     the Guardian, the Vanduul Scythe and Stinger). A pilot who set the
     Garage to tinted silhouettes, or chose the silhouette for this hull,
     gets the silhouette first here too. `garage` is what the Garage keeps:
     { style: 'paint' | 'tint', paints: { class: item | 'silhouette' } }. */
  function targetSteps(picture, garage) {
    if (picture?.kind !== 'silhouette') return ['mark'];
    const chosen = garage?.paints?.[picture.cls];
    if (chosen === 'silhouette' || garage?.style === 'tint') return ['silhouette', 'stock', 'mark'];
    return [...(chosen ? [{ paint: chosen }] : []), 'stock', 'silhouette', 'mark'];
  }

  /* Whether to draw the locked hull as a 3D model (1.2.31) rather than only
     a picture: when the hull is named, and the pilot has not told the Garage
     they prefer silhouettes - for this hull or for every one. The picture
     from targetSteps stays up until the model is in, and stays if it never
     comes. */
  function targetModel(picture, garage) {
    if (picture?.kind !== 'silhouette' || !picture.cls) return null;
    if (garage?.style === 'tint' || garage?.paints?.[picture.cls] === 'silhouette') return null;
    return picture.cls;
  }

  function actionLine(pageId, view) {
    if (pageId !== 'act') return null;
    if (view?.finishing)
      return { state: 'armed', text: say('Finish the whole plan?'),
        note: say('FINISH again ends it; Itinerary can resume it. Any other button cancels.') };
    if (view?.saved) return { state: 'saved', text: view.saved };
    const list = tasks(view?.briefing);
    if (!list.length) return null;
    const task = list[clamp(integer(view.selected, 0), 0, list.length - 1)];
    return view.armed
      ? { state: 'armed', text: say('Confirm: {task}?', { task: task.label }),
          note: say('DONE again to mark it. Any other button cancels.') }
      : { state: 'ready', text: say('DONE marks: {task}', { task: task.label }),
          note: say('Writes to your plan. Tells the game nothing.') };
  }

  /* "not listed" and "not reported" both open with "not", which is the only
     thing separating a service that is here from one nobody recorded.
     startsWith rather than a regex: an escape that does not survive being
     written by a script is an escape that silently matches nothing, which is
     exactly what happened to the word boundary that used to be here. */
  const available = service =>
    !String(service?.status || '').trim().toLowerCase().startsWith('not');

  const aUEC = n => `${Math.round(Number(n) || 0).toLocaleString()} aUEC`;

  /* Whole minutes. The clock is on a page that re-renders whenever anything
     changes, and a seconds field would rewrite it every second for no reader. */
  function elapsed(from, now) {
    if (!from) return null;
    const until = now == null ? Date.now() : new Date(now).getTime();
    const minutes = Math.floor((until - new Date(from).getTime()) / 60000);
    if (!Number.isFinite(minutes) || minutes < 0) return null;
    return minutes < 60 ? `${minutes} min` : `${Math.floor(minutes / 60)}h ${minutes % 60}m`;
  }

  function hours(value) {
    const total = Number(value);
    if (!Number.isFinite(total) || total < 0) return say('Not a figure this can divide');
    return total < 1 ? `${Math.round(total * 60)} min` : `${total.toFixed(total < 10 ? 1 : 0)} h`;
  }

  /* Where the last death put you, or the bed you last used, whichever the logs
     saw more recently - which is as close as they get to a regen point. The
     game states one nowhere, so the page carries how thin the evidence is
     rather than presenting a place as a fact. */
  function wakeUpAt(respawn) {
    if (!respawn?.known) return null;
    const bed = respawn.bed;
    const bedIsNewer = bed && (!respawn.at || new Date(bed.at) > new Date(respawn.at));
    const place = bedIsNewer ? bed.place : (respawn.place || bed?.place);
    if (!place) return null;
    return { place, at: bedIsNewer ? bed.at : respawn.at,
      why: bedIsNewer
        ? sayn(bed.times, 'A medical bed used {count} time · the game never states a regen point', 'A medical bed used {count} times · the game never states a regen point')
        : sayn(respawn.of, '{agreeing} of {count} death woke there · the game never states a regen point', '{agreeing} of {count} deaths woke there · the game never states a regen point', { agreeing: respawn.agreeing }) };
  }
  return { footText, atText, lastKnownText, quantumWanted, QT_SWITCH_FROM, QT_ARRIVED_SHOW, motion, flightStep, flightIdle, flightAlerts, CAUTION_NEWS, WARNING_HOLD, TERRAIN_SINK, TERRAIN_G, TERRAIN_HOLD, terrainCloses, LAMP_PLAIN, FIGHT_QUIET, LANDING_HOLD, powerPips, PIPS_STALE, loadoutPlan, stationWord, liveLine, BODY_ICON, flyIsBody, FOLLOW_TICKS, FOLLOW_SETTLE, followSwitches, cueCommand, cueBlinks, bodyWanted, bodyModel, feedHealth, telemetryValues, liveValues, FRESH_MS, LEVELS, gameClosed, gamePlaying, gameOut, arenaMode, liveFeed, pageInstrument, closure, rangeAt, RANGE_TOP, speedScale, altitudeAt, ALT_TOP, highScale, heightText, heightUnit, heightParts, RADAR_CEILING, gameActions, shieldFaces, shieldStep, pageGameActions, pageAlias, retired, switchState, switchFigure, instrument, weaponClass, weaponLabel, weaponNamesWanted, contextualSide, contextualRight, sideDefaults, rightDefaults, landingWanted, LAND_BELOW, targetSteps, targetModel, followWant, followStep, followIdle, followEvents, followRecordText, downedWanted, FOLLOW_RETURN, FOLLOW_HANDS_OFF, TARGET_GONE,
    calloutStep, calloutIdle, calloutShowing, calloutStrip, CALLOUT_SHOW, say, sayn, fit, inset, defaultInset, move, extent, action, effect, buttons, caption, icon, commands, defaults, mapView, radarFocus, radarHere, routeLine, panelRole, missionCard, makerOf, makers, dormant, actionLine, targetPicture, sameTask, taskId, rowIcon,
    groups, menuNodes, menuNode, parent, title, validScreen, menuItems, previewPage, trail, resolveCommand, restoreScreen, readingView,
    pages, pageIds, rows, tasks, describe, plannedLoad, elapsed, transferClock, transferChip, transferLine, wakeUpAt, clamp, dozed, DOZE, prettyItem, pageOf, pageStep, pageLabel, LEDGER_PAGE, BRIGHTNESS, brightnessLevel, brightnessAt,
    cycleBrightness, stepBrightness, OSBS, BUTTONS };
})();
