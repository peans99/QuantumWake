'use strict';
const mfdParams = new URLSearchParams(location.search);
const panelId = mfdParams.get('panel') === 'right' ? 'right' : 'left';
const mfdKey = 'qw-mfd-' + panelId;
const panelRole = QwMfd.panelRole(panelId);
let preferences = {};
try { preferences = JSON.parse(localStorage.getItem(mfdKey) || '{}') || {}; } catch { }
// The cockpit starts paired: where you are on the left, the work in hand on
// the right. Only until the frame is used - saved pilot choice still wins.
let screen = QwMfd.restoreScreen(preferences, panelRole.defaultScreen);
let page = Math.max(0, QwMfd.pageIds.indexOf(screen));
let details = false, hasDetails = false;
// Which page of a paged screen is showing. Reset on navigate, like the Act
// cursor: coming back to the ledger should start at the newest entry, not
// wherever you had read to before going somewhere else.
let offset = 0;
/* Set in MFD setup and pushed from the host. A bound button can still nudge
   them - they stay in the vocabulary - but the nudge lasts until the panel
   reloads, because setup is where a setting is kept. */
let brightness = 1, textScale = 1;
/* Dim after a spell with nothing pressed, if the pilot asked for it. Off
   unless set: these are LED panels, so this is for a dark cockpit rather
   than for protecting anything. It dims and never blanks - a frame you can
   still glance at beats one that has to be woken before it will answer. */
let sleepAfterMinutes = 0, lastPress = Date.now(), dozing = false;
/* Follow the action: which frame changes page on its own, from setup. Right
   until the host says otherwise, which is also what a frame opened in a
   browser does. */
let follow = 'right', followMemory = QwMfd.followIdle();
/* Which reasons may turn the page (1.2.123), from setup; the rest light the
   button that leads to their page (followCue) and wait for a press. */
let followSwitch = QwMfd.followSwitches(null), followCue = null;
const followsHere = () => follow === panelId;
/* Quantum travel (1.4.65) turns the frame that does not follow the fight -
   "the left" on Nicolas's pair - so a lock in flight and the jump never pull
   at one glass. Follow the action off is off for both. */
const travelsHere = () => follow !== 'off' && panelId === (follow === 'left' ? 'right' : 'left');
let bindings = QwMfd.buttons(null);
/* Body coordinates and the place gazetteer. Fetched once and kept: it is
   reference data that only changes when the game does, and re-pulling 294
   places every five seconds to draw a plan that has not moved would be waste
   on a panel that is meant to be left running. */
let atlas = null;
let servicePlaces = [], mapAmenities = [];
/* Community code-to-name, so a ship that arrives as "Drake Corsair" finds the
   same badge as one that arrives as "DRAK Corsair". Absent is fine: the
   sixteen built-in names already cover the fleet anyone flies. */
let makerNames = null;
/* Earnings, lists and the regen hint: three pages worth of answers that change
   slowly, so they ride a 30-second timer rather than the five-second briefing
   poll. A panel left running all evening should not be asking the ledger for a
   rate twelve times a minute. */
// Feeds resolve independently. Update each field so a response cannot put
// back an older copy of another feed's data.
let extra = {};
const feedPolls = {
  // every: how often to ask, and how often while the source is switched off,
  // only to notice it being turned on.
  live: { url: '/api/live', timeout: 4000, every: 1500, everyOff: 12000, askedAt: 0, receivedAt: null, busy: false },
  telemetry: { url: '/api/telemetry', timeout: 3000, every: 500, everyOff: 5000, askedAt: 0, receivedAt: null, busy: false },
};
const screenPages = ['target', 'charge'];
// Mining shows the fracture charge while a rock cracks (1.3.62), so it asks
// for the screen feed without wearing its badge: it works without one.
const screenPolled = [...screenPages, 'mine'];
const telemetryPages = ['fly', 'power', 'shields', 'weapons', 'loadout', 'missiles', 'quantum'];
const showsScreenFeed = () => screen === 'combat' || screenPages.includes(screen);
// No badge for a feed the build leaves out (1.2.112): it could only ever read OFF.
const showsTelemetryFeed = () => extra.telemetry?.available !== false && (['combat', 'vessel', 'stores'].includes(screen) || telemetryPages.includes(screen));
/* A menu's legends preview the pages under them, so a menu holding a live page
   needs that feed as much as the page does. Resources carries Fracture charge:
   polled only on Live, its legend expired to "stale" there while screen
   reading was working. */
const pagesUnder = id => QwMfd.menuNode(id) ? QwMfd.menuNode(id).children.flatMap(pagesUnder) : [id];
const menuShows = pages => isMenu() && QwMfd.menuItems(screen).flatMap(pagesUnder).some(id => pages.includes(id));
const drawsFeed = key => key === 'live'
  // POWER too (1.3.53): its pips are read off the screen.
  ? showsScreenFeed() || menuShows(screenPolled) || screen === 'power' || screen === 'mine'
  : showsTelemetryFeed() || menuShows(telemetryPages);
const wantsFeed = key => drawsFeed(key) || followsHere() || (key === 'telemetry' && travelsHere());
// Set once the feeds start, so a page change can ask straight away rather
// than show "stale" until the next tick comes round.
let pollFeeds = () => {};
function currentFeeds(now = Date.now()) {
  const screenHealth = QwMfd.feedHealth('screen', extra.live, feedPolls.live.receivedAt, now);
  const telemetryHealth = QwMfd.feedHealth('telemetry', extra.telemetry, feedPolls.telemetry.receivedAt, now);
  const live = !extra.live || screenHealth === 'live' ? extra.live : {
    ...extra.live, health: screenHealth,
    status: { why: extra.live.status?.why, combat: { callouts: extra.live.status?.combat?.callouts } },
  };
  const telemetry = !extra.telemetry || telemetryHealth === 'live' ? extra.telemetry : {
    ...extra.telemetry, link: telemetryHealth, values: {}, lit: {}, figures: {},
  };
  return { live, telemetry, screenHealth, telemetryHealth };
}
let state = null;
let briefing = null, briefingUnavailable = false, briefingBusy = false;
let selected = 0, armed = false;
/* The radar's lock is local to this panel. It changes what the top bezel names
   without writing a route or pretending a selected body is a game waypoint. */
let radarFocus = 0, radarPlan = null;
/* What the arming press was actually pointing at, and whether a write is in
   flight. An index is not an identity: the plan is re-read every five seconds,
   so the line under the cursor when DONE was armed may not be the line under it
   when DONE is pressed again. */
let armedTask = null, confirming = false, saved = '';
/* The plan FINISH was armed against (1.4.67), by id: a plan swapped under the
   pilot between the two presses re-arms rather than ending the new one. */
let finishArmed = null;
/* Below this the edge captions have room for about six characters and the map
   is taking space the readings need. Measured, not guessed. */
let compact = false;
let lastRows = '';
let stream;
const byId = id => document.getElementById(id);
// Before anything below holds a reference into the markup, as on the dashboard.
if (typeof txDocument === 'function') txDocument(document.body);
const say = QwMfd.say, sayn = QwMfd.sayn;

/* A row label in the page language. The rows keep their English labels, because
   the glyph beside each is chosen from the English word; the heading is
   translated as it is drawn. Labels with a number in them are matched by
   shape, and a kind the server names (a feed entry, a ledger line) falls back
   to the catalogue's word for it, in capitals. */
const MFD_LABEL_SHAPES = [
  [/^TASK (\d+) OF (\d+)$/, (m) => say('TASK {number} OF {count}', { number: m[1], count: m[2] })],
  [/^SCREEN OBJECTIVE (\d+)$/, (m) => say('SCREEN OBJECTIVE {number}', { number: m[1] })],
  [/^(.+) · NEXT$/, (m) => say('{bar} · NEXT', { bar: mfdLabel(m[1]) })],
  [/^(.+) · FLOOR$/, (m) => say('{bar} · FLOOR', { bar: mfdLabel(m[1]) })],
  [/^POI · (.+)$/, (m) => say('POI · {category}', { category: mfdLabel(m[1]) })],
  [/^SCREEN · (.+)$/, (m) => say('SCREEN · {kind}', { kind: mfdLabel(m[1]) })],
];
function mfdLabel(label) {
  const text = String(label || '');
  const fixed = say(text);
  if (fixed !== text) return fixed;
  for (const [shape, word] of MFD_LABEL_SHAPES) {
    const match = shape.exec(text);
    if (match) return word(match);
  }
  const plain = text.charAt(0) + text.slice(1).toLowerCase();
  const kind = say(plain);
  return kind !== plain ? kind.toUpperCase() : text;
}
/* Long explanations belong in the dashboard. The frame keeps the operational
   result; status rows retain their meaning through a labelled icon. */
let hudShort = null;
const hudText = value => {
  const terseLoad = /^(.+) across (\d+) stop(s?) · planned, not detected$/.exec(value || '');
  if (terseLoad) return `${terseLoad[1]} · ${terseLoad[2]} stop${terseLoad[3]}`;
  // The rows arrive in the page language, so the short forms are looked up
  // the same way: both sides of the table through the catalogue, built once.
  if (!hudShort) hudShort = new Map(Object.entries(HUD_SHORT).map(([long, short]) => [say(long), say(short)]));
  return hudShort.get(value) || value;
};
const HUD_SHORT = {
  'Cannot read the flight plan. Check the dashboard connection.': 'Plan offline',
  'Open the dashboard to check your route.': 'Route unavailable',
  'Loading your tracked plan…': 'Loading plan…',
  'No outstanding stop in the tracked plan': 'No planned stop',
  'Location not yet identified': 'No location',
  'No ship identified in the logs': 'No ship',
  'Waiting for a location signal': 'Waiting for signal',
  'Track a flight plan in the dashboard to show the next task here.': 'No tracked plan',
  'Track a flight plan in the dashboard to tick its work off from here.': 'No tracked plan',
  'No commodity counter used in this session': 'No counter use',
  'Nothing bought or sold at a commodity counter yet': 'No counter activity',
  'Counter receipts and your plan. Never the hold.': 'Plan + counters · not a hold',
  'Nothing accepted in this session that the logs have not since closed.': 'No active contract',
  'Earlier ones are in the logbook.': 'Earlier: logbook',
  'The log has said nothing this session. Entries appear here as the game writes them.': 'Waiting for events',
  'The party channel has not named anyone this session.': 'No crew named',
  'Absence means nothing.': 'Not a roster',
  'Too little recorded flying time to state a rate': 'Need more flight time',
  'Set one in the dashboard and the flying time to reach it shows here.': 'Set a goal in dashboard',
  'Nothing for this hull.': 'No table entry',
  'Nothing the installed data can identify here': 'No listed services',
  'Reading what the logs priced…': 'Reading ledger…',
  'No confirmed transaction in the last few days.': 'No recent transactions'
};
const iconOnlyLabels = new Set(['LOCATION SOURCE', 'NOT A MANIFEST', 'SESSION ONLY', 'HOW SURE', 'A FLOOR', 'NOT ALL NEARBY', 'FROM']);
/* Which frame this is and which Cougar drives it, in one line at the top. The
   footer used to carry the device and a BTN-nn readout of the last press; the
   press is under the pilot's own thumb, so the readout was a label for
   something they had just done, costing a strip of a 480 px panel to say it. */
let cougar = null, usb = false, connection = 'CONNECTING';
// The frame's name as words the catalogue holds, rather than its id in capitals.
const PANEL_WORDS = { left: 'LEFT', right: 'RIGHT' };
function drawIdentity() {
  byId('identity').textContent = cougar
    ? `${say(PANEL_WORDS[panelId])} · ${say(panelRole.label)} · MFD ${cougar}`
    : `${say(PANEL_WORDS[panelId])} · ${say(panelRole.label)} MFD`;
  byId('connection').textContent = say(connection) + (cougar && !usb ? ` · ${say('NO USB')}` : '');
}
function drawFeedStatus({ screenHealth, telemetryHealth }) {
  const showScreen = showsScreenFeed(), showTelemetry = showsTelemetryFeed();
  const draw = (id, label, health, show) => {
    const badge = byId(id);
    badge.hidden = !show;
    if (!show) return;
    badge.dataset.health = health;
    badge.textContent = say(label) + ' · ' + say(health.toUpperCase());
  };
  byId('connection').hidden = showScreen || showTelemetry;
  draw('screen-feed', 'SCREEN', screenHealth, showScreen);
  draw('telemetry-feed', 'TELEM', telemetryHealth, showTelemetry);
}
drawIdentity();
/* The cargo transfer clock in the header, on every page (1.2.145): a pilot
   waiting on the hangar is on whichever page they are on, not on CARGO.
   Redrawn on the half-second feed tick as well as on each snapshot, so it
   counts by the second between snapshots. */
let stateAt = 0;
function drawTransfer() {
  const chip = byId('transfer-chip');
  const shown = QwMfd.transferChip(state?.transfers, Date.now() - stateAt);
  chip.hidden = !shown;
  if (!shown) return;
  chip.textContent = shown.text;
  chip.title = shown.title;
  chip.toggleAttribute('data-done', shown.done);
}
// The frame's own numbering. The four rockers carry no printed button, so they
// are input only: setup names them, and this face has nothing to draw for them.
const edges = { top: [1, 2, 3, 4, 5], right: [6, 7, 8, 9, 10], bottom: [15, 14, 13, 12, 11], left: [20, 19, 18, 17, 16] };
const osbs = Object.values(edges).flat();
const face = {};
for (const [edge, numbers] of Object.entries(edges)) {
  for (const number of numbers) {
    const button = document.createElement('button');
    button.id = 'osb-' + number;
    const glyph = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
    glyph.setAttribute('viewBox', '0 0 24 24');
    const shape = document.createElementNS('http://www.w3.org/2000/svg', 'path');
    glyph.append(shape);
    const text = document.createElement('b');
    button.append(glyph, text);
    button.onclick = () => press(number);
    byId(edge).append(button);
    face[number] = { button, glyph, path: shape, text };
  }
}
/* An icon over the caption, and nothing whatever over an unassigned button.
   The number used to sit there, which was a label for a thing the pilot is
   looking straight at - the button is under their thumb, printed on the frame.
   A blank position reads as blank, the way a real MFD's does; the number is
   still on the hover title, and the setup tester is where numbers matter. */
function drawLabels(telemetry = currentFeeds().telemetry) {
  // A reason that does not turn the page lights the way to it (1.2.123).
  const cueOn = followCue && followCue.page !== screen && followsHere()
    ? QwMfd.cueCommand(followCue.page, osbs.map(n => QwMfd.resolveCommand(bindings[n], screen))) : null;
  // Out of the seat FLIGHT is BODY (1.2.124), and its ship switches stand down.
  const onFoot = QwMfd.flyIsBody(telemetry);
  for (const number of osbs) {
    // The pieces were made here, so they are held rather than looked up again
    // on every draw - twenty buttons times three queries, several times a press.
    const { button, glyph, path: shape, text } = face[number];
    const command = QwMfd.resolveCommand(bindings[number], screen);
    // SHIP too (1.3.64): Live's submenu that opens on FLIGHT, so the cue on
    // foot still reads BODY rather than the name of a ship nobody is in.
    const asBody = onFoot && (command === 'fly' || command === 'vessel');
    const inactive = (command === 'confirm' && screen !== 'act') || (command === 'details' && !hasDetails)
      || (onFoot && screen === 'fly' && typeof command === 'string' && command.startsWith('game:'));
    // The cycling button carries the level it is on, or pressing it would be
    // the only control on the frame with no idea where it had got to.
    const caption = inactive ? null
      : command === 'details' && details ? 'LESS'
      : command === 'bright' ? 'BRT ' + QwMfd.brightnessLevel(brightness)
      : asBody ? say('BODY')
      : QwMfd.caption(command, compact);
    const path = !caption ? null : asBody ? QwMfd.BODY_ICON : QwMfd.icon(command);
    // A page action on a button the game reads for itself is refused, and
    // the caption says why before the pilot presses it.
    // A blank switch (FLIGHT on foot, 1.2.125) is no one's: no amber frame, no dashed one.
    const owned = !inactive && typeof command === 'string' && command.startsWith('game:') && gameOwned.get(number);
    button.classList.toggle('game-owned', !!owned);
    /* FLIGHT and POWER (1.2.83): a switch's legend is boxed while the game
       says it is on, and blinks while gear or VTOL is on its way - an F/A-18
       page's boxed option. A count rides on the legend: DECOY 48. */
    // A blank switch (on foot) lights nothing: an empty box read as a switch on (1.4.16).
    const lamp = owned || inactive ? null : QwMfd.switchState(command, telemetry);
    const figure = owned || inactive ? null : QwMfd.switchFigure(command, telemetry);
    button.classList.toggle('on', lamp === 'on');
    button.classList.toggle('moving', lamp === 'moving');
    button.classList.toggle('low', !!figure?.warn);
    const keyless = !inactive && !owned && typeof command === 'string' && command.startsWith('game:') && noKey.has(command.slice(5));
    button.classList.toggle('no-key', keyless);
    // An owned button keeps its own name, in amber: eight "IN GAME"s on one
    // page said nothing about what the page was for (1.2.83).
    text.textContent = caption ? caption + (figure ? ' ' + figure.text : '') : '';
    shape.setAttribute('d', path || '');
    glyph.style.visibility = path ? '' : 'hidden';
    button.disabled = !caption;
    button.title = owned ? say('Cougar button {number}: Star Citizen reads this button itself ({action}), so the frame leaves it alone. MFD setup can move that binding to the keyboard.', { number, action: owned.label })
      : keyless ? say('Cougar button {number}: {caption} has no key in Star Citizen yet. MFD setup can give it one.', { number, caption })
      : caption ? say('Cougar button {number}: {caption}', { number, caption }) : say('Cougar button {number}: unassigned', { number });
    button.setAttribute('aria-label', caption ? say('{name} · Cougar button {number}', { name: QwMfd.title(command) === 'Cockpit' ? caption : say(QwMfd.title(command)), number }) : say('Unused button {number}', { number }));
    button.classList.toggle('cue', !!cueOn && command === cueOn);
    button.classList.toggle('cue-blink', !!cueOn && command === cueOn && followCue.blink);
    button.classList.toggle('selected', command === screen);
    button.setAttribute('aria-pressed', String(command === screen));
  }
}
function savePreferences() {
  try { localStorage.setItem(mfdKey, JSON.stringify({ screen })); } catch { }
}
const isMenu = () => !QwMfd.pageIds.includes(screen);
/* What Up and Down scroll: the tiles on a menu, the readings on a page. Only
   the readings used to count, so on a frame too short for Home's five tiles
   the fifth sat half off the bottom behind a dimmed Up and Down - seen on
   Nicolas's 631 x 601 right frame, 2026-11-07 (1.2.7). */
const scroller = () => byId(isMenu() ? 'menu' : 'content');
const overflows = element => element.scrollHeight > element.clientHeight + 1;
/* The page before this one, so a Target opened by hand can go back to where
   the pilot was once the lock it was opened for has gone. */
let previousScreen = null;
function navigate(target, auto = false) {
  // A page folded into another (1.3.62) opens the one it joined.
  target = QwMfd.pageAlias?.[target] || target;
  if (!QwMfd.validScreen(target)) return;
  const changed = target !== screen;
  if (changed) {
    for (const animation of scroller().getAnimations?.() || []) animation.cancel();
  }
  standDown(); notice = ''; saved = ''; details = false; selected = 0; radarFocus = 0; offset = 0;
  if (changed) previousScreen = screen;
  screen = target; page = Math.max(0, QwMfd.pageIds.indexOf(screen));
  byId('content').scrollTop = 0; byId('menu').scrollTop = 0;
  // A page the fight chose is not the pilot's choice to come back to.
  if (!auto) savePreferences();
  render();
  // Keep the bezel and live readings steady. Only a deliberate page change
  // gets a transition, and an automatic switch to a warning is immediate.
  if (changed && !auto && !window.matchMedia?.('(prefers-reduced-motion: reduce)')?.matches) {
    scroller().animate?.([{ opacity: .72 }, { opacity: 1 }], { duration: 145, easing: 'ease-out' });
  }
  if (changed) pollFeeds(true);
}
/* One step of Follow the action, after each live reading. Every frame takes
   it, because an empty Target goes back wherever it is showing; only the
   frame that follows the action is ever sent to a page by the fight. */
function followTheAction(now = Date.now(), feeds = currentFeeds(now)) {
  const live = feeds.screenHealth === 'live' ? feeds.live : null;
  // The fight first; a jump only where this frame is the travel frame.
  const want = (followsHere() ? QwMfd.followWant(live, now, feeds.telemetry) : null)
    || (travelsHere() ? QwMfd.quantumWanted(feeds.telemetry, now) : null);
  const locked = !!(feeds.live?.enabled && feeds.live?.status?.combat?.target);
  const before = followMemory;
  const { memory, go, cue } = QwMfd.followStep(followMemory, {
    want, locked, screen, now, lastPress, previous: previousScreen, home: panelRole.defaultScreen, switches: followSwitch });
  followMemory = memory;
  for (const entry of QwMfd.followEvents(before, { memory, go, cue }, { want, cueBefore: followCue?.page || null }))
    keepFollow(entry.kind === 'switch' && entry.page === 'target' ? { ...entry, read: targetRead(feeds.live?.status?.combat?.target) } : entry);
  const nextCue = cue ? { page: cue, blink: QwMfd.cueBlinks(memory, now) } : null;
  if (JSON.stringify(nextCue) !== JSON.stringify(followCue)) { followCue = nextCue; drawLabels(feeds.telemetry); }
  // Going to the fight is not saved; coming back is to a page the pilot chose.
  if (go && go !== screen) navigate(go, go === want);
}
/* What the screen reader said the target was, for the record of a switch to
   Target (1.4.34): the name as read, stance, faction, range and the likeliest
   hull. The switch alone could not say why the page turned with nothing
   targeted; the next false lock leaves what was read beside it. */
function targetRead(target) {
  if (!target) return 'no target in the reading';
  const likely = target.candidates?.[0];
  return [
    target.name ? `name "${target.name}"` : 'no name',
    target.stance, target.faction,
    Number.isFinite(target.rangeKm) ? `${Math.round(target.rangeKm * 10) / 10} km` : null,
    Number.isFinite(target.speedMs) ? `${Math.round(target.speedMs)} m/s` : null,
    likely?.name ? `likely ${likely.name}${Number.isFinite(likely.chance) ? ` ${Math.round(likely.chance * 100)}%` : ''}` : null,
    target.disabled ? 'disabled' : null,
  ].filter(Boolean).join(' · ');
}
/* Follow the action's record (1.2.141), kept by the server for MFD setup's
   counts. Fire and forget: a lost line is one switch uncounted, and nothing
   on the frame waits for it. */
function keepFollow(entry) {
  if (panelId !== 'left' && panelId !== 'right') return;
  try {
    fetch('/api/mfd/follow-log', { method: 'POST', headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ frame: panelId, ...entry }), signal: AbortSignal.timeout(4000) }).catch(() => {});
  } catch { /* no fetch in a harness */ }
}
/* Lines the voice said, put up over the page on the frame that follows the
   action; see QwMfd.calloutStep. */
let callout = QwMfd.calloutIdle(), calloutTimer = 0;
function showHeard(heard) {
  const now = Date.now();
  const next = QwMfd.calloutStep(callout, { heard, now });
  if (next === callout) return;
  const fresh = next.until !== callout.until;
  callout = next;
  if (!fresh) return;
  render();
  clearTimeout(calloutTimer);
  calloutTimer = setTimeout(render, QwMfd.CALLOUT_SHOW + 50);
}
const shownCallout = now => followsHere() && QwMfd.calloutShowing(callout, now) ? callout.lines[0] : null;
function drawCallout(newest = shownCallout(Date.now())) {
  const card = byId('callout');
  if (!card) return;
  const showing = !!newest;
  const strip = QwMfd.calloutStrip(screen);
  card.hidden = !showing;
  card.classList.toggle('strip', strip);
  byId('mfd').classList.toggle('calling', showing);
  byId('mfd').classList.toggle('calling-strip', showing && strip);
  if (!showing) return;
  const earlier = callout.lines.slice(1);
  byId('callout-label').textContent = say('CALLOUT');
  byId('callout-when').textContent = new Date(newest.at).toLocaleTimeString(typeof QW_DATE_LOCALES === 'undefined' ? undefined : QW_DATE_LOCALES, { hour: '2-digit', minute: '2-digit', second: '2-digit' });
  byId('callout-text').textContent = newest.text;
  const list = byId('callout-earlier');
  list.replaceChildren(...earlier.map(line => {
    const item = document.createElement('li'); item.textContent = line.text; return item;
  }));
}
function back() {
  if (details) { details = false; lastRows = ''; byId('content').scrollTop = 0; render(); }
  else navigate(QwMfd.parent(screen));
}
function toggleDetails() {
  if (!hasDetails || isMenu()) return;
  standDown(); notice = ''; details = !details; byId('content').scrollTop = 0; render();
}
byId('more').onclick = toggleDetails;
window.addEventListener('keydown', event => {
  if (event.key === 'Escape' || event.key === 'Backspace') { event.preventDefault(); back(); }
});
let lastMenu = '';
function drawBreadcrumb() {
  const breadcrumb = byId('breadcrumb');
  breadcrumb.replaceChildren();
  // The title already names this screen. The trail only needs its ancestors.
  const path = QwMfd.trail(screen).slice(0, -1);
  path.forEach((id, index) => {
    if (index) {
      const divider = document.createElement('span'); divider.textContent = '/';
      divider.setAttribute('aria-hidden', 'true'); breadcrumb.append(divider);
    }
    const crumb = document.createElement('button'); crumb.type = 'button'; crumb.textContent = say(QwMfd.title(id));
    crumb.onclick = () => navigate(id);
    breadcrumb.append(crumb);
  });
}
function drawMenu(plan, visibleExtra) {
  const menu = byId('menu'); menu.hidden = !isMenu();
  if (menu.hidden) return;
  // More than the five top buttons (Live has eight) is a crowded menu: its
  // legends go on one row under their short names, and the lines tighten,
  // because a second row of legends is what made Live scroll (1.3.61).
  const crowded = QwMfd.menuItems(screen).length > 5;
  const items = QwMfd.menuItems(screen).map(id => {
    const node = QwMfd.menuNode(id);
    const preview = QwMfd.previewPage(id);
    const row = !preview ? null : QwMfd.rows(QwMfd.pageIds.indexOf(preview), state, briefing, briefingUnavailable,
      { selected: 0, extra: visibleExtra, map: plan, now: Date.now() })[0];
    // A menu's own name when it is short enough to read under a button
    // (FLIGHT, PILOT, LIVE), its three-letter code when it is not.
    const short = node ? (!compact && node.title.length <= 7 ? say(node.title).toUpperCase() : node.short) : QwMfd.caption(id, compact || crowded);
    const feed = QwMfd.liveFeed(id, visibleExtra);
    // FLIGHT and POWER are pictures with no rows to quote, so their line says
    // whether the picture has anything to draw.
    // A submenu of Live (1.3.64) quotes the reading of the page it opens on.
    const reading = feed === 'on' && preview ? QwMfd.liveLine(preview, visibleExtra.telemetry, weaponNames) : null;
    const summary = row?.[1] || reading || (feed && (preview === id || node) ? (feed === 'on' ? say('Game telemetry coming in') : say('No game telemetry')) : '');
    return { id, title: say(QwMfd.title(id)), short, hint: node?.hint ? say(node.hint) : mfdLabel(row?.[0] || ''),
      summary, feed, branch: !!node };
  });
  const key = JSON.stringify([screen, items, bindings, compact]);
  if (key === lastMenu) return;
  // A summary that changed is no reason to throw the pilot back to the top.
  const scrolled = menu.scrollTop;
  lastMenu = key; menu.replaceChildren();
  /* Legends under the buttons, the readings underneath: the way a fighter's
     MFD does it. Home used to be five cards of icon, title, sentence and
     summary in a 2 x 3 grid, and on a Cougar's opening the fifth was always
     below the fold (Nicolas, 2026-12-01: "5 big icon and dont fit"). A legend
     needs a picture and a word, and it belongs under the button that opens
     it - the top row is the menu's options in order - so the five sit in
     five columns and the press is the one directly above. What each holds
     right now is one line apiece below, which fits five without a scroll. */
  const keys = document.createElement('div'); keys.className = 'menu-keys';
  keys.style.setProperty('--keys', Math.max(5, items.length));
  menu.classList.toggle('crowded', crowded);
  const board = document.createElement('div'); board.className = 'menu-board';
  for (const item of items) {
    const number = osbs.find(n => QwMfd.resolveCommand(bindings[n], screen) === item.id);
    const label = item.title + ' · ' + (item.summary || say('Not recorded'));
    const legend = document.createElement('button'); legend.type = 'button'; legend.className = 'menu-key';
    if (number) legend.classList.add('bound');
    legend.dataset.screen = item.id; legend.onclick = () => navigate(item.id);
    legend.title = label + (item.hint && item.hint !== item.title ? ' · ' + item.hint : ''); legend.setAttribute('aria-label', label);
    const glyph = document.createElementNS(svgns, 'svg'); glyph.setAttribute('viewBox', '0 0 24 24'); glyph.setAttribute('aria-hidden', 'true');
    const path = document.createElementNS(svgns, 'path'); path.setAttribute('d', QwMfd.icon(item.id)); glyph.append(path);
    const name = document.createElement('b'); name.textContent = item.short;
    const keycap = document.createElement('small'); keycap.textContent = number ? String(number).padStart(2, '0') : item.branch ? '›' : '';
    legend.append(keycap, glyph, name);
    // Only where a live feed stands behind the legend (QwMfd.liveFeed): lit
    // when it is coming in, dark when the page would have nothing to show.
    if (item.feed) {
      const lamp = document.createElement('i'); lamp.className = 'lamp' + (item.feed === 'on' ? ' on' : '');
      lamp.title = item.feed === 'on' ? say('Live feed coming in') : say('Live feed off'); legend.append(lamp);
    }
    keys.append(legend);

    // A mouse can click the line too, but a screen reader already has the
    // legend saying the same thing, so the line stays out of its way.
    const line = document.createElement('button'); line.type = 'button'; line.className = 'menu-line' + (item.summary ? '' : ' empty');
    line.dataset.screen = item.id; line.onclick = () => navigate(item.id); line.tabIndex = -1;
    line.setAttribute('aria-hidden', 'true');
    const tag = document.createElement('span'); tag.className = 'line-tag'; tag.textContent = item.short;
    const value = document.createElement('span'); value.className = 'line-value'; value.textContent = item.summary || say('Not recorded');
    line.append(tag, value); board.append(line);
  }
  menu.append(keys, board);
  menu.scrollTop = scrolled;
}
function render() {
  const now = Date.now();
  const feeds = currentFeeds(now);
  const visibleExtra = { ...extra, ...feeds };
  const spoken = shownCallout(now);
  // Recomputed here so the frame can never be left showing a dimming that
  // has since expired; the timer below only decides when to ask again.
  // A callout on the glass lights a dozing frame for as long as it is up.
  dozing = QwMfd.dozed(sleepAfterMinutes, Date.now() - lastPress) && !QwMfd.calloutShowing(callout, Date.now());
  byId('mfd').style.filter = `brightness(${dozing ? brightness * QwMfd.DOZE : brightness})`;
  byId('mfd').style.setProperty('--text-scale', textScale);
  // Card or strip follows the page, so a frame the fight turns to Target
  // mid-callout swaps one for the other.
  drawCallout(spoken);
  drawFeedStatus(feeds);
  const where = QwMfd.pageLabel(screen, { extra, offset });
  byId('title').textContent = say(screen === 'fly' && QwMfd.flyIsBody(feeds.telemetry) ? 'Body' : QwMfd.title(screen))
    + (details ? ` · ${say('details')}` : '') + (where ? ' · ' + where : '');
  const showing = screen;
  byId('mfd').dataset.screen = screen;
  byId('mfd').classList.toggle('menu-open', isMenu());
  byId('mfd').classList.toggle('menu-dense', textScale > 1.2 || window.innerWidth > window.innerHeight * 1.2);
  drawBreadcrumb();
  // One view model, drawn as a plan and quoted as a row: the picture and the
  // number must not be able to disagree about where you are going. Built once
  // and handed on - the menu was building a fresh one per tile, so Home cost
  // six of these a second on a panel meant to be left running all evening.
  const plan = QwMfd.mapView(atlas, state, briefing, radarFocus);
  radarPlan = plan;
  drawMenu(plan, visibleExtra);
  drawMap(showing === 'map', plan, true);
  drawTarget(showing === 'target', feeds.live);
  drawInstrument(showing, visibleExtra);
  drawMaker();
  const allRows = isMenu() ? [] : QwMfd.rows(page, state, briefing, briefingUnavailable,
    { selected, armed, map: plan, extra: { ...visibleExtra, nearestServices: nearestServices() }, offset, now });
  const view = QwMfd.readingView(screen, allRows, details, pictured);
  hasDetails = view.more;
  const rows = view.rows;
  const target = showing === 'target' && !details ? feeds.live?.status?.combat?.target : null;
  const targetSummary = target ? [
    say(stanceWord[target.stance] || 'STANCE NOT READ'),
    Number.isFinite(target.rangeKm) ? `${target.rangeKm.toFixed(2)} km` : say('RANGE NOT READ'),
  ] : null;
  byId('mfd').classList.toggle('target-overview', !!target);
  const key = JSON.stringify([screen, details, rows, targetSummary]);
  const readings = byId('readings');
  const content = byId('content');
  content.hidden = isMenu();
  readings.hidden = isMenu();
  byId('more').hidden = !hasDetails;
  byId('more').textContent = details ? say('← Overview') : say('More details →');
  drawLabels(feeds.telemetry);
  if (key !== lastRows) {
    lastRows = key;
    const scroll = content.scrollTop;
    readings.replaceChildren();
    for (const [index, [label, value, at, mark]] of rows.entries()) {
      const row = document.createElement('article'); row.className = 'reading';
      if (iconOnlyLabels.has(label)) row.classList.add('status');
      if (index === 0 && !details && !['act', 'feed', 'crew', 'list', 'ledger', 'mine', 'map'].includes(screen)) row.classList.add('hero');
      if (mark) row.classList.add(mark);
      const glyph = document.createElementNS(svgns, 'svg');
      glyph.setAttribute('viewBox', '0 0 24 24');
      const shape = document.createElementNS(svgns, 'path');
      shape.setAttribute('d', QwMfd.rowIcon(label));
      glyph.append(shape);
      glyph.setAttribute('role', 'img'); glyph.setAttribute('aria-label', mfdLabel(label));
      const heading = document.createElement('h2'); heading.textContent = mfdLabel(label);
      const body = document.createElement('div'); body.className = 'value';
      const text = document.createElement('p'); text.textContent = hudText(value || say('Not recorded'));
      body.append(text);
      if (index === 0 && targetSummary) {
        const line = document.createElement('div'); line.className = 'target-summary';
        const disposition = document.createElement('span'); disposition.dataset.stance = target.stance || '';
        disposition.textContent = targetSummary[0];
        const range = document.createElement('strong'); range.textContent = targetSummary[1];
        line.append(disposition, range); body.append(line);
      }
      if (at) { const time = document.createElement('time'); time.textContent = new Date(at).toLocaleString(typeof QW_DATE_LOCALES === 'undefined' ? undefined : QW_DATE_LOCALES); body.append(time); }
      row.append(glyph, heading, body);
      readings.append(row);
    }
    content.scrollTop = scroll;
    // Instant, not smooth: a running scroll animation is one of the things that
    // keeps a headless render from ever settling, and this fires on every press.
    readings.querySelector('.cursor, .armed')?.scrollIntoView({ block: 'nearest' });
  }
  /* Whether the panel can scroll is a question only the laid-out page can
     answer, so it is measured here and handed to the rule rather than guessed
     at from a row count. Outside the redraw, because an unchanged page still
     needs its face marked after a page change. */
  drawAction(QwMfd.actionLine(showing, { briefing, selected, armed, saved, finishing: !!finishArmed }));
  updateScrollHint();
  const idle = idleNow(overflows(scroller()));
  for (const number of osbs)
    face[number].button.classList.toggle('dormant', idle.includes(QwMfd.resolveCommand(bindings[number], screen)));
}
function updateScrollHint() {
  const r = byId('content'), hint = byId('scroll-hint');
  hint.hidden = isMenu() || r.scrollHeight <= r.clientHeight + 1;
  hint.textContent = r.scrollTop + r.clientHeight < r.scrollHeight - 2 ? say('↓ More below') : say('↑ More above');
}
byId('content').addEventListener('scroll', updateScrollHint);
/* Pinned under the readings rather than appended to them. The row that asked
   "confirm this?" used to sit at the end of the task list and scroll away
   behind the very list it was asking about. */
function drawAction(line) {
  const strip = byId('action');
  // A message about the press that just happened outranks the standing prompt,
  // and off Act it is the only thing the strip has to say. Cleared by the next
  // press, so it never outlives the thing it is reporting.
  const showing = notice ? { state: 'note', text: notice } : line;
  strip.hidden = !showing;
  if (!showing) return;
  strip.className = showing.state;
  byId('action-text').textContent = showing.text;
  byId('action-note').textContent = showing.note || '';
}
// Re-measure after placement changes; the host resizes windows without a reload.
function measure() {
  const small = window.innerWidth < 320 || window.innerHeight < 320;
  compact = small;
  byId('mfd').classList.toggle('compact', compact);
  drawLabels(); lastMap = ''; lastRows = ''; render();
}
window.addEventListener('resize', measure);
/* The maker's mark for the ship the logs last saw retrieved, in the corner of
   every page. It stays where it is rather than moving with the page, because a
   badge that comes and goes is one more thing changing in the corner of a
   pilot's eye. A maker with no logo file, or no ship at all, shows nothing -
   the ship is named in words on Nav either way. */
let lastMaker = '';
function drawMaker() {
  const badge = byId('maker');
  const maker = QwMfd.makerOf(state?.ship, makerNames);
  const key = maker?.code || '';
  if (key === lastMaker) return;
  lastMaker = key;
  badge.hidden = !key;
  if (!key) return;
  badge.src = 'assets/manufacturers/' + key + '.png';
  badge.alt = maker.name;
  badge.title = state.ship;
  // A file that is not there must not leave a broken-image glyph on a HUD.
  badge.onerror = () => { badge.hidden = true; };
}
// The map and the navigation distance share the same body-centre geometry.
const svgns = 'http://www.w3.org/2000/svg';
let lastMap = '';

/**
 * The sweep: a leading edge with a trail fading out behind it.
 *
 * It was one bare line turned by a CSS animation, and it read as a stray mark
 * adrift beside the plot rather than as a sweep - because it was one. The
 * pivot came from `transform-origin: 50% 50%`, and this viewBox starts at
 * -1.18, so the percentage landed on user-space (1.18, 1.18): a whole radius
 * off centre. The line orbited that point instead of turning about the star,
 * spent most of its travel outside the viewport, and came back as a clipped
 * stub floating past the outer ring.
 *
 * Turned here by SMIL, which names the centre in user units and cannot be read
 * two ways - the same reason the marching dashes on the system map use it. The
 * trail is stacked sectors rather than a gradient because SVG has no angular
 * gradient, and five steps is past telling at the size a frame gives this.
 *
 * It is chrome and it stays chrome. It sweeps at its own rate and finds
 * nothing, because nothing on this plot is a contact - so it is faint, it
 * never brightens, and it never touches a body. Chrome that could be mistaken
 * for a reading would be worse than no chrome at all.
 */
function drawSweep(group) {
  const reach = 1.02;
  const trail = 58;
  const steps = 5;
  const at = (degrees, radius) => {
    const angle = degrees * Math.PI / 180;
    return `${(Math.cos(angle) * radius).toFixed(4)} ${(Math.sin(angle) * radius).toFixed(4)}`;
  };
  const add = (name, attrs) => {
    const node = document.createElementNS(svgns, name);
    for (const [key, value] of Object.entries(attrs)) node.setAttribute(key, value);
    group.append(node);
  };

  // Behind the edge, not ahead of it: the rotation runs towards +y, which is
  // clockwise once the screen's y-down is accounted for.
  for (let step = 0; step < steps; step++) {
    add('path', {
      class: 'sweep-trail',
      opacity: (1 - step / steps).toFixed(3),
      d: `M 0 0 L ${at(-trail * (step + 1) / steps, reach)}`
        + ` A ${reach} ${reach} 0 0 1 ${at(-trail * step / steps, reach)} Z`,
    });
  }

  add('line', { class: 'sweep-edge', x1: 0, y1: 0, x2: reach, y2: 0 });
  add('animateTransform', {
    attributeName: 'transform', type: 'rotate',
    from: '0 0 0', to: '360 0 0', dur: '4.8s', repeatCount: 'indefinite',
  });
}

/* The Target page's picture; see QwMfd.targetPicture and targetSteps for
   which one. Each step is loaded off-screen first and only shown once it has
   arrived, so a missing render or icon never puts a broken image on the
   glass: it passes to the next step. Worked out once per hull: the page
   redraws on every live read, and a picture that reloaded with it is what
   this replaced. The mark is a drawing rather than a file, so it can never
   fail to load. */
const TARGET_MARK = `url("data:image/svg+xml,${encodeURIComponent(
  '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 160 100"><path d="M80 6 90 38 150 64v10l-58-8-4 20 16 8H56l16-8-4-20-58 8V64l60-26z"/></svg>')}")`;
let targetShape = null, targetDrawn = null;
/* The hull as a 3D model, over the picture once it is in (1.2.31). One at a
   time: a new lock, a lost lock or another page frees it, because a WebGL
   context left running on a panel is GPU the game wanted. */
let targetModel = null;
const modelled = () => !!targetModel?.view;
function dropModel() {
  if (!targetModel) return;
  targetModel.view?.dispose();
  targetModel = null;
  const box = byId('target-model');
  box.replaceChildren(); box.classList.add('loading');
  byId('target-view').classList.remove('modelled');
}
function loadTargetViewer() {
  if (window.QW3D) return Promise.resolve(window.QW3D);
  if (!loadTargetViewer.pending) loadTargetViewer.pending = new Promise((resolve, reject) => {
    window.addEventListener('qw3d-ready', () => resolve(window.QW3D), { once: true });
    const script = document.createElement('script');
    script.type = 'module'; script.src = 'viewer3d.js';
    script.onerror = () => { loadTargetViewer.pending = null; reject(new Error('no viewer')); };
    document.head.append(script);
  });
  return loadTargetViewer.pending;
}
function drawModel(cls) {
  if (targetModel?.cls === cls) return;
  dropModel();
  if (!cls || !window.WebGL2RenderingContext || failedModels.has(cls)) return;
  const mine = targetModel = { cls, view: null };
  const box = byId('target-model');
  loadTargetViewer().then(viewer => viewer.mountTarget(box, cls)).then(view => {
    if (targetModel !== mine) { view.dispose(); return; }
    mine.view = view;
    box.classList.remove('loading');
    byId('target-view').classList.add('modelled');
    byId('target-shape').hidden = true; byId('target-render').hidden = true;
    view.resize();
  }).catch(() => {
    // Not asked again this session: an install without the model will not
    // grow one between locks.
    failedModels.add(cls);
    if (targetModel === mine) dropModel();
  });
}
const failedModels = new Set();

/* LOADOUT (1.3.60), drawn the way an F/A-18's stores page is: the ship from
   above as a planform, a numbered box per station round it with a line to
   where the station really is, what is on it and its state, the stations
   the weapon group fires boxed bright, and the master state along the foot.
   The planform and the station positions come from the install's own model
   through the 3D view (viewer3d.js mountLoadout); the states from the
   telemetry, paired up by QwMfd.loadoutPlan. The model is kept in one box
   that survives the figure being redrawn - a canvas thrown away with every
   frame would be a GPU context per second. */
let loadout = null;
const failedLoadouts = new Set();
let loadoutBox = null;
function loadoutHost() {
  if (!loadoutBox) {
    loadoutBox = document.createElement('div'); loadoutBox.className = 'loadout';
    const host = document.createElement('div'); host.className = 'loadout-model'; loadoutBox.append(host);
  }
  return loadoutBox;
}
function dropLoadout() {
  if (!loadout) return;
  loadout.view?.dispose();
  loadout = null;
  loadoutBox?.querySelector('.loadout-model')?.replaceChildren();
}
function mountLoadoutFor(cls) {
  if (loadout?.cls === cls) return;
  dropLoadout();
  const mine = loadout = { cls, view: null, points: null, failed: false, version: 0 };
  const done = () => { mine.version++; if (loadout === mine) render(); };
  if (!cls || !window.WebGL2RenderingContext || failedLoadouts.has(cls)) { mine.failed = true; mine.version++; return; }
  const host = loadoutHost().querySelector('.loadout-model');
  loadTargetViewer().then(viewer => viewer.mountLoadout(host, cls)).then(view => {
    if (loadout !== mine) { view.dispose(); return; }
    mine.view = view;
    mine.points = window.QW3D.loadoutPoints(view);
    mine.size = host.clientWidth + 'x' + host.clientHeight;
    done();
  }).catch(() => {
    failedLoadouts.add(cls);
    if (loadout === mine) { mine.failed = true; done(); }
  });
}
/* A frame resized or moved between monitors: framed again, points read again. */
function refitLoadout() {
  const host = loadoutBox?.querySelector('.loadout-model');
  if (!loadout?.view || !host) return;
  const size = host.clientWidth + 'x' + host.clientHeight;
  if (size === loadout.size) return;
  loadout.size = size;
  loadout.view.resize(); loadout.view.frameTop();
  loadout.points = window.QW3D.loadoutPoints(loadout.view);
  loadout.version++;
  lastInstrument = ''; render();
}
window.addEventListener?.('resize', () => setTimeout(refitLoadout, 50));
const LOADOUT_STATE = { ready: 'RDY', held: 'PWR', off: 'OFF', unlisted: 'NOT LISTED' };
const loadoutAdd = (parent, tag, cls, text) => {
  const el = document.createElement(tag);
  el.className = cls;
  if (text) el.textContent = text;
  parent.append(el);
  return el;
};
function drawLoadout(figure, model) {
  const head = loadoutAdd(figure, 'div', 'instrument-status');
  loadoutAdd(head, 'span', model.powered ? 'state' : 'warning', model.powered ? say('WPN ON') : say('WPN OFF'));
  if (model.group) loadoutAdd(head, 'span', 'mode', model.group);
  const box = loadoutHost();
  figure.append(box);
  box.querySelector('svg')?.remove();
  if (!loadout || loadout.failed || !loadout.points) {
    box.classList.add('empty');
    const why = !loadout || loadout.failed
      ? say('No model of this ship in the install to place the stations on. WEAPONS lists the same guns.')
      : say('Reading the ship…');
    let note = box.querySelector('.loadout-note');
    if (!note) note = loadoutAdd(box, 'p', 'loadout-note', '');
    note.textContent = why;
    return;
  }
  box.classList.remove('empty');
  box.querySelector('.loadout-note')?.remove();
  const plan = QwMfd.loadoutPlan(model.guns, loadout.points);
  const missiles = model.show === 'missiles';
  drawLoadoutStations(box, missiles ? { ...plan, guns: [] } : { ...plan, racks: [] });
  const foot = loadoutAdd(figure, 'p', 'read-line loadout-foot', '');
  const part = (cls, text) => { const s = document.createElement('span'); s.className = cls; s.textContent = text; foot.append(s); };
  if (missiles) {
    // The stream sends no missiles: the count is the fit, and it says so.
    part('lit', say('MSL {n} FIT', { n: plan.missiles }));
    part('', say('NOT A LIVE COUNT'));
    if (!plan.racks.length) part('warn', say('NO RACKS ON THIS SHIP'));
  } else {
    part('lit', say('{ready}/{n} RDY', { ready: model.ready, n: model.guns.length }));
    if (model.gimbalsLocked) part('', say('GIMBAL LOCK'));
    if (model.stagger) part('', say('STAGGER'));
    if (plan.unplaced.length) part('warn', say('NOT ON MODEL: {names}', { names: plan.unplaced.map(g => g.name).join(', ') }));
  }
  for (const c of model.counts || []) part(c.warn ? 'warn' : '', c.label + ' ' + c.value);
}
/* The station boxes: left of the ship for stations left of its centre line,
   right for the rest, each column spread so no two boxes overlap, numbered
   left to right across the ship as the jet numbers its stations. Laid out in
   the box's own pixels so the text keeps its size. */
function drawLoadoutStations(box, plan) {
  const W = Math.max(240, box.clientWidth || 480), H = Math.max(180, box.clientHeight || 360);
  const model = { x: W * .27, w: W * .46, y: 0, h: H };
  const stations = [...plan.guns, ...plan.racks].map(s => ({ ...s, hx: model.x + s.x * model.w, hy: model.y + s.y * model.h }))
    .sort((a, b) => a.hx - b.hx || a.hy - b.hy);
  stations.forEach((s, i) => { s.number = i + 1; });
  const svg = svgPart(box, 'svg', { class: 'loadout-stations', viewBox: `0 0 ${W} ${H}`, role: 'img',
    'aria-label': stations.map(s => `${s.number} ${s.name} ${s.kind === 'rack' ? s.total + ' missiles' : LOADOUT_STATE[s.state] || s.count}`).join(', ') });
  const bw = W * .25, gap = Math.max(8, H * .03);
  const columns = [stations.filter(s => s.x < .5), stations.filter(s => s.x >= .5)];
  columns.forEach((list, side) => {
    if (!list.length) return;
    const bh = Math.min(52, (H - gap * (list.length - 1)) / list.length);
    list.sort((a, b) => a.hy - b.hy);
    // Each box as near its station's height as the ones above it allow,
    // then the column pushed back up if it ran off the foot.
    let y = 0;
    for (const s of list) { s.by = Math.max(y, Math.min(H - bh, s.hy - bh / 2)); y = s.by + bh + gap; }
    const over = list.at(-1).by + bh - H;
    if (over > 0) for (let i = list.length - 1, floor = H; i >= 0; i--) { list[i].by = Math.min(list[i].by, floor - bh); floor = list[i].by - gap; }
    const bx = side ? W - bw - 2 : 2;
    for (const s of list) {
      const edge = side ? bx : bx + bw, mid = s.by + bh / 2;
      const cls = s.kind === 'rack' ? 'rack' : s.state;
      svgPart(svg, 'path', { class: 'leader ' + cls, d: `M${edge} ${mid}H${edge + (side ? -10 : 10)}L${s.hx} ${s.hy}` });
      svgPart(svg, 'path', { class: 'hardpoint ' + cls, d: `M${s.hx} ${s.hy - 5}l5 5-5 5-5-5z` });
      // MSL marks every missile where it hangs, not only its rack.
      for (const m of s.at || []) svgPart(svg, 'circle', { class: 'missile-dot', cx: model.x + m.x * model.w, cy: model.y + m.y * model.h, r: 2.6 });
      svgPart(svg, 'rect', { class: 'station ' + cls + (s.group ? ' group' : ''), x: bx, y: s.by, width: bw, height: bh, rx: 4 });
      const size = Math.min(15, bh * .34);
      // Sized to the box: Bahnschrift's capitals average about .6 em, so a
      // label longer than the box gets a smaller size before it gets cut.
      const text = (x, y, words, c, anchor = 'start', small = 1, room = Infinity) => {
        const at = Math.max(7, Math.min(size * small, room / Math.max(1, words.length * .6)));
        const t = svgPart(svg, 'text', { x, y, class: c, 'text-anchor': anchor, 'font-size': at.toFixed(1) }); t.textContent = words; };
      // The station's number sits over its box's corner, as the jet's do.
      text(side ? bx + bw - 2 : bx + 2, s.by - 2, String(s.number), 'sta-number', side ? 'end' : 'start', .75);
      const first = s.kind === 'rack'
        ? (s.missiles.length ? s.missiles.map(m => QwMfd.stationWord(m.name)).join('+') : say('EMPTY'))
        : QwMfd.stationWord(s.name);
      const second = s.kind === 'rack'
        ? (s.total ? s.total + '× ' : '') + (s.missiles.length ? 'S' + (s.size ?? '?') + ' · ' : '') + say('FIT')
        : [s.size ? 'S' + s.size : null, s.count ? s.count + ' ' + say('RDY') : say(LOADOUT_STATE[s.state] || ''), s.swapped ? say('BY SIZE') : null].filter(Boolean).join(' · ');
      text(bx + bw / 2, s.by + bh * .45, first, 'sta-name', 'middle', 1.05, bw - 10);
      if (bh > size * 2) text(bx + bw / 2, s.by + bh - size * .4, second, 'sta-state ' + cls, 'middle', .78, bw - 10);
    }
  });
}
function drawTarget(visible, live) {
  const figure = byId('target-view');
  const picture = visible ? QwMfd.targetPicture(live) : null;
  figure.hidden = !picture;
  drawModel(picture ? QwMfd.targetModel(picture, garagePictures()) : null);
  if (!picture) { targetShape = null; return; }
  figure.classList.toggle('hostile', picture.tone === 'hostile');
  figure.classList.toggle('likely', picture.likely);
  byId('target-note').textContent = picture.note;
  if (picture.src === targetShape) return;
  targetShape = picture.src;
  const shape = byId('target-shape'), render = byId('target-render');
  const still = () => targetShape === picture.src;
  const mask = url => {
    if (!still() || targetDrawn === url) return;
    targetDrawn = url;
    shape.style.setProperty('--shape', url);
    shape.hidden = modelled(); render.hidden = true;
  };
  const photo = src => {
    if (!still()) return;
    targetDrawn = src;
    if (render.getAttribute('src') !== src) render.src = src;
    shape.hidden = true; render.hidden = modelled();
  };
  const steps = QwMfd.targetSteps(picture, garagePictures());
  const loads = (src, shown, next) => {
    const probe = new Image();
    probe.onload = () => shown(src);
    probe.onerror = next;
    probe.src = src;
  };
  const renderOf = item => `/api/fleet/paints/${encodeURIComponent(item)}/render`;
  const attempt = index => {
    if (!still()) return;
    const step = steps[index] ?? 'mark', next = () => attempt(index + 1);
    if (step === 'mark') mask(TARGET_MARK);
    else if (step === 'silhouette') loads(picture.src, src => mask(`url("${src}")`), next);
    else if (step === 'stock') fetch(picture.paints)
      .then(r => r.ok ? r.json() : [])
      .then(paints => paints?.[0]?.item ? loads(renderOf(paints[0].item), photo, next) : next())
      .catch(next);
    else if (step.paint) loads(renderOf(step.paint), photo, next);
    else next();
  };
  attempt(0);
}
/* The Garage's picture choices, which it keeps in this same browser profile:
   the MFD frames and the overlay share one WebView2 folder and one origin.
   Read per lock rather than once, so a paint picked mid-session is used on
   the next lock. Empty in a browser that never opened the Garage. */
function garagePictures() {
  const garage = { style: 'paint', paints: {} };
  try {
    garage.style = localStorage.getItem('qw-ship-picture-style') === 'tint' ? 'tint' : 'paint';
    garage.paints = JSON.parse(localStorage.getItem('qw-ship-paints') || '{}') || {};
  } catch { }
  return garage;
}
function drawMap(visible, view, big) {
  const figure = byId('map');
  figure.hidden = !visible;
  figure.classList.toggle('big', !!big);
  if (!visible) return;
  const key = JSON.stringify(view);
  if (key === lastMap) return;
  lastMap = key;
  byId('map-note').textContent = view.note || '';
  const plot = byId('map-plot');
  plot.replaceChildren();
  if (!view.bodies) return;
  const add = (name, attrs, className) => {
    const node = document.createElementNS(svgns, name);
    for (const [key, value] of Object.entries(attrs)) node.setAttribute(key, value);
    if (className) node.setAttribute('class', className);
    plot.append(node);
    return node;
  };
  /* The orbital geometry stays true to the data, while the rings, axes and
     moving sweep let it read as an instrument at a glance rather than a tiny
     static star map. The sweep has no navigational meaning. */
  for (const radius of [.25, .5, .75]) add('circle', { cx: 0, cy: 0, r: radius }, 'radar-ring');
  add('line', { x1: -1.08, y1: 0, x2: 1.08, y2: 0 }, 'radar-axis');
  add('line', { x1: 0, y1: -1.08, x2: 0, y2: 1.08 }, 'radar-axis');
  drawSweep(add('g', {}, 'radar-sweep'));
  for (const radius of view.rings) add('circle', { cx: 0, cy: 0, r: radius }, 'orbit');
  // The whole plan, leg by leg, not just the next hop.
  const at = name => view.bodies.find(b => b.name === name);
  for (const leg of view.legs) {
    const a = at(leg.from), b = at(leg.to);
    if (a && b) add('line', { x1: a.x, y1: a.y, x2: b.x, y2: b.y }, 'leg');
  }
  add('circle', { cx: 0, cy: 0, r: .05 }, 'star');
  for (const body of view.bodies) {
    add('circle', { cx: body.x, cy: body.y, r: body.here || body.onRoute ? .06 : .035 },
      body.here ? 'body here' : body.next ? 'body target' : body.onRoute ? 'body stop' : 'body');
    if (body.here) add('circle', { cx: body.x, cy: body.y, r: .13 }, 'halo');
    if (body.focused) {
      add('rect', { x: body.x - .095, y: body.y - .095, width: .19, height: .19 }, 'radar-lock');
      add('circle', { cx: body.x, cy: body.y, r: .15 }, 'radar-lock-ring');
    }
  }
  // A lock deserves a name alongside the current body and next stop. The set
  // prevents the label from repeating when those happen to be one point.
  for (const body of [...new Set([at(view.here), at(view.next), at(view.focus)])]) {
    if (!body) continue;
    // Outer bodies land at the plot edge. Pull their caption inwards instead
    // of letting half a system name disappear beyond the viewport.
    const edge = body.x < -.72 ? 1 : body.x > .72 ? -1 : 0;
    const label = add('text', { x: body.x + edge * .08, y: body.y - .19,
      'text-anchor': edge > 0 ? 'start' : edge < 0 ? 'end' : 'middle' }, body.here ? 'name here' : 'name target');
    label.textContent = body.name;
  }
}
/* What just happened, in the strip rather than a footer of its own. It clears
   on the next render that has something else to say, so a message about a press
   never outlives the press. */
let notice = '';
function note(text) { notice = text; drawAction(QwMfd.actionLine(screen, { briefing, selected, armed, saved, finishing: !!finishArmed })); }
/* One rule for what is idle, asked by the face when it dims a button and by the
   input before it acts on one. */
function idleNow(scrollable) {
  return [...QwMfd.dormant(screen, { tasks: QwMfd.tasks(briefing).length, plan: !!briefing?.tripId && !briefingUnavailable, scrollable,
      paged: QwMfd.pageStep(screen, { extra, offset }, 1) !== null && QwMfd.pageLabel(screen, { extra, offset }) !== null }),
    ...(!hasDetails ? ['details'] : []), ...(screen === 'home' ? ['back'] : []),
    ...(briefingUnavailable || confirming ? ['confirm', 'plan-finish'] : [])];
}
function isIdle(commandId) {
  return idleNow(overflows(scroller())).includes(commandId);
}
function standDown() { armed = false; armedTask = null; finishArmed = null; lastRows = ''; }

/* Game actions from a page (1.2.80). The server resolves the key and presses
   it only while Star Citizen is in front. A button the game reads for itself
   on this Cougar is never used for one - a press there would do two things.
   An action with no key is dimmed and says so; MFD setup gives every such
   action a free key at once, with the pilot's yes (1.2.83). The 1.2.80
   "press again to bind" asked that question mid-flight, under the thumb. */
let gameOwned = new Map(), noKey = new Set();
async function refreshGameKeys() {
  try {
    const ids = QwMfd.pageGameActions();
    const response = await fetch('/api/game/actions?ids=' + encodeURIComponent(ids.join(',')), { signal: AbortSignal.timeout(8000) });
    if (!response.ok) return;
    // One the game runs for itself (1.3.54) is not dimmed for having no key.
    noKey = new Set((await response.json()).filter(a => !a.missing && !a.canPress && !a.game).map(a => a.id));
    drawLabels();
  } catch { /* without the list, no button is dimmed */ }
}
async function refreshGameButtons() {
  try {
    const response = await fetch('/api/mfd/game-buttons', { signal: AbortSignal.timeout(8000) });
    if (!response.ok) return;
    const all = await response.json();
    gameOwned = new Map((all[String(cougar ?? (panelId === 'right' ? 2 : 1))] || []).map(b => [b.button, b]));
    drawLabels();
  } catch { /* without the list, every button is treated as Quantum Wake's */ }
}
/* What the game made of a press, on the legend that was pressed (1.3.59):
   green with GAME when it ran, amber with its reason in a word when it said
   no. The line at the foot of the screen still says it in full; this is the
   answer where the pilot's eyes already are. */
const ANSWER_MS = 1400;
function answerOn(number, kind, word) {
  const button = face[number]?.button;
  if (!button) return;
  clearTimeout(button.answerTimer);
  button.classList.remove('answer-ok', 'answer-no');
  void button.offsetWidth; // restart the animation on a second press
  button.dataset.answer = word;
  button.classList.add('answer-' + kind);
  button.answerTimer = setTimeout(() => { button.classList.remove('answer-ok', 'answer-no'); delete button.dataset.answer; }, ANSWER_MS);
}
async function pressGame(id, number) {
  const owned = gameOwned.get(number);
  if (owned) { note(say('Button {number} is Star Citizen’s own: {action}. Free it in MFD setup.', { number, action: owned.label })); return; }
  const caption = QwMfd.caption('game:' + id, false) || id;
  try {
    const response = await fetch('/api/game/press', { method: 'POST', headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ id }), signal: AbortSignal.timeout(8000) });
    const result = await response.json();
    if (!response.ok) { note(result.message || say('The game has no such action.')); return; }
    if (result.route === 'game' && !result.sent) {
      answerOn(number, 'no', (result.word || say('refused')).toUpperCase());
      note(say('{caption}: the game said no. {why}', { caption, why: result.why || '' })); return;
    }
    if (result.sent) {
      if (result.route === 'game') answerOn(number, 'ok', say('GAME'));
      note(result.route === 'game' ? say('{caption}: done in the game', { caption }) : say('{caption}: sent {key}', { caption, key: result.key }));
      // The faces as pressed (QwMfd.shieldStep): what SHIELDS draws.
      const faces = QwMfd.shieldStep(shieldFaces, id);
      if (faces !== shieldFaces) { shieldFaces = faces; render(); }
      return;
    }
    if (result.needsKey) {
      noKey.add(id); drawLabels();
      // The game lists it but has never run one (1.4.21): two ways out.
      note(result.actionsOff
        ? say('{caption} has no key, and the game did not run it: Game Telemetry Actions looks off. Turn it on in the game, or give it a key in MFD setup.', { caption })
        : say('{caption} has no key in Star Citizen. MFD setup can give it a free one.', { caption }));
      return;
    }
    note(result.why ? say('Not sent: {why}.', { why: result.why }) : say('Not sent.'));
  } catch { note(say('The app did not answer.')); }
}
/* The centre of FLIGHT and POWER, and the picture on Target, Nav, Cargo
   and Fracture charge (1.2.98) and on Mission, Contract, Event, Money,
   Mining and Shopping (1.2.99) and on Ship and Session (1.2.100), redrawn
   only when what they say changes. */
let lastInstrument = '', pictured = false, morphFrom = { screen: null, kind: null };
/* The game's names for the guns WEAPONS lists (1.3.14), by the telemetry's
   entity name. Asked once for each loadout, and again every half minute
   while a gun is still unnamed: the server reads the game's catalogue for
   most of a minute after it starts, and answers nothing until then. Until
   a name comes, the gun's class is read as words. */
const WEAPON_NAMES_RETRY = 30000;
let weaponNames = {}, weaponNamesAsked = '', weaponNamesAt = 0;
async function askWeaponNames(wanted) {
  const key = wanted.join(',');
  if (!key) return;
  const now = Date.now();
  if (key === weaponNamesAsked && (wanted.every(w => weaponNames[w]) || now - weaponNamesAt < WEAPON_NAMES_RETRY)) return;
  weaponNamesAsked = key;
  weaponNamesAt = now;
  try {
    const response = await fetch('/api/mfd/weapons?cls=' + encodeURIComponent(key), { signal: AbortSignal.timeout(8000) });
    if (!response.ok) return;
    weaponNames = { ...weaponNames, ...(await response.json()) };
    render();
  } catch { /* the classes read as words will do */ }
}
/* The shield faces this frame raised, until Balance or another ship. Per
   frame, like the page it draws on: the other frame did not press them. */
let shieldFaces = QwMfd.shieldFaces(), shieldShip = null;
/* Whether FLIGHT is cruising, fighting or landing (1.4.16, QwMfd.flightStep).
   Stepped on every draw whatever the page, so a hit taken while Power was
   up still counts when the pilot turns back to Flight. The lock is the same
   one Follow the action reads: off the screen, never guessed. */
let flightMemory = QwMfd.flightIdle();
function drawInstrument(showing, visibleExtra) {
  const figure = byId('instrument');
  if (!figure) return;
  noteRange(visibleExtra.live);
  flightMemory = QwMfd.flightStep(flightMemory, { telemetry: visibleExtra.telemetry,
    locked: !!(visibleExtra.live?.enabled && visibleExtra.live?.status?.combat?.target), now: Date.now() });
  const ship = visibleExtra.telemetry?.values?.['vehicle.state.class_name'] || null;
  if (ship && ship !== shieldShip) { if (shieldShip) shieldFaces = QwMfd.shieldFaces(); shieldShip = ship; }
  if (['weapons', 'loadout', 'missiles'].includes(showing)) askWeaponNames(QwMfd.weaponNamesWanted(visibleExtra.telemetry));
  // One model for the two stores pages, so stepping between them is instant.
  if (showing !== 'loadout' && showing !== 'missiles') dropLoadout();
  const model = QwMfd.instrument(showing, visibleExtra.telemetry, weaponNames, flightMemory)
    || QwMfd.pageInstrument(showing, { state, briefing, live: visibleExtra.live, map: radarPlan, now: Date.now(), trail: rangeTrail, extra: visibleExtra });
  // The power screen's pips (1.3.53) ride on POWER with or without
  // telemetry: they are read off the screen, not sent.
  if (showing === 'power' && model && (model.kind === 'power' || model.message)) model.pips = QwMfd.powerPips(visibleExtra.live, Date.now());
  figure.hidden = !model;
  // FLIGHT and POWER keep their own layout; any other page with a picture
  // leads with it and keeps only its headline under it (QwMfd.readingView).
  pictured = !!model && !['flight', 'power', 'shields', 'weapons', 'loadout', 'body', 'quantum'].includes(model.kind) && !model.message;
  byId('mfd').classList.toggle('pictured', pictured);
  // Buttons on this page the game also reads: said once, with the way out.
  // BODY's switches are blank, so none of them is the game's to mention (1.2.125).
  const owned = model && model.kind !== 'body' ? osbs.filter(n => String(QwMfd.resolveCommand(bindings[n], showing) || '').startsWith('game:') && gameOwned.get(n)).length : 0;
  if (model?.kind === 'loadout') mountLoadoutFor(model.ship);
  const key = JSON.stringify([model, owned, model?.kind === 'shields' ? shieldFaces : null, model?.kind === 'loadout' ? loadout?.version : null]);
  if (key === lastInstrument) return;
  lastInstrument = key;
  figure.replaceChildren();
  if (!model) return;
  figure.className = model.kind || 'message';
  /* FLIGHT turning into BODY and back (1.2.124) is the same page changing
     what it shows, so it fades across rather than cutting: the pilot should
     see it happen, not wonder whether a button was pressed. */
  const kind = model.kind || 'message';
  const morph = morphFrom.screen === showing && morphFrom.kind && morphFrom.kind !== kind && [morphFrom.kind, kind].includes('body');
  morphFrom = { screen: showing, kind };
  if (morph && !window.matchMedia?.('(prefers-reduced-motion: reduce)')?.matches)
    figure.animate?.([{ opacity: 0, transform: 'scale(.96)', filter: 'blur(2px)' }, { opacity: 1, transform: 'none', filter: 'none' }], { duration: 380, easing: 'ease-out' });
  const add = (parent, tag, cls, text) => {
    const node = document.createElement(tag);
    if (cls) node.className = cls;
    if (text !== undefined) node.textContent = text;
    parent.append(node);
    return node;
  };
  // One short line: the instruments need the room.
  if (owned) add(figure, 'p', 'instrument-owned', sayn(owned,
    '{count} amber button is Star Citizen’s own · free it in MFD setup',
    '{count} amber buttons are Star Citizen’s own · free them in MFD setup', { count: owned }));
  if (model.message) { add(figure, 'p', 'instrument-message', model.message); drawPipLine(figure, model.pips); return; }
  if (model.kind === 'flight') {
    const head = add(figure, 'div', 'instrument-status');
    add(head, 'span', 'state', model.status);
    for (const m of model.modes || []) add(head, 'span', 'mode', m);
    for (const w of model.warnings) add(head, 'span', 'warning', w);
    drawFlightInstruments(figure, model);
    drawQuantumLine(figure, model);
    return;
  }
  if (model.kind === 'shields') { drawShieldInstruments(figure, model, shieldFaces); drawShieldLine(figure, model); return; }
  if (model.kind === 'weapons') { drawWeaponInstruments(figure, model); return; }
  if (model.kind === 'loadout') { drawLoadout(figure, model); return; }
  if (model.kind === 'body') {
    const head = add(figure, 'div', 'instrument-status');
    add(head, 'span', 'state', model.status);
    for (const w of model.warnings) add(head, 'span', 'warning', w);
    drawBodyInstruments(figure, model);
    return;
  }
  if (model.kind === 'target') { drawTargetInstruments(figure, model); return; }
  if (model.kind === 'quantum') { drawQuantumInstruments(figure, model); return; }
  if (model.kind === 'route') { drawRouteInstruments(figure, model); return; }
  if (model.kind === 'cargo') { drawCargoInstruments(figure, model); return; }
  if (model.kind === 'charge') { drawChargeInstruments(figure, model); return; }
  if (model.kind === 'mission') { drawMissionInstruments(figure, model); return; }
  if (model.kind === 'contract') { drawContractInstruments(figure, model); return; }
  if (model.kind === 'event') { drawEventInstruments(figure, model); return; }
  if (model.kind === 'money') { drawMoneyInstruments(figure, model); return; }
  if (model.kind === 'mine') { drawMineInstruments(figure, model); return; }
  if (model.kind === 'lists') { drawListInstruments(figure, model); return; }
  if (model.kind === 'ship') { drawShipInstruments(figure, model); return; }
  if (model.kind === 'session') { drawSessionInstruments(figure, model); return; }
  drawPowerInstruments(figure, model);
  drawPipLine(figure, model.pips);
  drawHullLine(figure, model);
  const lamps = add(figure, 'div', 'lamps');
  for (const l of model.lamps) add(lamps, 'span', 'lamp ' + l.state + (l.flash ? ' flash' : ''), l.label);
  // No gun row on POWER in 1.3 (1.3.43): the WEAPONS page lists every gun.
  if (model.off) add(figure, 'p', 'instrument-off', model.off);
}

/* The drawn instruments live in mfd-draw.js (1.2.113), shared with the
   dashboard's Instruments card. */
const { drawPipLine, drawQuantumLine, drawHullLine, drawShieldLine, svgPart, dialPoint, dialArc, drawDial, drawFlightInstruments, drawShieldInstruments, drawRing, drawPowerInstruments, drawWeaponInstruments, drawBodyInstruments } = QwMfdDraw;

/* Target's range, as the panel read it over the last few seconds, for the
   closing/opening figure (QwMfd.closure). Started again whenever the lock
   is a different ship, so one target's range is never set against another's. */
let rangeTrail = [], rangeOf = '';
function noteRange(live) {
  const target = live?.enabled ? live.status?.combat?.target : null;
  const who = target ? [target.name, target.stance, target.candidates?.[0]?.name].join('|') : '';
  if (who !== rangeOf || !Number.isFinite(target?.rangeKm)) { rangeOf = who; rangeTrail = []; }
  if (!target || !Number.isFinite(target.rangeKm)) return;
  const now = Date.now();
  if (rangeTrail[rangeTrail.length - 1]?.km !== target.rangeKm) rangeTrail.push({ at: now, km: target.rangeKm });
  rangeTrail = rangeTrail.filter(p => now - p.at < 8000);
}

const stanceWord = { hostile: 'HOSTILE', friendly: 'FRIENDLY', neutral: 'NEUTRAL' };
function drawTargetInstruments(figure, m) {
  const tone = m.stance || 'unknown';
  const svg = svgPart(figure, 'svg', { viewBox: '0 0 400 150', class: 'instruments target ' + tone, role: 'img',
    'aria-label': [m.rangeKm != null ? say('Range {km} km', { km: m.rangeKm.toFixed(2) }) : say('Range not read'),
      m.closure ? say(m.closure.dir.toUpperCase()) : null, m.hull ? say('Hull looks {state}', { state: say(m.hull.toUpperCase()) }) : null,
      ...m.signature.map(x => `${x.label} ${x.value}`)].filter(Boolean).join(', ') });

  // Range: a dial to 10 km on a log scale, the needle in the stance's colour.
  const ticks = [[0, '0'], [QwMfd.rangeAt(.5)], [QwMfd.rangeAt(1), '1'], [QwMfd.rangeAt(2), '2'], [QwMfd.rangeAt(5), '5'], [1, '10']];
  drawDial(svg, { cx: 78, cy: 84, r: 54, ratio: m.rangeKm == null ? 0 : QwMfd.rangeAt(m.rangeKm),
    value: m.rangeKm == null ? '—' : m.rangeKm < 10 ? m.rangeKm.toFixed(2) : m.rangeKm.toFixed(0), unit: 'km', label: say('RANGE'), ticks,
    warn: m.stance === 'hostile' && m.rangeKm != null && m.rangeKm < 1 });
  if (m.closure) {
    const arrow = m.closure.dir === 'closing' ? '▼' : m.closure.dir === 'opening' ? '▲' : '◆';
    svgPart(svg, 'text', { x: 78, y: 148, class: 'caption ' + (m.closure.dir === 'closing' ? 'lit' : ''), 'text-anchor': 'middle' },
      m.closure.dir === 'holding' ? `${arrow} ${say('HOLDING')}` : `${arrow} ${say(m.closure.dir.toUpperCase())} ${m.closure.rate} m/s`);
  }

  // Stance and hull, as lamps: which one is lit is the reading.
  const x0 = 162;
  svgPart(svg, 'text', { x: x0, y: 22, class: 'caption' }, say('STANCE'));
  svgPart(svg, 'rect', { x: x0, y: 30, width: 112, height: 24, class: 'chip ' + tone });
  svgPart(svg, 'text', { x: x0 + 56, y: 47, class: 'mid chip-text', 'text-anchor': 'middle' }, m.stance ? say(stanceWord[m.stance]) : say('NOT READ'));
  svgPart(svg, 'text', { x: x0, y: 78, class: 'caption' }, say('HULL · LOOKS'));
  ['sound', 'damaged', 'critical'].forEach((state, i) => {
    svgPart(svg, 'rect', { x: x0 + i * 38, y: 86, width: 34, height: 12, class: 'seg ' + state + (m.hull === state ? ' on' : '') });
  });
  svgPart(svg, 'text', { x: x0, y: 116, class: 'scale' }, m.hull ? say(m.hull.toUpperCase()) : say('NOT READ'));
  svgPart(svg, 'text', { x: x0, y: 142, class: 'mid' }, m.disabled ? say('STOPPED') : m.speedMs != null ? `${Math.round(m.speedMs)} m/s` : '—');

  // Signatures: three figures stacked, the way the game's panel lists them.
  m.signature.forEach((sig, i) => {
    const y = 30 + i * 40;
    svgPart(svg, 'text', { x: 300, y, class: 'caption' }, sig.label);
    svgPart(svg, 'text', { x: 392, y: y + 18, class: 'mid', 'text-anchor': 'end' }, sig.value);
    svgPart(svg, 'line', { x1: 300, y1: y + 25, x2: 392, y2: y + 25, class: 'tick' });
  });
}

function drawRouteInstruments(figure, m) {
  const svg = svgPart(figure, 'svg', { viewBox: '0 0 400 104', class: 'instruments route' + (m.travelling ? ' travelling' : ''), role: 'img',
    'aria-label': [m.travelling ? say('In quantum to {place}', { place: m.destination || say('Destination not identified') }) : null,
      m.nodes.map(n => n.name || say('Location not yet identified')).join(' → '),
      m.gm != null ? `${m.gm.toFixed(1)} Gm` : null].filter(Boolean).join(', ') });

  // Head line: the mode and the whole distance.
  svgPart(svg, 'text', { x: 0, y: 16, class: m.travelling ? 'caption lit' : 'caption' }, m.travelling ? say('QUANTUM') : say('ROUTE'));
  if (m.gm != null) svgPart(svg, 'text', { x: 400, y: 16, class: 'mid', 'text-anchor': 'end' }, `${m.gm >= 100 ? m.gm.toFixed(0) : m.gm.toFixed(1)} Gm`);

  // The track: nodes spaced by gigametres where the map knows them, evenly
  // where it does not, never closer than a label needs.
  const left = 14, right = 386, y = 44;
  const total = m.nodes.reduce((t, n) => t + (n.gm || 0), 0);
  const count = m.nodes.length;
  let xs = m.nodes.map((n, i) => count < 2 ? left : total > 0 ? null : left + (right - left) * i / (count - 1));
  if (total > 0) {
    let run = 0;
    const raw = m.nodes.map(n => (run += n.gm || 0) / total);
    const gap = Math.min(.18, 1 / Math.max(1, count - 1));
    for (let i = 1; i < raw.length; i++) raw[i] = Math.max(raw[i], raw[i - 1] + gap);
    const top = raw[raw.length - 1] || 1;
    xs = raw.map(r => left + (right - left) * r / top);
  }
  if (count > 1) svgPart(svg, 'line', { x1: xs[0], y1: y, x2: xs[count - 1], y2: y, class: m.travelling ? 'track quantum' : 'track' });
  m.nodes.forEach((n, i) => {
    const x = xs[i];
    if (i === 0) svgPart(svg, 'path', { d: `M${x} ${y - 9}l7 15h-14z`, class: 'craft' });
    else svgPart(svg, 'circle', { cx: x, cy: y, r: i === 1 ? 6 : 4.5, class: i === 1 ? 'node next' : 'node' });
    if (i > 0 && n.gm != null) svgPart(svg, 'text', { x: (xs[i - 1] + x) / 2, y: y - 10, class: 'scale', 'text-anchor': 'middle' },
      n.gm >= 10 ? n.gm.toFixed(0) : n.gm.toFixed(1));
    // Names alternate under and over the line so neighbours do not collide.
    const anchor = i === 0 ? 'start' : i === count - 1 ? 'end' : 'middle';
    svgPart(svg, 'text', { x, y: i % 2 ? y + 24 : y + 38, class: i === 1 ? 'mid lit' : 'scale', 'text-anchor': anchor },
      fitLabel(n.name || say('Unknown'), count > 3 ? 12 : 18));
  });
  if (m.more) svgPart(svg, 'text', { x: right, y: y - 22, class: 'scale', 'text-anchor': 'end' }, say('+{count} more', { count: m.more }));

  // Foot: what the line is, and how sure the logs are of where you are.
  svgPart(svg, 'text', { x: 0, y: 102, class: 'scale' }, m.direct ? say('Direct line between bodies, not the route flown')
    : say('No distance: a body on the way is not identified'));
  svgPart(svg, 'text', { x: 340, y: 102, class: 'scale', 'text-anchor': 'end' }, say('FIX'));
  for (let i = 0; i < 3; i++) svgPart(svg, 'rect', { x: 348 + i * 18, y: 92, width: 14, height: 10, class: 'seg' + (i < m.confidence ? ' on fix' : '') });
}
const fitLabel = (text, max) => text.length > max ? text.slice(0, max - 1) + '…' : text;
/* A name over two lines at a word break, the second cut if it must be. */
function wrapLabel(text, max) {
  if (text.length <= max) return [text];
  const cut = text.lastIndexOf(' ', max);
  if (cut <= 0) return [fitLabel(text, max)];
  return [text.slice(0, cut), fitLabel(text.slice(cut + 1), max)];
}

/* QUANTUM (1.4.65): "a source to destination window with a bar between and
   a timer you can see" (Nicolas, 2026-12-29). Two windows, the ship on a bar
   between them where the distance covered puts it, and the clock as the
   largest thing on the glass. Before a jump the bar is the spool and the
   calibration; after one, how it ended. */
function drawQuantumInstruments(figure, m) {
  const placeName = (name, system) => name || (system ? say('Open space · {system}', { system }) : say('Open space'));
  const from = m.phase === 'idle' ? m.last?.from : m.from;
  const to = m.phase === 'idle' ? m.last?.to : m.to;
  const svg = svgPart(figure, 'svg', { viewBox: `0 0 400 ${m.phase === 'idle' ? 190 : 244}`, class: 'instruments quantum ' + m.phase, role: 'img',
    'aria-label': [m.phase === 'travelling' ? say('In quantum from {from} to {to}', { from: placeName(m.from, m.system), to: m.to || say('a destination the game did not name') }) : null,
      m.eta ? say('{t} to go', { t: m.eta }) : null, m.left].filter(Boolean).join(', ') || say('Quantum drive {state}', { state: m.drive }) });

  // The two windows: where the jump began, where it goes.
  // Two lines for a long name: "People's Service Station Theta" is the
  // place most jumps in Nyx go, and cut to one line it lost the station.
  const pane = (x, caption, name, sub, lit) => {
    svgPart(svg, 'rect', { x, y: 4, width: 172, height: 72, rx: 3, class: 'cell window' + (lit ? ' lit' : '') });
    svgPart(svg, 'text', { x: x + 10, y: 20, class: 'caption' + (lit ? ' lit' : '') }, caption);
    const lines = wrapLabel(name, 19);
    lines.forEach((line, i) => svgPart(svg, 'text', { x: x + 10, y: 40 + i * 17, class: 'mid' }, line));
    if (sub && lines.length < 2) svgPart(svg, 'text', { x: x + 10, y: 66, class: 'scale' }, fitLabel(sub, 30));
  };
  const idle = m.phase === 'idle';
  pane(0, idle ? say('LAST FROM') : say('FROM'), from === undefined ? '—' : placeName(from, idle ? null : m.system), !idle && m.from && m.system ? m.system : null, false);
  pane(228, idle ? say('LAST TO') : say('TO'), to || (idle && !m.last ? '—' : say('Not named')), null, !idle);
  svgPart(svg, 'path', { d: 'M184 40h26M203 33l7 7-7 7', class: 'needle' + (idle ? ' dim' : '') });

  // The bar: the distance covered, the ship where that puts it.
  const x0 = 14, x1 = 386, y = 112;
  if (m.phase === 'aligning') {
    [[say('SPOOL'), m.spool, 100], [say('CAL'), m.calibration, 128]].forEach(([label, p, at]) => {
      svgPart(svg, 'text', { x: 0, y: at + 4, class: 'caption' }, label);
      svgPart(svg, 'line', { x1: 60, y1: at, x2: 340, y2: at, class: 'track' });
      if (p > 0) svgPart(svg, 'line', { x1: 60, y1: at, x2: 60 + 280 * p / 100, y2: at, class: 'arc' });
      svgPart(svg, 'text', { x: 400, y: at + 5, class: 'mid', 'text-anchor': 'end' }, `${p}%`);
    });
  } else if (!idle) {
    svgPart(svg, 'line', { x1: x0, y1: y, x2: x1, y2: y, class: 'track' + (m.phase === 'travelling' ? ' quantum' : '') });
    const p = m.progress;
    if (p != null) {
      const x = x0 + (x1 - x0) * p;
      if (p > 0) svgPart(svg, 'line', { x1: x0, y1: y, x2: x, y2: y, class: 'arc' });
      svgPart(svg, 'path', { d: `M${x + 9} ${y}l-14 -8v16z`, class: 'craft' });
      if (m.left) svgPart(svg, 'text', { x: Math.min(Math.max(x, 60), 340), y: y - 14, class: 'scale', 'text-anchor': 'middle' }, say('{d} left', { d: m.left }));
    }
    svgPart(svg, 'circle', { cx: x0, cy: y, r: 5, class: 'node' });
    svgPart(svg, 'circle', { cx: x1, cy: y, r: 6, class: 'node next' });
    if (m.total) svgPart(svg, 'text', { x: x1, y: y + 22, class: 'scale', 'text-anchor': 'end' }, m.total);
    if (p != null) svgPart(svg, 'text', { x: x0, y: y + 22, class: 'scale' }, `${Math.round(p * 100)}%`);
  }

  // The clock, as large as the glass allows.
  const [big, line] = m.phase === 'travelling' ? [m.eta || '—', m.eta ? say('ETA') : say('ETA NOT SENT')]
    : m.phase === 'aligning' ? [say('ALIGNING'), say('Hold steady on the destination')]
    : m.phase === 'arrived' ? [say('ARRIVED'), m.took ? say('Jump took {t}', { t: m.took }) : '']
    : m.phase === 'stopped' ? [say('STOPPED SHORT'), m.took ? say('Out of quantum after {t}', { t: m.took }) : '']
    : [say('QT {state}', { state: m.drive }), m.last ? say('No jump in progress') : say('No jump yet this session')];
  svgPart(svg, 'text', { x: 200, y: idle ? 150 : 204, class: 'clock ' + m.phase, 'text-anchor': 'middle' }, big);
  svgPart(svg, 'text', { x: 200, y: idle ? 176 : 232, class: 'caption' + (m.phase === 'travelling' ? ' lit' : ''), 'text-anchor': 'middle' }, line);
}

function drawCargoInstruments(figure, m) {
  const svg = svgPart(figure, 'svg', { viewBox: '0 0 400 124', class: 'instruments cargo', role: 'img',
    'aria-label': [...m.stops.map(st => `${st.place} ${st.scu} SCU${st.unmeasured ? ' + ' + st.unmeasured : ''}`),
      m.bought != null ? say('{bought} SCU bought · {sold} SCU sold', { bought: m.bought, sold: m.sold }) : null].filter(Boolean).join(', ') });

  // Planned per stop: one column each, height by SCU; a stop whose load has
  // no SCU figure is drawn hatched with a question mark, not as zero.
  svgPart(svg, 'text', { x: 0, y: 14, class: 'caption' }, say('PLANNED LOAD · PER STOP'));
  const base = 104, tall = 76, width = 236;
  const most = Math.max(1, ...m.stops.map(st => st.scu));
  const slot = width / Math.max(1, m.stops.length);
  if (!m.stops.length) svgPart(svg, 'text', { x: width / 2, y: 66, class: 'scale', 'text-anchor': 'middle' }, say('No load or purchase planned'));
  m.stops.forEach((st, i) => {
    const x = i * slot + slot * .18, w = slot * .64;
    const h = st.scu ? Math.max(4, tall * st.scu / most) : 0;
    svgPart(svg, 'rect', { x, y: base - tall, width: w, height: tall, class: 'tape' });
    if (h) svgPart(svg, 'rect', { x, y: base - h, width: w, height: h, class: 'fill' });
    else svgPart(svg, 'rect', { x, y: base - tall, width: w, height: tall, class: 'hatch' });
    svgPart(svg, 'text', { x: x + w / 2, y: base - Math.max(h, st.scu ? 0 : tall / 2) - 5, class: 'mid', 'text-anchor': 'middle' },
      st.scu ? String(st.scu) + (st.unmeasured ? '+?' : '') : '?');
    svgPart(svg, 'text', { x: x + w / 2, y: base + 16, class: 'scale', 'text-anchor': 'middle' }, fitLabel(st.place, Math.max(5, Math.floor(slot / 7))));
  });
  if (m.more) svgPart(svg, 'text', { x: width, y: 14, class: 'scale', 'text-anchor': 'end' }, say('+{count} more', { count: m.more }));

  // This session at the counters: bought against sold, one scale.
  const x0 = 262, bw = 138;
  svgPart(svg, 'text', { x: x0, y: 14, class: 'caption' }, say('COUNTERS · SESSION'));
  if (m.bought == null) {
    svgPart(svg, 'text', { x: x0, y: 60, class: 'scale' }, say('No counter used yet'));
  } else {
    const top = Math.max(1, m.bought, m.sold);
    [[say('BOUGHT'), m.bought, 'fill'], [say('SOLD'), m.sold, 'fill sold']].forEach(([label, value, cls], i) => {
      const y = 34 + i * 40;
      svgPart(svg, 'text', { x: x0, y, class: 'scale' }, label);
      svgPart(svg, 'text', { x: x0 + bw, y, class: 'mid', 'text-anchor': 'end' }, `${value} SCU`);
      svgPart(svg, 'rect', { x: x0, y: y + 6, width: bw, height: 10, class: 'tape' });
      if (value) svgPart(svg, 'rect', { x: x0, y: y + 6, width: Math.max(2, bw * value / top), height: 10, class: cls });
    });
  }
  // "Never the hold" is the page's own qualifier row, kept under the
  // headline in every view, so the picture does not say it a second time.
}

function drawChargeInstruments(figure, m) {
  const svg = svgPart(figure, 'svg', { viewBox: '0 0 400 140', class: 'instruments charge ' + m.zone, role: 'img',
    'aria-label': [say({ below: 'CHARGING', in: 'IN THE WINDOW', above: 'OVERCHARGE' }[m.zone]), `${Math.round(m.fill * 100)}%`,
      say('{count} cracked', { count: m.cracked })].join(', ') });

  // The crack, as a ring that fills.
  drawRing(svg, { cx: 70, cy: 70, r: 50, ratio: m.fill, value: `${Math.round(m.fill * 100)}%`, label: say('CRACK'), warn: m.zone === 'above' });

  /* Where the charge stands against the laser's window: the reader knows
     under, in or over, and how many bars under - not where the window sits
     on the game's bar - so the three zones are drawn even and the lit one
     is the reading. */
  const x0 = 150, w = 250, zone = w / 3;
  [['below', say('UNDER')], ['in', say('WINDOW')], ['above', say('OVER')]].forEach(([id, label], i) => {
    svgPart(svg, 'rect', { x: x0 + i * zone + 2, y: 34, width: zone - 4, height: 34, class: 'zone ' + id + (m.zone === id ? ' on' : '') });
    svgPart(svg, 'text', { x: x0 + i * zone + zone / 2, y: 56, class: 'mid zone-text' + (m.zone === id ? ' on' : ''), 'text-anchor': 'middle' }, label);
  });
  svgPart(svg, 'text', { x: x0, y: 22, class: 'caption' }, say('CHARGE'));
  // What to do about it is the headline under the picture, not said twice.

  // Rocks cracked this session, one pip each up to twenty.
  svgPart(svg, 'text', { x: x0, y: 98, class: 'caption' }, say('CRACKED · {count}', { count: m.cracked }));
  for (let i = 0; i < Math.min(20, m.cracked); i++) svgPart(svg, 'rect', { x: x0 + i * 12.4, y: 106, width: 9, height: 9, class: 'seg on pip' });
}

/* Mission, Contract, Event, Money, Mining and Shopping pictures (1.2.99). */
function drawMissionInstruments(figure, m) {
  const svg = svgPart(figure, 'svg', { viewBox: '0 0 400 128', class: 'instruments mission', role: 'img',
    'aria-label': [m.objectives ? say('{done} of {count} objectives done', m.objectives) : null,
      m.stopCount ? say('Stop {at} of {count}', { at: Math.min(m.stopAt, m.stopCount), count: m.stopCount }) : null,
      m.reward != null ? aUECText(m.reward) : null].filter(Boolean).join(', ') });

  // Objectives as a ring when the journal counts them; otherwise the stops.
  const ring = m.objectives || (m.stopCount ? { done: m.stopsDone, count: m.stopCount } : null);
  if (ring) drawRing(svg, { cx: 52, cy: 54, r: 38, ratio: ring.count ? ring.done / ring.count : 0, value: `${ring.done}/${ring.count}`,
    label: m.objectives ? say('OBJECTIVES') : say('STOPS') });

  // The plan's stops along a line: done ones dim, the next one lit.
  const x0 = 124, x1 = 392, y = 40;
  if (m.stops.length) {
    svgPart(svg, 'text', { x: x0, y: 12, class: 'caption' }, say('STOP {at} OF {count}', { at: Math.min(m.stopAt, m.stopCount), count: m.stopCount }));
    const step = m.stops.length > 1 ? (x1 - x0) / (m.stops.length - 1) : 0;
    if (m.stops.length > 1) svgPart(svg, 'line', { x1: x0, y1: y, x2: x1, y2: y, class: 'track thin' });
    m.stops.forEach((st, i) => {
      const x = x0 + step * i;
      if (st.done && i > 0) svgPart(svg, 'line', { x1: x - step, y1: y, x2: x, y2: y, class: 'track done' });
      svgPart(svg, 'circle', { cx: x, cy: y, r: st.next ? 7 : 5, class: st.next ? 'node next' : st.done ? 'node done' : 'node' });
      if (st.next) svgPart(svg, 'text', { x: Math.min(Math.max(x, x0 + 40), x1 - 40), y: y + 26, class: 'mid lit', 'text-anchor': 'middle' }, fitLabel(st.place, 20));
    });
    if (m.more) svgPart(svg, 'text', { x: x1, y: 12, class: 'scale', 'text-anchor': 'end' }, say('+{count} more', { count: m.more }));
  }
  // Reward and time on it, as figures along the foot.
  if (m.reward != null) {
    svgPart(svg, 'text', { x: x0, y: 98, class: 'caption' }, say('REWARD'));
    svgPart(svg, 'text', { x: x0, y: 120, class: 'mid lit' }, aUECText(m.reward));
  }
  if (m.activeFor) {
    svgPart(svg, 'text', { x: x1, y: 98, class: 'caption', 'text-anchor': 'end' }, say('ON IT FOR'));
    svgPart(svg, 'text', { x: x1, y: 120, class: 'mid', 'text-anchor': 'end' }, m.activeFor);
  }
}
const aUECText = n => `${Math.round(Number(n) || 0).toLocaleString()} aUEC`;

function drawContractInstruments(figure, m) {
  const svg = svgPart(figure, 'svg', { viewBox: '0 0 400 84', class: 'instruments contract', role: 'img',
    'aria-label': [m.count ? say('{done} of {count} done', { done: m.done, count: m.count }) : say('No objective steps'),
      m.taken, m.open > 1 ? say('{count} more', { count: m.open - 1 }) : null].filter(Boolean).join(', ') });
  // One segment per objective step the journal counted, lit as each is done.
  svgPart(svg, 'text', { x: 0, y: 12, class: 'caption' }, say('OBJECTIVES'));
  if (m.count) {
    const gap = 4, w = (400 - gap * (m.count - 1)) / m.count;
    for (let i = 0; i < m.count; i++) svgPart(svg, 'rect', { x: i * (w + gap), y: 20, width: w, height: 18, class: 'seg' + (i < m.done ? ' on pip' : '') });
    svgPart(svg, 'text', { x: 400, y: 12, class: 'mid', 'text-anchor': 'end' }, `${m.done}/${m.count}`);
  } else {
    svgPart(svg, 'text', { x: 0, y: 34, class: 'scale' }, say('The journal reported no objective steps for this one'));
  }
  if (m.taken) {
    svgPart(svg, 'text', { x: 0, y: 62, class: 'caption' }, say('TAKEN'));
    svgPart(svg, 'text', { x: 0, y: 80, class: 'mid' }, say('{time} ago', { time: m.taken }));
  }
  if (m.open > 1) {
    svgPart(svg, 'text', { x: 400, y: 62, class: 'caption', 'text-anchor': 'end' }, say('ALSO OPEN'));
    for (let i = 0; i < Math.min(8, m.open - 1); i++) svgPart(svg, 'rect', { x: 390 - i * 14, y: 70, width: 10, height: 10, class: 'seg on pip' });
  }
}

function drawEventInstruments(figure, m) {
  const svg = svgPart(figure, 'svg', { viewBox: `0 0 400 ${30 + m.bars.length * 44}`, class: 'instruments event', role: 'img',
    'aria-label': m.bars.map(b => `${b.name} ${b.points.toLocaleString()} ${say('pts')}`).join(', ') });
  svgPart(svg, 'text', { x: 0, y: 12, class: 'caption' }, say('POINTS · FLOOR FROM YOUR LOGBOOK'));
  m.bars.forEach((b, i) => {
    const y = 34 + i * 44, main = i === 0, h = main ? 14 : 8;
    svgPart(svg, 'text', { x: 0, y: y - 4, class: main ? 'scale lit-scale' : 'scale' }, fitLabel(b.name, 30));
    svgPart(svg, 'text', { x: 400, y: y - 4, class: main ? 'mid' : 'scale', 'text-anchor': 'end' },
      b.next != null ? `${b.points.toLocaleString()} / ${b.next.toLocaleString()}` : `${b.points.toLocaleString()} · ${say('ALL TIERS')}`);
    svgPart(svg, 'rect', { x: 0, y, width: 400, height: h, class: 'tape' });
    const w = 400 * Math.min(1, b.points / b.top);
    if (w > .5) svgPart(svg, 'rect', { x: 0, y, width: w, height: h, class: 'fill' });
    // A tick at every tier, and its number under the main bar.
    b.tiers.forEach((tier, t) => {
      const x = 400 * tier / b.top;
      svgPart(svg, 'line', { x1: x, y1: y - 2, x2: x, y2: y + h + 2, class: t < b.reached ? 'tick reached' : 'tick' });
      if (main && b.tiers.length <= 12) svgPart(svg, 'text', { x: Math.min(394, x), y: y + h + 12, class: 'scale', 'text-anchor': 'middle' }, String(t + 1));
    });
  });
}

function drawMoneyInstruments(figure, m) {
  const svg = svgPart(figure, 'svg', { viewBox: '0 0 400 132', class: 'instruments money', role: 'img',
    'aria-label': [m.cash ? `${say('Cash on hand')} ${aUECText(m.cash.amount)}${m.cash.estimate ? ' ' + say('estimate') : ''}` : null,
      m.perHour ? say('{amount} per hour', { amount: aUECText(m.perHour) }) : null].filter(Boolean).join(', ') });

  // Cash and rate, the two figures a pilot at a kiosk wants.
  svgPart(svg, 'text', { x: 0, y: 12, class: 'caption' }, m.cash?.estimate ? say('CASH · ESTIMATE') : say('CASH ON HAND'));
  svgPart(svg, 'text', { x: 0, y: 36, class: m.cash ? 'big-ish' : 'mid' }, m.cash ? Math.round(m.cash.amount).toLocaleString() : say('No reading yet'));
  svgPart(svg, 'text', { x: 400, y: 12, class: 'caption', 'text-anchor': 'end' }, say('PER HOUR'));
  svgPart(svg, 'text', { x: 400, y: 36, class: 'mid', 'text-anchor': 'end' }, m.perHour ? Math.round(m.perHour).toLocaleString() : '—');

  // Fourteen days of priced moves: in up from the line, out down from it.
  const base = 86, half = 30, slot = 400 / m.days.length;
  const most = Math.max(1, ...m.days.map(d => Math.max(d.in, d.out)));
  svgPart(svg, 'line', { x1: 0, y1: base, x2: 400, y2: base, class: 'tick' });
  m.days.forEach((d, i) => {
    const x = i * slot + slot * .2, w = slot * .6;
    if (d.in) svgPart(svg, 'rect', { x, y: base - half * d.in / most, width: w, height: Math.max(1, half * d.in / most), class: 'fill sold' });
    if (d.out) svgPart(svg, 'rect', { x, y: base, width: w, height: Math.max(1, half * d.out / most), class: 'fill warn' });
    if (i % 2 === (m.days.length - 1) % 2) svgPart(svg, 'text', { x: x + w / 2, y: 130, class: 'scale', 'text-anchor': 'middle' }, d.label);
  });
  svgPart(svg, 'text', { x: 0, y: base - half - 4, class: 'scale' }, m.priced ? say('14 DAYS · PRICED IN THE LOGS · IN ↑ OUT ↓') : say('Reading the ledger…'));
}

function drawMineInstruments(figure, m) {
  const row = 46;
  const svg = svgPart(figure, 'svg', { viewBox: `0 0 400 ${16 + m.places.length * row}`, class: 'instruments mine', role: 'img',
    'aria-label': m.places.map(p => `${p.name} ${aUECText(p.perRock)}`).join(', ') });
  svgPart(svg, 'text', { x: 400, y: 10, class: 'scale', 'text-anchor': 'end' }, say('aUEC A ROCK'));
  const most = Math.max(1, ...m.places.map(p => p.perRock));
  m.places.forEach((p, i) => {
    const y = 30 + i * row;
    svgPart(svg, 'text', { x: 0, y, class: p.here ? 'mid lit' : 'mid' }, fitLabel(p.name.toUpperCase(), 24));
    svgPart(svg, 'text', { x: 400, y, class: 'mid', 'text-anchor': 'end' }, Math.round(p.perRock).toLocaleString());
    svgPart(svg, 'rect', { x: 0, y: y + 6, width: 400, height: 8, class: 'tape' });
    svgPart(svg, 'rect', { x: 0, y: y + 6, width: Math.max(2, 400 * p.perRock / most), height: 8, class: p.here ? 'fill' : 'fill dim' });
    svgPart(svg, 'text', { x: 0, y: y + 27, class: p.here ? 'scale lit-scale' : 'scale' },
      [p.here ? say('HERE') : null, p.best, p.system ? say('in {system}', { system: p.system }) : null].filter(Boolean).join(' · '));
  });
}

function drawListInstruments(figure, m) {
  const svg = svgPart(figure, 'svg', { viewBox: `0 0 400 ${10 + m.lists.length * 40}`, class: 'instruments lists', role: 'img',
    'aria-label': m.lists.map(l => say('{title} {have} of {count} seen', { title: l.title, have: l.have, count: l.count })).join(', ') });
  m.lists.forEach((l, i) => {
    const y = 14 + i * 40, full = l.count > 0 && l.have >= l.count;
    svgPart(svg, 'text', { x: 0, y, class: 'mid' }, (l.pinned ? '★ ' : '') + fitLabel(l.title.toUpperCase(), 34));
    svgPart(svg, 'text', { x: 400, y, class: full ? 'mid lit' : 'mid', 'text-anchor': 'end' }, `${l.have}/${l.count}`);
    // One segment per item when they fit, a plain bar when they do not.
    if (l.count && l.count <= 24) {
      const gap = 3, w = (400 - gap * (l.count - 1)) / l.count;
      for (let k = 0; k < l.count; k++) svgPart(svg, 'rect', { x: k * (w + gap), y: y + 6, width: w, height: 9, class: 'seg' + (k < l.have ? ' on pip' : '') });
    } else {
      svgPart(svg, 'rect', { x: 0, y: y + 6, width: 400, height: 9, class: 'tape' });
      if (l.have) svgPart(svg, 'rect', { x: 0, y: y + 6, width: 400 * Math.min(1, l.have / Math.max(1, l.count)), height: 9, class: 'fill' });
    }
    if (l.where) svgPart(svg, 'text', { x: 0, y: y + 27, class: 'scale' }, fitLabel(l.where, 50));
  });
  if (m.more) svgPart(svg, 'text', { x: 400, y: 4 + m.lists.length * 40, class: 'scale', 'text-anchor': 'end' }, say('+{count} more', { count: m.more }));
}
/* Ship and Session pictures (1.2.100). */
function drawShipInstruments(figure, m) {
  const top = document.createElement('div'); top.className = 'ship-top';
  const holder = document.createElement('div'); holder.className = 'ship-picture';
  holder.setAttribute('role', 'img'); holder.setAttribute('aria-label', m.name);
  top.append(holder);
  paintShip(holder, m);
  const svg = svgPart(top, 'svg', { viewBox: '0 0 190 120', class: 'instruments ship-figures', role: 'img',
    'aria-label': [m.size ? `${m.size.length} × ${m.size.beam} × ${m.size.height} m` : null,
      m.sorties != null ? say('{count} sorties', { count: m.sorties }) : null, m.hours != null ? `${m.hours} h` : null].filter(Boolean).join(', ') });
  const figureRow = (y, label, value) => {
    svgPart(svg, 'text', { x: 0, y, class: 'caption' }, label);
    svgPart(svg, 'text', { x: 190, y, class: 'mid', 'text-anchor': 'end' }, value);
    svgPart(svg, 'line', { x1: 0, y1: y + 7, x2: 190, y2: y + 7, class: 'tick' });
  };
  figureRow(16, say('SIZE · M'), m.size ? `${fmt(m.size.length)} × ${fmt(m.size.beam)} × ${fmt(m.size.height)}` : '—');
  figureRow(50, say('SORTIES'), m.sorties != null ? m.sorties.toLocaleString() : '—');
  figureRow(84, say('FLOWN'), m.hours != null ? `${m.hours} h` : '—');
  if (m.role.length) svgPart(svg, 'text', { x: 0, y: 114, class: 'scale lit-scale' }, fitLabel(m.role.join(' · ').toUpperCase(), 32));
  figure.append(top);

  // Claim, per the game's tables: the expedited wait against the free one,
  // on one scale, so how much the fee buys is the gap between the bars.
  if (!m.claim) return;
  const bars = svgPart(figure, 'svg', { viewBox: '0 0 400 62', class: 'instruments claim', role: 'img',
    'aria-label': [m.claim.fast ? say('Expedited {minutes} min', { minutes: Math.round(m.claim.fast) }) : null,
      m.claim.slow ? say('Standard {minutes} min', { minutes: Math.round(m.claim.slow) }) : null].filter(Boolean).join(', ') });
  const most = Math.max(1, m.claim.fast || 0, m.claim.slow || 0);
  [[say('EXPEDITED'), m.claim.fast, m.claim.cost ? aUECText(m.claim.cost) : null, 'fill warn'], [say('STANDARD · FREE'), m.claim.slow, null, 'fill']]
    .forEach(([label, minutes, note, cls], i) => {
      const y = 12 + i * 30;
      svgPart(bars, 'text', { x: 0, y, class: 'caption' }, label + (note ? ` · ${note}` : ''));
      svgPart(bars, 'text', { x: 400, y, class: 'mid', 'text-anchor': 'end' }, minutes ? `${Math.round(minutes)} min` : '—');
      svgPart(bars, 'rect', { x: 0, y: y + 5, width: 400, height: 8, class: 'tape' });
      if (minutes) svgPart(bars, 'rect', { x: 0, y: y + 5, width: Math.max(2, 400 * minutes / most), height: 8, class: cls });
    });
}
/* The ship's picture in the Garage's order, as Target draws a lock
   (QwMfd.targetSteps): the paint picked in the Garage, the stock paint's
   render, the class's silhouette, a plain mark. The Hull B, for one, has a
   render and no icon in the game files; its silhouette is then the outline
   traced from its own model (1.4.48), as Target and FLIGHT draw it. Each
   step only once the one before has failed to load, and only while this is
   still the ship shown. */
let shipToken = 0;
function paintShip(holder, m) {
  const token = ++shipToken;
  // Not whether the holder is in the page: it is drawn before it is added.
  const still = () => token === shipToken;
  const mark = () => {
    if (!still()) return;
    holder.replaceChildren();
    const svg = svgPart(holder, 'svg', { viewBox: '0 0 24 24', class: 'ship-mark', 'aria-hidden': 'true' });
    svgPart(svg, 'path', { d: QwMfd.icon('ship') });
  };
  const photo = src => {
    if (!still()) return;
    const img = document.createElement('img'); img.className = 'ship-render'; img.alt = ''; img.src = src;
    holder.replaceChildren(img);
  };
  const masked = src => {
    if (!still()) return;
    const shape = document.createElement('div'); shape.className = 'ship-shape';
    shape.style.setProperty('--shape', `url("${src}")`);
    holder.replaceChildren(shape);
  };
  mark();
  if (!m.cls) return;
  const cls = encodeURIComponent(m.cls);
  const picture = { kind: 'silhouette', cls: m.cls, src: `/api/fleet/outline/${cls}`, paints: `/api/fleet/paints/${cls}` };
  const steps = QwMfd.targetSteps(picture, garagePictures());
  const loads = (src, shown, next) => {
    const probe = new Image();
    probe.onload = () => shown(src);
    probe.onerror = next;
    probe.src = src;
  };
  const renderOf = item => `/api/fleet/paints/${encodeURIComponent(item)}/render`;
  const attempt = index => {
    if (!still()) return;
    const step = steps[index] ?? 'mark', next = () => attempt(index + 1);
    if (step === 'mark') mark();
    else if (step === 'silhouette') loads(picture.src, masked, next);
    else if (step === 'stock') fetch(picture.paints)
      .then(r => r.ok ? r.json() : [])
      .then(paints => paints?.[0]?.item ? loads(renderOf(paints[0].item), photo, next) : next())
      .catch(next);
    else if (step.paint) loads(renderOf(step.paint), photo, next);
    else next();
  };
  attempt(0);
}
const fmt = n => Number(n) >= 100 ? Math.round(n).toString() : (Math.round(Number(n) * 10) / 10).toString();

function drawSessionInstruments(figure, m) {
  const svg = svgPart(figure, 'svg', { viewBox: '0 0 400 140', class: 'instruments session', role: 'img',
    'aria-label': [m.inGame ? (m.rules || say('In game')) : say('Menus / no active game session'), hoursMinutes(m.minutes),
      say('{deaths} deaths, {downs} incapacitations', { deaths: m.deaths, downs: m.downs }), m.wake].filter(Boolean).join(', ') });

  // A twelve-hour face, the arc from the start to now; past twelve hours the
  // ring is full and the figure says how far past.
  const cx = 66, cy = 70, r = 54;
  const hourAt = t => { const d = new Date(t); return ((d.getHours() % 12) + d.getMinutes() / 60) * 30; };
  svgPart(svg, 'circle', { cx, cy, r, class: 'track' });
  for (let h = 0; h < 12; h++) {
    const [x1, y1] = dialPoint(cx, cy, r + 5, h * 30), [x2, y2] = dialPoint(cx, cy, r - (h % 3 ? 4 : 9), h * 30);
    svgPart(svg, 'line', { x1, y1, x2, y2, class: 'tick' });
  }
  const from = hourAt(m.start), sweep = Math.min(360, m.minutes / 2);
  if (sweep >= 359.5) svgPart(svg, 'circle', { cx, cy, r, class: 'arc' });
  else if (sweep > .5) svgPart(svg, 'path', { d: dialArc(cx, cy, r, from, from + sweep), class: 'arc' });
  const [sx, sy] = dialPoint(cx, cy, r, from);
  svgPart(svg, 'circle', { cx: sx, cy: sy, r: 4, class: 'hub' });
  svgPart(svg, 'text', { x: cx, y: cy + 6, class: 'mid', 'text-anchor': 'middle' }, hoursMinutes(m.minutes));
  svgPart(svg, 'text', { x: cx, y: cy + 22, class: 'scale', 'text-anchor': 'middle' }, say('SINCE {time}', { time: clockTime(m.start) }));

  // State, then what the session has cost, then where you would wake.
  const x0 = 148;
  svgPart(svg, 'text', { x: x0, y: 14, class: 'caption' }, say('STATE'));
  svgPart(svg, 'rect', { x: x0, y: 20, width: 252, height: 22, class: 'chip ' + (m.inGame ? 'friendly' : '') });
  svgPart(svg, 'text', { x: x0 + 126, y: 36, class: 'mid chip-text', 'text-anchor': 'middle' },
    fitLabel((m.inGame ? (m.rules || say('In game')) : say('Menus')).toUpperCase(), 26));
  [[say('DEATHS'), m.deaths, 'seg critical on'], [say('INCAPACITATED'), m.downs, 'seg damaged on']].forEach(([label, count, cls], i) => {
    const y = 64 + i * 26;
    svgPart(svg, 'text', { x: x0, y, class: 'caption' }, label);
    svgPart(svg, 'text', { x: 400, y, class: count ? 'mid' : 'mid dim-text', 'text-anchor': 'end' }, String(count));
    for (let k = 0; k < Math.min(12, count); k++) svgPart(svg, 'rect', { x: x0 + k * 13, y: y + 5, width: 9, height: 9, class: cls });
  });
  if (m.wake) {
    svgPart(svg, 'text', { x: x0, y: 128, class: 'caption' }, say('WAKE UP'));
    svgPart(svg, 'text', { x: 400, y: 128, class: 'mid lit', 'text-anchor': 'end' }, fitLabel(m.wake, 22));
  }
}
const hoursMinutes = minutes => minutes < 60 ? `${minutes} min` : `${Math.floor(minutes / 60)}h ${String(minutes % 60).padStart(2, '0')}m`;
const clockTime = t => new Date(t).toLocaleTimeString(typeof QW_DATE_LOCALES === 'undefined' ? undefined : QW_DATE_LOCALES, { hour: '2-digit', minute: '2-digit' });
function press(number) {
  // Any press is the pilot being there: it wakes the frame before anything
  // else, so the first press after a doze is not spent on turning the light
  // back on.
  lastPress = Date.now();
  if (dozing) { dozing = false; render(); }
  // The press goes to the page as well: a callout is news, not a dialog.
  if (QwMfd.calloutShowing(callout, lastPress)) {
    callout = { ...callout, until: 0 };
    drawCallout();
  }
  // Each press starts clean, so a message only ever describes this one.
  notice = '';
  const button = face[number]?.button;
  if (button) { button.classList.add('pressed'); setTimeout(() => button.classList.remove('pressed'), 180); }
  if (!Number.isInteger(number) || number < 1 || number > QwMfd.BUTTONS) return;
  const command = QwMfd.resolveCommand(bindings[number], screen);
  const action = QwMfd.effect(command);
  if (!action) return;
  /* A dimmed button does nothing. Dimming and refusing were two rules and only
     the face's ran, so DONE looked dead on Nav and still marked a task off -
     with the confirmation drawn on a page nobody was looking at. */
  if (isIdle(command)) return;
  // FLIGHT's ship switches are blank out of the seat (1.2.124); a blank button presses nothing.
  if (screen === 'fly' && action.game && QwMfd.flyIsBody(currentFeeds().telemetry)) return;
  // Anything but DONE stands a live confirmation down. A pilot reaching for
  // another page must not leave one armed behind them.
  if ((armed && !action.confirm) || (finishArmed && !action.finish)) standDown();
  if (action.game) { pressGame(action.game, number); return; }
  if (action.confirm) { confirmSelected(); return; }
  if (action.finish) { finishPlan(); return; }
  if (action.menu) { action.menu === 'back' ? back() : navigate(action.menu); return; }
  if (action.mission) { navigate(action.mission); return; }
  if (action.pois) { navigate('log'); return; }
  if (action.radar !== undefined) {
    radarFocus = QwMfd.radarFocus(radarPlan, radarFocus, action.radar);
    lastMap = ''; lastRows = ''; render(); return;
  }
  if (action.radarHere) {
    radarFocus = QwMfd.radarHere(radarPlan);
    lastMap = ''; lastRows = ''; render(); return;
  }
  if (action.details) { toggleDetails(); return; }
  if (action.page !== undefined || action.cycle) {
    const siblings = QwMfd.menuItems(screen);
    const target = action.page !== undefined ? QwMfd.pageIds[action.page]
      : siblings[(siblings.indexOf(screen) + action.cycle + siblings.length) % siblings.length];
    navigate(target); return;
  }
  if (action.text) textScale = QwMfd.clamp(textScale + action.text * .1, .8, 1.5);
  if (action.brightness) brightness = QwMfd.stepBrightness(brightness, action.brightness);
  if (action.cycleBright) brightness = QwMfd.cycleBrightness(brightness);
  if (action.scroll) step(action.scroll);
  savePreferences(); render();
}
/* Up and down move the cursor on Act, which has something to point at, and
   scroll the panel everywhere else. One pair of buttons either way: a cockpit
   frame has no spare ones, and a rocker nobody can name yet is not a plan. */
function step(direction) {
  // A paged screen steps a page; everything else scrolls. Asked of one rule
  // rather than tested against a list of screen names here.
  const paged = QwMfd.pageStep(screen, { extra, offset }, direction);
  if (paged !== null) {
    if (paged === offset) { note(direction > 0 ? say('End of the ledger') : say('Newest entries')); return; }
    offset = paged; lastRows = '';
    return;
  }
  if (screen !== 'act') {
    const panel = scroller();
    panel.scrollBy({ top: direction * panel.clientHeight * .7, behavior: 'smooth' });
    return;
  }
  const count = QwMfd.tasks(briefing).length;
  if (!count) return;
  selected = (selected + direction + count) % count;
  lastRows = '';
}
/* Press once to arm, again to commit. A single press that ticks work off is a
   glove-width away from a page button, and the plan is the pilot's own record. */
async function confirmSelected() {
  // One write at a time. Two quick presses used to be two POSTs, and a toggle
  // sent twice puts the line back exactly where it started.
  if (confirming || screen !== 'act' || briefingUnavailable) return;
  const list = QwMfd.tasks(briefing);
  const target = list[QwMfd.clamp(selected, 0, list.length - 1)];
  if (!target?.tripId) { note(say('Nothing to confirm here')); render(); return; }

  if (!armed) { armed = true; armedTask = target; saved = ''; lastRows = ''; render(); return; }

  /* The plan is re-read every five seconds. If it moved under the pilot between
     arming and confirming, the line their thumb was pointing at is not the line
     the cursor is on any more - so the press stands down rather than ticking
     off whatever happens to be there now. */
  if (!QwMfd.sameTask(armedTask, target)) {
    standDown();
    note(say('The plan changed. Nothing was marked.'));
    render();
    return;
  }

  const marking = target.label;
  standDown();
  confirming = true;
  render();
  const path = target.kind === 'stop'
    ? `stops/${encodeURIComponent(target.stopId)}/toggle`
    : `stops/${encodeURIComponent(target.stopId)}/actions/${encodeURIComponent(target.actionId)}/toggle`;
  try {
    const response = await fetch(`/api/trips/${encodeURIComponent(target.tripId)}/${path}`,
      { method: 'POST', signal: AbortSignal.timeout(8000) });
    if (!response.ok) throw new Error('Not saved');
    saved = say('Marked done: {task}', { task: marking });
    selected = 0;
    await refreshBriefing();
  } catch {
    note(say('Not saved. Check the dashboard.'));
    saved = say('Not saved: {task}', { task: marking });
  } finally { confirming = false; lastRows = ''; render(); }
}
/* FINISH (1.4.67): the whole plan at once, as the dashboard's Finish -
   "plan in the mfd dont allow us to close all plan" (Nicolas, 2026-12-29).
   Armed by one press and done by the second, like DONE, because it ends
   every line left; Itinerary's Resume brings the plan back. */
async function finishPlan() {
  if (confirming || screen !== 'act' || briefingUnavailable) return;
  const tripId = briefing?.tripId;
  if (!tripId) { note(say('No plan to finish')); render(); return; }
  if (finishArmed !== tripId) { standDown(); finishArmed = tripId; saved = ''; lastRows = ''; render(); return; }
  standDown();
  confirming = true;
  render();
  try {
    const response = await fetch(`/api/trips/${encodeURIComponent(tripId)}/finish`,
      { method: 'POST', signal: AbortSignal.timeout(8000) });
    if (!response.ok) throw new Error('Not saved');
    saved = say('Plan finished. Itinerary can resume it.');
    selected = 0;
    await refreshBriefing();
  } catch {
    note(say('Not saved. Check the dashboard.'));
    saved = say('The plan was not finished.');
  } finally { confirming = false; lastRows = ''; render(); }
}
/* Where this frame's captions sit, from the host: the panel's own insets in
   pixels, or nothing for the stylesheet's defaults. Set on the element rather
   than baked into the page so a change in setup lands on a running frame. */
function applyInset(inset) {
  const mfd = byId('mfd');
  for (const edge of ['left', 'right', 'top', 'bottom']) {
    const value = inset?.[edge];
    if (value !== null && value !== undefined && value !== '' && Number.isFinite(Number(value))) mfd.style.setProperty('--inset-' + edge, Math.round(Number(value)) + 'px');
    else mfd.style.removeProperty('--inset-' + edge);
  }
}
function hostMessage(data) {
  if (data.type === 'button') press(data.button);
  if (data.type === 'inset') applyInset(data.inset);
  if (data.type === 'display') {
    bindings = QwMfd.buttons(data.buttons);
    if (Number.isFinite(data.brightness)) brightness = QwMfd.brightnessAt(QwMfd.brightnessLevel(data.brightness));
    if (Number.isFinite(data.textScale)) textScale = QwMfd.clamp(data.textScale, .8, 1.5);
    if (typeof data.follow === 'string') {
      follow = data.follow;
      if (!followsHere()) { followMemory = QwMfd.followIdle(); followCue = null; drawCallout(); }
    }
    if (Array.isArray(data.followSwitch)) followSwitch = QwMfd.followSwitches(data.followSwitch);
    if (Number.isFinite(data.sleepAfterMinutes)) {
      sleepAfterMinutes = QwMfd.clamp(data.sleepAfterMinutes, 0, 120);
      lastPress = Date.now(); dozing = false;
    }
    drawLabels(); lastRows = ''; render();
  }
  if (data.type === 'device') { cougar = data.cougar; usb = !!data.connected; drawIdentity(); refreshGameButtons(); }
  if (data.type === 'alignment') {
    byId('alignment').hidden = !data.enabled;
    byId('alignment-name').textContent = panelId.toUpperCase() + ' MFD';
  }
}
window.chrome?.webview?.addEventListener('message', ({ data }) => hostMessage(data));
async function refreshBriefing() {
  if (briefingBusy) return;
  briefingBusy = true;
  try {
    const response = await fetch('/api/briefing', { signal: AbortSignal.timeout(8000) });
    if (!response.ok) throw new Error('Plan unavailable');
    briefing = await response.json(); briefingUnavailable = false;
  } catch { briefingUnavailable = true; }
  finally { briefingBusy = false; render(); }
}
/* Failing quietly is the right answer: the Nav rows carry the location in
   words either way, and a panel that loses its plan should not lose its
   readings with it. mapView says what it is missing. */
async function loadAtlas() {
  try {
    const response = await fetch('/api/map', { signal: AbortSignal.timeout(15000) });
    if (!response.ok) throw new Error('No atlas');
    atlas = await response.json();
    const [services, amenities] = await Promise.all([
      fetch('/api/map/services', { signal: AbortSignal.timeout(15000) }),
      fetch('/api/map/amenities', { signal: AbortSignal.timeout(15000) })]);
    if (services.ok) servicePlaces = await services.json();
    if (amenities.ok) mapAmenities = await amenities.json();
  } catch { atlas = { nodes: [], positions: {} }; }
  finally { lastMap = ''; render(); }
}

/* Facilities have body positions, not building coordinates. This therefore
   answers "closest by body" and says so, rather than inventing a travel time. */
function nearestServices() {
  if (!atlas || !state?.locationSystem) return null;
  const same = (a, b) => String(a || '').toLowerCase() === String(b || '').toLowerCase();
  const serviceAt = id => servicePlaces.find(p => p.placeId === id)?.services || [];
  const amenityAt = name => mapAmenities.find(p => same(p.place, name))?.amenities || [];
  const kinds = [['Refuel', p => serviceAt(p.rawId).includes('refuel')], ['Clinic', p => serviceAt(p.rawId).includes('clinic')],
    ['Refinery', p => amenityAt(p.name).some(a => same(a, 'Refinery'))]];
  const positions = atlas.positions?.[String(state.locationSystem).toLowerCase()] || {};
  const point = body => Object.entries(positions).find(([name]) => same(name, body))?.[1];
  const origin = point(state.locationBody);
  return kinds.map(([label, match]) => {
    const candidates = (atlas.nodes || []).filter(p => same(p.system, state.locationSystem) && match(p))
      .map(p => ({ p, distance: same(p.body, state.locationBody) ? 0 : point(p.body) && origin ? Math.hypot(point(p.body).x - origin.x, point(p.body).y - origin.y) : null }))
      .filter(item => item.distance !== null).sort((a, b) => a.distance - b.distance || a.p.name.localeCompare(b.p.name));
    // One sentence per service, so a translation can agree the noun.
    const none = { Refuel: 'No comparable refuel is listed in {system}.', Clinic: 'No comparable clinic is listed in {system}.', Refinery: 'No comparable refinery is listed in {system}.' };
    if (!candidates.length) return { label, message: say(none[label], { system: state.locationSystem }) };
    const target = candidates[0].p;
    return { label, message: say('{place} · {body} · approximate from body positions', { place: target.name, body: target.body || say('body unknown') }) };
  });
}
/* Each one is allowed to fail on its own: a page whose figure is missing says
   so, and must not take the other two down with it. */
async function refreshExtras() {
  const grab = async (url, key) => {
    try {
      const response = await fetch(url, { signal: AbortSignal.timeout(15000) });
      if (response.ok) extra[key] = await response.json();
    } catch { /* the page it feeds says what it is missing */ }
  };
  await Promise.all([grab('/api/earnings?days=30', 'earnings'), grab('/api/jobs', 'jobs'),
    grab('/api/respawn', 'respawn'), grab('/api/ledger?days=30', 'ledger'), grab('/api/ledger/wallet', 'wallet'),
    grab('/api/screen/readings?take=8', 'screenLog'), grab('/api/events', 'events'),
    // The Garage's list of ships flown, for the Ship page's silhouette and
    // size: asked for only while that page is up, or once to have it.
    ...(screen === 'ship' || !extra.hangar ? [grab('/api/fleet/hangar', 'hangar')] : [])]);
  lastRows = ''; render();
}
async function loadMakers() {
  try {
    const response = await fetch('/api/manufacturers', { signal: AbortSignal.timeout(15000) });
    if (response.ok) makerNames = await response.json();
  } catch { /* the built-in sixteen stand on their own */ }
  finally { lastMaker = ''; render(); }
}
async function refreshFeed(key) {
  const poll = feedPolls[key];
  if (poll.busy) return false;
  poll.busy = true; poll.askedAt = Date.now();
  try {
    const response = await fetch(poll.url, { signal: AbortSignal.timeout(poll.timeout) });
    if (!response.ok) return false;
    const reading = await response.json();
    extra[key] = reading;
    poll.receivedAt = Date.now();
    return true;
  } catch {
    // The display clock will expire the last successful reading.
    return false;
  } finally {
    poll.busy = false;
  }
}
async function bootMfd() {
  measure();
  drawLabels();
  render();
  refreshBriefing();
  loadAtlas();
  loadMakers();
  refreshExtras();
  refreshGameButtons();
  refreshGameKeys();
  const snapshot = mfdParams.has('snapshot');
  let lastHealth = '';
  const updateFeeds = (changed = false) => {
    const now = Date.now(), feeds = currentFeeds(now);
    if (!snapshot) followTheAction(now, feeds);
    const health = feeds.screenHealth + ' ' + feeds.telemetryHealth;
    if (changed || lastHealth !== health) render();
    lastHealth = health;
  };
  refreshFeed('live').then(updateFeeds);
  refreshFeed('telemetry').then(updateFeeds);
  if (snapshot) {
    try {
      const response = await fetch('/api/now');
      if (!response.ok) throw new Error('No snapshot');
      state = await response.json();
      stateAt = Date.now(); drawTransfer();
      connection = 'SNAPSHOT'; drawIdentity(); render();
    } catch { connection = 'SERVER UNAVAILABLE'; drawIdentity(); }
    return;
  }
  stream = new EventSource('/api/stream');
  const briefingTimer = setInterval(refreshBriefing, 5000);
  const extraTimer = setInterval(() => { refreshExtras(); refreshGameButtons(); refreshGameKeys(); }, 30000);
  // Expiry and returning from a page must keep working during an outage.
  // Poll the relevant sources independently so a slow screen read cannot hold up telemetry.
  // Timed from the last ask rather than counted in ticks, so a page change
  // (urgent) asks at once for a reading that has gone old, and a failing
  // source is still asked no more often than a working one.
  pollFeeds = (urgent = false) => {
    const now = Date.now();
    for (const key of Object.keys(feedPolls)) {
      const poll = feedPolls[key];
      const every = extra[key]?.enabled === false ? poll.everyOff : poll.every;
      if (!wantsFeed(key)) continue;
      if (urgent ? now - (poll.receivedAt ?? 0) < every : now - poll.askedAt < every - 250) continue;
      refreshFeed(key).then(changed => updateFeeds(changed && drawsFeed(key)));
    }
  };
  const feedTimer = setInterval(() => { updateFeeds(); pollFeeds(); drawTransfer(); }, 500);
  /* What the voice said, every tick on the frame that follows the action and
     whatever reading is doing: copilot replies are spoken with reading off.
     Its own small answer rather than part of /api/live, which carries the
     whole callout and ping-place lists. */
  const heardTimer = setInterval(async () => {
    if (!followsHere()) return;
    try {
      const response = await fetch('/api/heard', { signal: AbortSignal.timeout(4000) });
      if (response.ok) showHeard(await response.json());
    } catch { /* nothing shown is what a frame with no voice shows anyway */ }
  }, 1500);
  /* Its own timer rather than a check inside render: the panel re-renders
     whenever anything changes, and a frame nobody is touching is exactly the
     case where nothing is changing. */
  const dozeTimer = setInterval(() => {
    if (dozing !== QwMfd.dozed(sleepAfterMinutes, Date.now() - lastPress)) render();
  }, 15000);
  stream.onmessage = event => {
    try {
      state = JSON.parse(event.data);
      stateAt = Date.now();
      drawTransfer();
      connection = state.connected ? (state.inGame ? 'LIVE LOG' : 'GAME MENUS') : 'WAITING FOR GAME';
      drawIdentity();
      render();
    } catch { connection = 'INVALID UPDATE'; drawIdentity(); }
  };
  stream.onerror = () => { connection = state ? 'DISCONNECTED · LAST DATA' : 'SERVER UNAVAILABLE'; drawIdentity(); };
  window.addEventListener('beforeunload', () => {
    stream.close(); clearInterval(briefingTimer); clearInterval(extraTimer); clearInterval(feedTimer); clearInterval(heardTimer); clearInterval(dozeTimer);
  });
}
bootMfd();
