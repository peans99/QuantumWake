# Interface rules

The dashboard's house rules for how a page is laid out, so a new page reads like
the others. They came out of a consistency pass in 0.20.24, which found three header
patterns, nine kicker styles and four link styles across 43 pages.
`PageHeadTests` holds the first two rules.

## A page header

Every page in a menu group opens with the same `.section-bar`:

```html
<div class="section-bar">
  <div class="page-title">
    <span class="page-kicker">Hangar</span>   <!-- the menu group -->
    <h2>Fleet</h2>                          <!-- the menu's own word -->
  </div>
  <div class="controls">…</div>
</div>
```

- **The kicker is the menu group,** and nothing else. The old kickers each said
  something different (CONTROL ROOM, Operational roster, Flight ledger), so the
  label told you nothing about where you were.
- **The title is the page's menu name.** The Loadout page used to be titled
  Armoury, the same as the Armoury page, and Sessions was titled Session
  debriefs. Mining is the one exception: its title is the workspace in use.
- **The header comes first.** Tiles, history and filters go below it. Fleet used
  to open on its tiles.

## Explanations fold

How a page works goes in `<details class="page-note">` with **About this page**
(or **About this table**) as the summary, directly under the header. The first
screen is then the page itself rather than six lines of prose.

The exception is a caveat the numbers depend on. Crew and Events lead with
"every number is a floor", and Stash with "pledged items will not be here".
Those stay visible, because the house rule is that a floor is called a floor
where the number is read.

## Cyan means clickable

- A link is a `button` with `link`, `place-link`, `ref-link` or
  `commodity-open`. They share one style: the surrounding font, cyan, and a
  dotted underline that goes solid on hover.
- A table's first column is plain text. It used to be cyan mono in every table,
  which made dates and names look clickable.
- Row actions (`.ghost` buttons inside `tbody td`) are quiet words that border
  on hover. They stay on screen: a control that appears only on hover is one
  nobody finds.

## Symbol buttons

A button whose label is a lone symbol (×, ↑, ↓, +, ★) carries the class
`icon` (0.20.27). It is drawn as the bare symbol, 24 px square, and outlined
only on hover. A delete warms to red. The framed button style, with its cut
corner, inset edge and corner tick, drew an empty box at that size with the
symbol lost in it: the Now page's server star once spilled its word out under
such a box. Give an icon button a `title`, which is its only words.

## One detail view for each kind of thing

- **Items and ships** open the Reference window (`openRefDetail`), from any
  page, including search. Inside it, every part and hull opens in turn, and
  Back walks the trail.
- **Places and commodities** open the drawer, which sits beside the map.

`openEntity('part' | 'ship', …)` sends items and ships to the window, so the
two can never describe one gun two ways again.

**Every item name is `refLink('item', class, label)`** (0.20.32), and it is
never plain text. Before this a gun was a link in the Items table and in a
checklist, words in the Loadout, the Stash, the Ledger and the Logbook, a link
to the Loot page's own panel in a farm list, and a row toggle in the Armoury.
Where a row carries only a display name (the Ledger, Spending, the Loadout),
pass the name: the server resolves a name as readily as a class. Where the
row has both, pass the class and show the name. The server sends the class
beside the words where the words alone could not say which item they meant:
`LedgerEntry.Item`, `LogbookLine.Subject`, `TimelineEntry.Subject`.
`ItemLinksTests` holds one test per page.

**Every ship name is `refLink('ship', class-or-name, label)`** too (0.20.33):
Fleet cards, the unflown berths, the screen-read fittings, Crew's table, the
Casualties bars, the Sessions table, the Hangar comparison and the Now page's
ship card. The server resolves a ship by class or by name (`ShipDetail`).
`ShipLinksTests` holds one test per page.

A Wikelo requirement or reward can be an item, a commodity or a ship, and the
trade file does not say which, so the server says (`kind` on each row, from
the vehicle, commodity and item catalogues) and `wikeloName` opens the window
for that kind: the ship card, the commodity drawer or the item card. A class
none of the catalogues knows stays words rather than opening on nothing.

One kind of name is not linked, on purpose: a fitting read off a screenshot
(Fleet fittings) has no class and may not match any item.

A name inside a row that itself opens something (an Armoury row its figures,
a Sessions row its debrief, a Garage rig slot its bench) goes through
`rowRefLink`, which stops the click reaching the row. The Garage rig slot is
a `div[role=button]` for that reason: a `<button>` cannot hold a link.

## Identity

Trialled on Sessions, Fleet and Market in 0.20.25, on every page since
0.20.30. It applies to each `.view` whose first child is its `.section-bar`,
and not in the overlay, where a header is a small label over a glance.
`IdentityTests` holds it.

- **Whose number it is.** Gold (`--own`) is the pilot's own record: logs and
  screenshots. It is not `--amber`, which warns that a price is stale. Cyan
  (`--src-files`) is the game's files, green (`--src-community`) the community
  dataset, and violet (`--src-uex`) UEX. The colours are on the source badges
  everywhere, in the shared report, and as an underline on a column heading
  carrying `src-own`, `src-files`, `src-community` or `src-uex`. Mark the
  headings on a table that mixes sources (Market, Loot); a page that is all one
  source says so with its badge instead. A value is gold only when there is
  one: an empty cell stays plain.
- **Own pages say so.** `data-voice="own"` on the section turns the kicker
  gold. It is on the pages that are the pilot's own history: Logbook,
  Sessions, Servers, Places, Points, Crew, Casualties, Spending, Ledger,
  Commodities, Fleet, Hangar, Loadout, Stash and Reputation. Not on reference
  pages, nor on planning pages (the Jobs command deck, Itinerary, Checklists),
  nor on pages that set the game's figures beside yours (Events, Market,
  Loot), where the column headings carry the distinction.
- **The wake.** `drawWakes()` draws the last 60 days of `allSessions` under
  every page header. It is smoothed over three days, as wide as the time spent
  in game, and fades to the left. The mark at today's end fills in once the
  pilot has flown today, and its hover text has the numbers. The header has
  none of its own: there it surfaced over every control in the header. The
  wake goes under the header's contents by `z-index: -1` inside an isolated
  header rather than by lifting the contents, which would override how a
  header's own controls are positioned, and without `overflow: hidden`, which
  would clip a menu opening out of a header. It ends 24 px before the
  header's `.controls` (`fitWake()` sets `--wake-end`, re-measured by a
  `ResizeObserver`), because its brightest end ran behind Mining's filters
  and read as a stray drawing. Hidden controls, or controls wrapped under the
  title on a narrow window, leave it full width.
- **Title face.** Big Shoulders Display (SIL OFL 1.1), bundled in
  `web/assets/fonts/` and credited in `docs/credits.md`. It is used for page
  titles only; mono stays for numbers.

## The Now console (1.3.74)

The top of the Now page is a console for a second screen: the ship panel on
the left (place, ship, modes, a quantum jump, pilot and wake-up place), the
readings as tiles beside it, and the ship's ten warning lights in a strip
pinned to the bottom of the window. The look comes from the community's
Star Citizen companions for the Corsair Xeneon Edge, which Nicolas pointed
at in December 2026: square panels, a caps label, one big figure and a thin
scale with a cursor. The Edge's 2560 x 720 strip is deliberately not the
target. The console is laid out for an ordinary monitor and reflows for a
tablet under 900 px.

What a tile may show:

- **Telemetry tiles** come from the same models the MFD draws
  (`QwMfd.instrument('fly' | 'power' | 'shields')`) and only while the frame
  is live. A reading the game did not send has no tile, never a zero
  (docs/mfd-mode.md: the MFD shows telemetry only).
- **Body tiles** on foot come from the server's seat reading, which the
  overlay strip already uses, so the two cannot disagree about what is low.
- **Log tiles** (session, cash, deaths and downs) are always there. Each
  is marked as the log's, and deaths and downs carry the word *inferred*, as
  the old status card's note did.

When nothing streams, the console says why in a line under the headline, with
*Set it up* where that would help and *Don't show this*, which is kept for
every window. One wording per state, shared by every card that would have
drawn a reading: [telemetry.md](telemetry.md#in-the-app).

**Three more fields as chips (1.4.8)**, from the SDK review of fields no
reader used. Each shows only when the game sends it, so on 4.10 and the
stand-in game none of them appears:

- **Boost** (`vehicle.state.flight.instruments.boost`): BOOST while
  `engaged`, BOOST CRITICAL while `critical`, which types.proto defines as
  "reserves below critical threshold — boost will auto-disengage and cannot
  reactivate until replenished". Critical also turns the Boost tile red and
  notes CRITICAL. The 2026-11-29 evening sent `engaged`, `output` and
  `critical` in two of its 130 pieces, so the fields do arrive on 4.10, and
  since a bool travels only as true, `critical` was true at some moment in
  those pieces, while `reserves` never read below 0.336 that evening. The
  frames were not found on this machine (searched the temp and work
  folders), so whether critical can be true with
  a third of the reserve left is open: if the chip lights in ordinary
  boosting, the 4.10 reading is the first thing to recheck.
- **Transformation** (`vehicle.state.flight.state.transformation`, 5.0's
  "ship mode changes", the gear's four states): TRANSFORMING while deploying
  or retracting, TRANSFORMED once deployed. RETRACTED is taken to be the
  shape a ship flies in and is not said; the proto does not say which end is
  ordinary, so that is our reading, and no frame with the field has been
  seen.
- **Intoxication** (`actor.vitals.intoxication_level`): 1 MILDLY
  INTOXICATED, 2 INTOXICATED in amber, 3 OVERDOSED in red, in the ship or on
  foot. Sober is 0 and never sent. Not sent in the first real 5.0 recording
  (2026-12-20, 1 h 56 min), so still unseen.

*All readings* lists the same: Boost's line adds "engaged" and
"critical", a Transformation line, and *You* a tag.

**All readings** is the folded card under the panel. It holds what the
console has no gauge for, and stands in for the Current status and
Instruments cards and the Telemetry page, which said the rest twice:
[telemetry.md](telemetry.md#on-the-page-the-console-and-all-readings) has the
table of what went where. It is a card like the others, so a layout can move
or hide it; folded it draws nothing.

In the overlay (1.3.75) the console is a card like the others, named
`console` in the layout. Layouts saved before it existed get it switched on
through the same Known list that brought every other new card in. Every
preset but Full leads with it in place of the location, ship and session
cards. The widget is about 330 px wide, so the console stacks there: the
ship panel as a header, tiles at a 96 px minimum width, and the lights under
them. Tick labels and side notes are dropped at that size; a tile's colour
still marks a low reading. The status card's old parts (location, ship, session, handle, respawn) are no
longer offered: a layout that had one has the console and All readings.

### Following the game (1.4.4)

The Now page used to be the same page whatever the pilot was doing. The
console swapped the ship's tiles for the body's on foot, but the rest of the
grid kept the pilot's own order. The live state now carries the situation
telemetry gives: flying, in combat, mining, salvaging, scanning, driving or on
foot. It is the same reading (`StreamDeckSituation.Of`) the deck's Follow Me
keys and the Actions tab already used.

- **The cards for the situation lead the grid.** A mining run puts Fracture,
  Refinery and Trade first; on foot, the briefing, jobs, party,
  checklist, cargo transfer, trade and screen cards. Only the order changes.
  A card the pilot hid stays hidden, and a card with nothing to show still
  hides itself. The pilot's own order is kept underneath and comes back when
  the situation goes or *Follow the game* is unticked. The toggle appears once
  the game has named a situation, and with the game closed nothing follows.
- **The game's own word, where 5.0 says it** (`GameSays`):
  - the location hierarchy replaces the logs' inferred place, on the console
    and in the top bar, marked "from the game" instead of with a confidence;
  - an ARMISTICE chip, and CRIME STAT n above zero;
  - the jurisdiction as *Law*;
  - the tracked contract's title and giver, objective with its n/m, and time
    left.

  Protobuf never sends a `false`, so leaving a zone is indistinguishable from
  not being told. Only "inside" is ever stated.
- **Menus and loading screens (1.4.6).** On 5.0 the stream keeps coming in
  the main menu and on a loading screen, and the game says which
  (`GamePhase`). The console's place reads *Main menu* or *Loading* with a
  chip, and the top bar and the overlay strip say the same, instead of
  holding the last place as if frozen. The pause menu is a MENU OPEN chip; an
  Arena Commander or Star Marine mode is ARENA · <mode>. With no game block
  (4.10, the stand-in game) nothing changes. See
  [telemetry.md](telemetry.md#the-games-own-state-146).

None of the 5.0 fields has been seen in a real stream yet; they show as soon
as the game sends them, and the logs' reading stays until then. Checked
against the stand-in game: the toggle read "now on foot" at 8 s and "now
flying" once seated. The 5.0 lines were drawn from a sample state in a
throwaway page.

## The Now page redrawn (1.4.11)

Nicolas's brief for the makeover, December 2026: keep the top bar and the
tabs, put icons on everything ("remember the Corsair screen example"), make
the readings round and group them by type, show a picture of the ship being
flown with its maker, and give one side to the ship (or to you on foot) and
the other to the evening and the money. The console's model is unchanged;
everything below is drawn from it, so the figures, their sources and their
warning colours are the ones the tiles had.

- **The headline** is the ship you are in as a picture, one sentence for the
  moment ("Flying the F7C Hornet Mk II", "On foot in Lorville", "Main menu"),
  the maker under it, and the place with its law and armistice. The source
  label says *from the game* only when the game's telemetry named the place;
  otherwise the logs' confidence, as before. Pills under it: session clock,
  cash, Follow the game.
- **The picture** is the game files' own silhouette for the hull, the one the
  Fleet page already uses (`/api/fleet/icons/{class}`), drawn in the live
  colour. The files draw every spacecraft from above, nose to the right
  (checked on the Hornet F7C Mk2, Cutlass Black and Aurora MR), so it is
  turned a quarter to lead upward, where the front shield face is drawn. A
  ground vehicle's icon is a side view a few dozen pixels wide (the
  Cyclone's is 44 x 19), so ground vehicles get a drawn rover instead; a hull
  the files do not know gets a drawn ship, and on foot a figure.
- **The maker** is the game files' maker for the hull (`NowShip` on the
  server, `shipFacts` in `/api/now`): on this install the Hornet resolves to
  *Anvil Aerospace*. 5.0's stream also carries `vehicle.state.manufacturer`;
  it is used only when the files have none, and has **not been seen in a
  real frame**. With neither, the app's own maker codes, as the old status
  card's badge did.
- **The tracked contract** is a strip of its own, only while the game says
  one is tracked: giver, title, next objective, steps done, time left.
  Unverified in a real 5.0 stream, like the rest of `GameSays`.
- **The panel** takes three fifths of a wide screen. Flying, it is the ship
  from above inside its shield ring: one arc per face, centred where the face
  points and filled from its middle, so a weak face is a short arc on the
  weak side. The faces are named in the order the SDK's types.proto gives
  (front, back, left, right for four; one ring for one or none). Speed,
  altitude and climb sit to its left; overall shields, the faces, hull and
  the countermeasure counts to its right; hydrogen, quantum fuel, boost and
  G under it; the warning lights at its foot. The heading is said only when
  the frame carries it: the game stops sending it in space, and an absent
  heading is not north. On foot the panel becomes you: a figure in a health
  ring, health and heart rate, oxygen and the outside temperature, food and
  water, and the suit against the air at the foot.
- **The panel's round gauges** have three shapes that cannot be mistaken for
  each other: a full ring with % inside is a share; an open dial with its two
  ends written and the unit inside is a place on a scale (G); a plain dashed
  circle is a count. A reading the game did not send has no gauge.
- **Gauge cards** (Flight, Protection, Fuel, Body, Supplies, Air and
  outside), the lights, and deaths and downs are cards of their own, hidden
  in Quantum Wake's layout because the panel carries the same readings. They
  are there for a page without the panel and for the overlay.
- **The gauge cards draw each reading in a form of its own** (1.4.60). Over
  the game the card used to be a dozen rings of one size, and which was the
  hull had to be found by its label. Now the shape says which reading it is
  before the figure is read, and the figure is always printed beside it:
  - *Speed* is a tape lying flat with a caret over it, tenths ticked under it
    and its ends written on the page (the scale ranges with the speed).
  - *Altitude* is a ladder standing on hatched ground, the height a column up
    it and a pointer at its rung. Past 250 km the radar's number is no height
    and the altitude is not drawn at all.
  - *Vertical* is a bar from a zero line, up with an arrow for a climb and
    down for a sink; level is a bar on the line.
  - *G* is a half dial with a needle, the 7 g zone marked on its rim and a
    tick at the peak when the game sends one.
  - *Shields* are the ship inside its faces, the panel's and SHIELDS page's
    own picture: front, back, left and right as arcs where they face, each
    filled from its middle and toned on its own. A ship that sends a level
    and no faces is one bubble; one that sends neither but says the shield is
    on is the ship in a dashed bubble with On as the figure.
  - *Hull* is ten blocks, because it is structure; the last lit by its part.
  - *Decoys* are a diamond for each round left, *noise* a stroke for each,
    twelve to a row, with a line under the first three: three or fewer is
    low, and the count turns amber and says LOW. No full load is sent, so
    none is drawn - the stack shrinks as rounds go.
  - *Hydrogen* is an upright tank, *quantum fuel* a long smooth tube, *boost*
    eight chevrons; under the game's critical line boost goes red, its unlit
    chevrons outlined red, and CRITICAL is written under it even on the
    overlay, where other notes are left out.
  - On foot, *health* is a cross filling from the bottom, *heart rate* a trace
    of two seconds with as many beats on it as the heart makes in that time
    (a number and a pulse mark, not a share), *food* five rations, *water* a
    drop, *oxygen* five bubbles, and *outside* a thermometer on the drawing's
    own scale of -100 to +100 °C with 0 at the middle tick.

  A form that needs a number the game did not send gives way to the figure
  alone (the seat's speed from the logs has no scale). No two readings in one
  card share a form, and the tests hold that (`NowGaugeFormTests`). Nothing
  moves, so there is nothing for reduced motion to stop. The panel keeps its
  rings: its gauges sit under the ship's picture, which already says what
  they belong to.

  Rendered with the stand-in harness on the overlay at 380, 480 and 520 px
  wide (normal, compact and tiny densities: density changes the card's
  padding, not the forms) in cruise, a fight (faces 45/100/86/29, hull 85%,
  boost critical, 4.5 g, decoys 5 and noise 2), open space, a ship that
  sends no faces and no boost, and on foot; and on the Now page at 1600 and
  900 px, where the card is a third of the width - there, when the card is
  under 400 px wide, three or four readings go two to a line rather than
  running their labels together.
- **Quantum Wake's layout.** A browser new to the page gets the headline,
  contract, panel and the cards that hide themselves until there is
  something to say (target, fracture, refinery, cargo transfer, trip,
  checklist, event). The instruments, status, briefing, live feed, server,
  party, screen, earnings, job and trade cards start in the hidden tray. A
  browser that arranged the page before keeps every card as it had it; only
  the new cards arrive hidden (`qw-now-known-cards`).
- **The overlay** has no room for the panel, so its console part is the
  headline, the contract, the gauge cards and the lights, ahead of the
  instruments as the tiles were. The cards follow the `console` entry of
  the overlay layout; no layout needed changing.

Checked against the stand-in game (`--telemetry-mock`, held at 56 s with
four faces and a heading set) and this install's game files, at 1440, 820
and 390 px wide, flying and on foot, and the overlay before and after.

### Tonight so far and Money tonight (1.4.12)

The right two fifths of a wide Now page, beside the panel, in the flight
record's brass: they are the pilot's own record, not a reading.

- **Tonight so far** is this session (from the log's session start) told
  oldest first, so it reads as the evening did and its last line, the
  latest, sits beside the money. The newest eight are shown and the rest are
  counted ("24 earlier lines in the logbook"), with a link to *Flight →
  Logbook*. With telemetry, the logbook
  (`/api/telemetry/logbook?days=1`) gives the ship, seat, places, jumps,
  contracts, crime stat and the game's events, said as sentences, a ship and a seat written at one moment as one ("Into
the Hornet F7C Mk II, pilot seat", "Left the ship, on foot"); the live
  feed adds what the logbook has no topic for: purchases and sales with their
  amounts, payouts, completed contracts, deaths and downs. Where both say the
  same thing (a death, a completed contract) the log's line is kept, since it
  says more. Without a logbook the feed alone tells it, and the card says
  what telemetry would add. Nothing is ever filled in.
- **Told as legs (1.4.38).** With the logbook it is no longer a list of
  lines but the evening in legs (`tonightStory` in `web/app.js`): on foot at
  a place, a flight in one ship from somewhere to somewhere, a spell in the
  main menu, each with its time, how long, the money moved in it and a few
  sentences. On the first real 5.0 evening (2026-12-19, 21:19 to 00:34
  local) its 577 logbook lines, 52 of them seats and 15 ships, are 12 legs.
  Out of the seat for a minute or less and back into the same ship is the
  same flight ("Out of the seat 2 times, 41 s in all, on EVA"); a vehicle
  sat in for under two minutes, going nowhere, is a line in the stop around
  it (the Ursa Medivac, the Pulse and the Cyclone at Area18). A trip is one
  sentence, jumps within a minute of each other one trip, and it times from
  aligning to the game naming the place it was for, because quantum alone
  can be over in two seconds (03:07:25.7 UTC aligning for Port Tressler,
  idle at 03:07:27.2, the station named at 03:08:19.0: "53 s from aligning
  to arriving"). A missile or hit warning, or anything flashing, is one
  sentence with the countermeasures fired from two seconds before it to five
  after it went out, joined by time and never by a cause: "Missile warning
  at 00:31 by Comm Array ST2-28, Cellin, for 6 s; 2 decoys and 2 noise fired
  by the time it went out." Money is per shop with its total. A ship the
  game sent no name for takes the game log's "Left ..." name from within five
  seconds and says so; a `stream` off/on pair is said as a gap. The feed is
  the session's whole timeline (`/api/now/evening`), not the live feed's
  newest 40: that evening had 53 lines, and the 13 the feed dropped ran from
  21:19 to 22:36, the first purchase among them. Ship names come with the logbook (`ships` on
  `/api/telemetry/logbook`). Oldest first, because a story told backwards
  does not read as one; the first leg and the last four are shown and the
  middle opens in place ("7 more legs, 22:04 to 22:59"). While the game
  streams the last leg is the live one, in the blue of a reading; after, the
  card ends with the log's disconnect and the last place named. Without a
  logbook the lines stay.
- **The whole evening, not the list's newest thousand (1.4.52).** The card
  asks `/api/telemetry/logbook?days=1&since=<session start, Unix ms>` and
  gets every line from then on (up to 20,000). It used to read the Logbook
  page's list, the newest 1,000: the first real evening wrote 577 lines in
  3 h 15, so about five and a half hours of play lost its start, and because
  a ship or a seat is written only when it changes, a cut that fell
  mid-flight told the rest of that flight as on foot. The answer carries
  `cut` when lines were left out, and the card then says "the logbook holds
  more of the evening than is told here" rather than "before that only the
  game log was kept", which was untrue of a cut. Still open: a crash and
  relaunch starts a new game log, so the card starts the evening again.
- **Hops the logbook does not name (1.4.50).** A jump with no destination
  in the logbook takes the game log's name for the last target picked after
  the jump before it ended and before this one began (the last of any kind
  since 1.4.52: a station picked after a party member is a number, names
  nothing, and no longer leaves the jump told as his), and says whose name it is
  ("Quantum from Crusader for a party member, as the game log names the
  target, out after 17 s at Comm Array ST2-28."). A newly picked target
  starts a trip of its own rather than joining the one before. A number is
  never a name. On SC 5.0 every route line names its target by entity id
  (all 9 targets picked on 2026-12-19 were numbers, against 1,415 named
  ones in the 358 logs before 5.0), so the only names to be had are the
  party markers'. His evening's 10 hops, in local time: 6 arrive where the
  logbook names; 2 have a destination only the game log names, both party
  members (one came out at Comm Array ST2-28, the other still in Stanton
  System); 1 (00:09, 3 min) had no target picked since the jump before it,
  so neither source gives it a destination; and 3 came out where nothing
  names more than Stanton System (00:07 for Crusader after 6 s, 00:09, and
  the party member at 00:11). In quantum the logbook's place drops to the
  bare system and stays there until Crusader at 00:28, and the game log's
  location lines in between carry only hashes (1041448922 to 1902223495).
  Those stay as literal as the record. Why the
  drive came out at 00:07 and 00:11 is not said either: see
  `docs/untapped-signals.md`, section 12.
- **Read as a story (1.4.47).** A switch in the card's head, *Legs* and
  *Story*, remembered per browser (`qw-tonight-telling`), legs by default,
  reads the same evening as paragraphs (`tonightProse` in `web/app.js`).
  The prose is written from `tonightStory`'s legs and nothing else: each
  leg's kind, places, start and length open its part ("At 22:04 you were in
  the RSI Constellation Mk V Centaurus at New Babbage, and 7 min later at
  Port Tressler."), and its sentences follow in a second wording that
  `tonightStory` writes beside the first, from the same values at the same
  line ("You jumped from New Babbage to Port Tressler: 53 s from aligning
  to arriving."). So the two readings cannot disagree, and a test checks
  that every sentence and every length of the legs is in the prose. A stop
  ashore after a flight or after the menu is told in the flight's paragraph
  ("Then you were on foot at Port Tressler for 7 min."), so his evening's 12
  legs are 7 paragraphs. Sentences are joined by when, never why: the cause
  words test (because, so that, therefore, forced, to escape and the rest)
  runs over both readings. "You were in" a ship, never "you flew" it: the
  seat may not have been the pilot's. A stop that paid more than once is
  totalled ("In all 542,686 aUEC went out."), as its heading is in the legs.
  The page shows the first paragraph and the last two, the overlay the last
  one, and the middle opens in place.
- **On the overlay (1.4.45)** the card tells the same legs by the same
  function. Until then the widget never loaded the logbook and showed the
  game log's last five lines, which on his evening were "Quantum to
  1004158582810", "Quantum to 991513291448", "Quantum to 990899243347",
  "Quantum to 991513407934" and "Disconnected". It shows the last two legs,
  with the ten before them folded into one line that opens them in place, in
  the widget's sizes (the lines' 34 px time and 14 px icon columns, 11 px
  sentences). On the 330 px widget the evening's last leg, the Hornet flight
  with its seven sentences, is about 330 px tall. Its cost is kept to the
  page's: it asks at most twice a minute, only for the cards its layout
  shows (Tonight the logbook and `/api/now/evening`, Money the ledger), not
  before the layout has said which, and not while the window is hidden. The
  story itself is told again only when the logbook or the feed has been
  fetched again, or every ten seconds while the last leg is the live one;
  before, the page told it afresh on every frame of the stream.
- **Money tonight** is the balance (the Ledger's reading: live from the game,
  or a screenshot, or an estimate carried by the log since), the rate while
  the game streamed and where the money came from in the Ledger's own kinds
  (`/api/ledger/money?days=1`), *Not in the log* included as it is. The
  balance record has no "tonight", only streamed spans, so the period is
  said as it is: the last 24 hours, with this session's span beside it when
  one is running. With no balance record, the trading rate from the logs is
  shown and called a floor, as the Earning card calls it. The cash pill in
  the headline stands down while this card shows.
- **Performance** (1.4.7) can be
  added to Now from the hidden cards; it says how to turn the game's debug
  info on when nothing is sent.

Both cards load on entering Now and at most twice a minute after; they are
redrawn only when what they say changes.

### Layouts (1.4.13)

"Give a layout but let the user build his own and save the layout"
(Nicolas, December 2026).

- **Quantum Wake's layout** is the page as it ships: the headline, the
  contract, the panel, the evening and the money, the cards that show only
  when they have something, and the flight record. Every other card waits
  under *Add a card*.
- **Edit layout** frames every card with its name, a handle to drag, up and
  down buttons (a tablet has no drag and no arrow keys), Hide, and the fold.
  The handle also takes the arrow keys. A card that hides itself when it has
  nothing to say still shows while editing, as a frame saying so, so it can
  be put where it should appear. *Add a card* opens under the grid with
  everything hidden. Outside editing only the fold is on the cards.
- **Saved layouts** have a name and *Use it while*: any time, flying, in
  combat, mining, salvaging, scanning, driving or on foot. *Save layout*
  keeps the page as arranged under that name; renaming the one being edited
  replaces it. *Cancel* puts the page back as it was, *Back to Quantum
  Wake's* starts again from the shipped layout, and *Delete this layout*
  removes a saved one. The picker in the headline switches between them.
- **Written whole (1.4.54).** `now-layouts.json`, `action-layouts.json` and
  `display-layouts.json` were rewritten in place, so a crash part-way left
  half a file, the next start read that as no layouts, and the first save
  after it wrote an empty list over what remained. `LayoutFile` writes
  beside and moves over, and a file that will not parse is copied to
  `<name>.unreadable` before anything can write over it. Found by review,
  not by a lost layout: no install has reported one.
- **Following the game.** With *Follow the game* on, a saved layout made
  for what the game says the pilot is doing is worn while that lasts, and the
  picked one comes back after; the picker says *wearing ... while ...*. With
  no layout for the situation, the situation's cards lead as in 1.4.4, now
  after the contract, the panel, the evening and the money rather than
  above them. Nothing moves while the layout is being edited.
- **Where they are kept.** The layouts are the app's
  (`now-layouts.json` in the data folder, `GET`/`POST /api/now/layouts`),
  not one browser's, because Nicolas runs the page on a second screen and on
  tablets: a layout built at the desk is there on the tablet. Which layout a
  screen shows is that browser's own choice, since a tablet by the stick and
  a monitor across the desk want different things. Saving happens on the PC:
  the app takes no writes from the network except a paired tablet's presses
  (`LanGuard`), so a tablet can wear any layout but not change one, and the
  editor says so when a save is refused. Each layout
  also has room for a card's chosen look (`variants`), unused in 1.4.13.
- **A page arranged before 1.4.13** keeps its arrangement as its first saved
  layout, *My layout* (or *My layout 2* when another screen already brought
  one), picked, once. A fresh browser gets Quantum Wake's and no layout of
  its own.

### The ship panel in motion (1.4.14)

"We could have a ship like moving slow fast kinda animated" (Nicolas,
December 2026). The panel moves only to say what a reading already says;
nothing in it is a number of its own.

- **Speed.** Streaks run past the hull, more of them and faster the
  further the speed sits up the speed gauge's own scale (the same
  `QwMfd.speedScale` the gauge draws, in fifths). The engines glow behind
  the tail by the same measure. Stopped, nothing streaks and nothing glows.
- **Boost**, when the stream says it is engaged: a longer, whiter flame and
  a ring that pulses round the hull. Not while stopped.
- **Climb**: chevrons beside the hull drift up or down, three of them at
  20 m/s or more. Under half a metre a second there are none.
- **Heading**: a compass ring turns under the nose, with a notch at the top
  for where the nose points. Only when the game sends a heading, which it
  does near a planet and not in space; an absent heading draws no compass
  rather than north. There is no pitch or roll: the stream sends neither.
- **Shields** stay as 1.4.11 drew them, one arc per face.
- **Looks**, chosen in the layout editor under *Ship panel* and saved with
  the layout: *Moving*, *Still* (the same picture with nothing moving; the
  heading still turns, being a reading), and *3D model from the game files*:
  the hull from the install, painted, from straight above with the nose up
  (`viewer3d.js` `mountLoadout`, without the MFD's flat planform shade). It
  is drawn once and then still: no turntable, no render loop. The flat
  picture shows while it loads, and stays if the install has no model the
  viewer reads or the browser has no WebGL.
- **When nothing moves.** Everything is CSS on one node the panel keeps
  between redraws, so fifteen redraws a second change a few attributes
  rather than restarting the animation. It all stops with the look on
  *Still*, in the overlay, while the tab is hidden, and when the system asks
  for less motion (`prefers-reduced-motion`).

Checked against the stand-in game at 24 m/s and at 1,180 m/s with boost,
and the 3D look against this install's Hornet F7C Mk II, rendered in
headless Chrome with software WebGL. Boost and heading are 5.0 telemetry
fields. The first real recording (2026-12-20) sent heading in 31,793 of
31,799 in-ship frames and boost reserves in all of them, but never
`boost.engaged`: proto3 leaves a false flag out, so either the pilot never
boosted or it is not sent. Boost engaged is still unseen.

## The Actions page (1.3.76)

*Actions*, beside *Now*, is the Stream Deck's command catalogue as touch
keys, for a second screen or a tablet. It reads the same `/api/streamdeck`
list the deck page builds profiles from. There is one deck per top-level
folder, with the folders that open from it (`parents`) as panels of their
own, plus On foot from the Follow Me situation's default keys. Live readings
are left out; they are the console's.

- **Lamps** come from `/api/streamdeck/state`'s `lit`, keyed by game
  action, polled once a second while the page is on screen. They are the
  same lamps the deck keys show.
- **Following** opens the deck for the situation that state reports, using
  the same mapping as Follow Me (1.3.71). Picking a deck by hand turns
  following off and is remembered.
- **A press** is `POST /api/game/press` with the command's game action.
  The game runs it if it can; otherwise the pilot's key is pressed with
  the hold the binding asks for. The key is only sent while Star Citizen is
  the window in front (`WindowsGameKeyboard`), so a tap on this PC that
  moves the focus to the browser is refused, and the page shows the reason
  under the deck instead of failing silently. A command without a binding
  is drawn greyed out and cannot be pressed.
- **From another device** the LAN guard keeps the API read-only, so a
  tablet that is not paired sees the keys and lamps, but a press is
  answered 403 and the page asks for the pairing code instead.
- **Not in the overlay yet.** An overlay that accepts clicks takes the
  focus from the game, so its key presses would be refused like a browser's.
  It needs the game brought back to the front before the key goes down.

### Pairing a tablet (1.3.77)

There is no login, so off the PC the server is read-only (`LanGuard`).
Pairing opens exactly one write, `POST /api/game/press`, and only for a
device that proved it was in front of the PC.

Off the PC it also answers only to its own name (1.4.52,
`LanGuard.NamesThisMachine`): the address in digits, which is what Settings
prints for a tablet, the PC's Windows name, or that name with `.local`. The
loopback guard already refused a Host naming another site, which is DNS
rebinding to 127.0.0.1; with the network switch on the same trick worked
against the LAN address, where a page the pilot was reading could point its
own name at 192.168.x.y and read the history as same-origin. A router's
suffix (`pc.lan`) is refused too, because a name that merely ends in the
PC's is one anybody can register. Not tried against a real browser's own
local-network prompt, which may also stop it.

Reads stay open to any page (it cannot see the answer), with one exception
since 1.4.53: `/api/models/*` refuses a request a browser marks
`Sec-Fetch-Site: cross-site` (`OriginGuard.HeavyForAnotherSite`). Those reads
unpack a hull's meshes, tens of megabytes each, and an `<img>` on any web
page could start one for every ship in the game while the pilot flew. The
outline endpoint's `?from=model` is closed the same way and to tablets
(1.4.52). Left as it was: `OriginGuard` does not compare ports, so a page
served from another port of localhost can still write.

- **Listening.** *Let devices on this network open Quantum Wake*
  (`POST /api/tablets/network`) is kept in `tablets.json` and binds every
  interface from the next start, the same as `start.ps1 -Lan`; the desktop
  app had no other way to do it. The panel says when a restart is pending,
  and lists the PC's IPv4 addresses once it is listening (169.254 ones are
  left out, since they mean DHCP failed).
- **The code.** `POST /api/tablets/code` (PC only) makes six random digits
  that live five minutes, work once, and are dropped after five wrong
  guesses. Someone guessing has a one in two hundred thousand chance, and
  only while the code is showing.
- **The secret.** `POST /api/tablets/pair` is the one write open to other
  machines. The code is the proof. It answers a 32-byte random secret,
  which the device keeps in its browser and sends as `X-Quantumwake-Tablet`
  on each press. It is a header rather than a cookie, so another site's
  form cannot carry it. Only the SHA-256 of the secret is written to disk.
- **Forgetting** (`DELETE /api/tablets/{id}`, PC only) stops the secret at
  once. The device's next press is refused; it drops the secret and shows
  the code box again.
- **What a device sees of it.** `GET /api/tablets` from another machine
  answers only whether that device is paired. The code and the list of
  devices are the PC's.

### Power pips and Your keys (1.3.78)

- **Pips** are a panel at the head of the deck that holds the Power folder,
  and of Combat. Each column is `/api/streamdeck/state`'s `live.pips-*`
  face. That is the power screen's last reading from `LiveScreenService`;
  telemetry has no pip counts, on LIVE or 5.0. The ▲ and ▼ are the Power
  folder's own `pip_*_up` / `pip_*_down` presets, so they press, and are
  greyed out, exactly as those keys do. A stale reading is dimmed. With no
  reading the panel says whether the screen is unmarked or just unread.
- **Your keys** is a deck of command ids kept in `localStorage`
  (`qw-actions-mine`). The picker searches the whole catalogue: each word
  has to start a word of the label, group or action, so "light" finds
  Lights and not Flight. Keys with a binding or a game route come first,
  one entry per game action, at most 40. It stays in the browser because
  a tablet cannot write to the server, and it is usually someone's own.

### On a phone (1.3.79)

Under 560 px the deck chips are one row that scrolls sideways rather than
wrapping; at 390 px, wrapping took four rows before the first key. When
following moves the deck, its chip is scrolled into view once per change,
not on every one-second redraw, so a pilot's own swipe is not undone. Keys
go three to a row at 78 px tall, and the pairing box and button run the
full width. Pairing is the same for a phone as for a tablet;
`actionsDeviceName` already tells an Android phone from an Android tablet.

### Your own grid (1.4.26)

*Arrange* lays a deck out by hand, as the Stream Deck page does for a
profile: a grid as many keys wide as the pilot sets with *Keys in a row*,
read row by row, with any gap left in it kept as a gap. It starts from
the deck as Quantum Wake draws it, each panel beginning a row, at as many
keys a row as stand on that screen; one empty row stays open below while
arranging so there is somewhere to move a key to.

- **Nothing presses while arranging.** A tap picks a key up and a second
  tap puts it down: on a key the two swap, on a gap it moves there. The
  mouse drags after 6 px. A finger has to rest on the key for 300 ms
  first, so a swipe still scrolls the page; in a headless touch test a
  swipe from the first key to the fourth moved nothing, and the same path
  after a rest swapped them. Each cell is a button, so Enter picks a key
  up and puts it down; the arrows move a picked-up key, Escape puts it
  down where it is, and Delete takes it off.
- **Saved by name in the app** (`action-layouts.json`, `GET`/`POST
  /api/actions/layouts`), as the Now page's layouts are, so a grid built at
  the desk is on the tablet too. Which layout a screen wears is that
  browser's choice. A tablet cannot write to the app (LanGuard), so what it
  arranges for itself is kept in its own browser as *This screen's own*.
- **A key the app adds later joins the grid.** Each deck remembers the keys
  it held when it was arranged; one that is new since is put after the
  last key, and one the pilot took off stays off.
- **A grid keeps its shape on every screen.** A ten-wide grid made at 1440 px
  scrolls sideways on an 820 px tablet rather than rewrapping into a shape
  nobody arranged. Its keys do not shrink below 96 px (88 px on a phone):
  at 64 px, the first floor tried, *LANDING* and *QUANTUM* broke mid-word.
- *Back to the default* returns one deck to Quantum Wake's own order;
  the pips stay where they are and are not part of the grid.

### Suggested layouts (1.4.39)

The layout picker offers **Suggested by Quantum Wake** between *Quantum
Wake's* and the pilot's own: Cargo run, Dogfight and Essentials, and since
1.4.44 Mining run and Salvage run, which come from the game's commands rather
than from this install's history. They are the same five as on the Stream
Deck page, read from the same
`/api/streamdeck` answer (docs/stream-deck.md, *Suggested groupings*), so the
two cannot drift.

- **Wearing one** makes its folders the decks, one chip each, then the app's
  folders it keeps (Dogfight keeps Power and Shields under Ship Systems), then
  *Your keys*. A key in one of its folders is not also in its own deck.
- **Following** opens the folder that follows the situation first: Cargo
  run's *Take-off & landing* while flying, its *Trouble* in a fight, *On foot*
  on foot; Mining run's *Laser* in mining mode and *Prospect* while scanning. The pips lead a folder that follows a fight, as they lead Combat.
- **Live readings** in a folder draw as the deck's live key does, from the
  same face in `/api/streamdeck/state`. One with an action presses it.
- **A command from the game's whole catalogue presses its own id**
  (`actionsPressable`, 1.4.44). `/api/streamdeck` names an `action` only for
  a preset or a live key, so until 1.4.44 every catalogue key was greyed: on
  this install 11 of the 13 keys of Quantum Wake's own On foot deck
  (flashlight, helmet, holster, the weapon slots and the rest, each with a
  key bound). The other two, mobiGlas and Star Map, and the Mining run's Set
  Mining Operator Mode carry the deck folder they join in `folder`, and drew
  as folder keys that opened nothing; a folder key is now only `folder: true`.
- **Arranging one** never changes it. The name box starts as "My Dogfight",
  a suggestion's own name is refused, and what is saved carries the folders,
  the kept list and where it came from (`ActionLayout.Sections`, `Keep`,
  `From`). A layout from before 1.4.39 has no kept list and keeps every deck.
- **A folder inside a deck** is a folder key in that deck, and has no chip of
  its own. Tapped, it opens, with a way back above it, and its deck's chip
  stays lit.

### Folders of your own (1.4.40)

While arranging, *+ New folder* makes one: a name, a picture from the same
14 folder icons the Stream Deck page offers, and where it goes: *Its own
deck* (a chip of its own) or *Inside* the deck on screen (a folder key there;
since 1.4.51 a folder can open inside one of his folders too, three levels
at most, docs/stream-deck.md *How deep a folder goes*). A key picked up when the folder is made goes into
it. A key put down on a folder key moves into that folder. A folder key
picked up shows *Open folder* to arrange what is inside. Taking a folder key
off removes the folder, and its keys go back to their own decks; a key
taken off one of the pilot's folders goes back to its own deck too. Unbound
keys inside stay greyed, live readings work inside as they do anywhere.
The folders are saved with the layout as `ActionLayout.Sections`, the shape
the Stream Deck page saves, so a tablet wearing the layout gets them too.

Since 1.4.46 the form asks for a **category** from the fixed list the Stream
Deck page uses (docs/stream-deck.md, *Categories and pictures*), and the
picture comes from every icon the deck's keys are drawn with, grouped by
category and drawn in the chosen category's colour. The folder's chip
carries a bar in that colour, its folder key draws in it, and the pilot's
decks stand with the others of their category.

Since 1.4.49 *Where* offers every deck the folder can open from, not only
the one on screen (`actionsFolderHosts`): each chip's deck, the app's and his
own, in chip order, with the deck on screen picked to start with. Your keys
and On foot are left out, since the Stream Deck has no folder for either.
Since 1.4.51 his folders a level down are offered too, each after its deck
by the way to it (*Inside Laser › Cracking*), but not one already three
deep, the folder itself, one inside it, or anywhere a folder it holds would
end up deeper than three. A folder opened inside another leads with the way
back to the one it opens from, and its top deck's chip stays lit.

A tablet wears a suggestion as it wears any layout. Arranged there, the copy
is kept as *This screen's own*, since a tablet cannot write to the app.

### What the pre-release review found (1.4.56)

Seven faults in arranging, none met in use because the page had not been
used yet; each has a test in `ActionsArrangeKeepsTests` that goes through
the page's own handlers (the earlier tests set state directly, which is how
these got past them).

- *Where* in the folder form was rebuilt from the form's state on every
  render, the page renders every second, and nothing wrote the pick back:
  it reset within a second and closed an open dropdown. The pick is kept and
  the list rebuilt only when its options change.
- A key leaving a folder (the folder removed, or the key taken off it)
  stayed in its deck's `seen` list, so the grid took it for one taken off on
  purpose and never placed it again. Keys coming back are forgotten from
  `seen`, and a folder key is never read as taken off.
- *This screen's own* layout was loaded as `{ name, decks }` only, so a
  tablet's copy of a suggested layout lost its folders on reload, and the
  next save made that permanent. It now loads what it saves.
- Saving under a name another layout already had replaced it silently. A
  default name is numbered ("My layout 2"), and a typed name that matches
  another layout needs a second press on *Replace <name>*.
- A key dragged onto a folder key swapped with it where a tap moved it in;
  a drop now does what the tap does. A drop after a keyboard Save threw.
- The 25th folder and the 65th key in one are refused with the reason.

## The cockpit display's modules (1.4.41)

"It would be nice to be able to select different cockpit modules, some
adapting depending on what the user is doing, like on foot, in ship"
(Nicolas, 2026-12-20, on seeing the display). The display (`/display.html`,
docs/plan-display.md) was one fixed picture that changed by itself between a
ship, a fight and on foot. It is now a set of modules, and the pilot picks
which show in each situation.

- **Modules.** Headline, tracked contract, flight (speed, height, climb),
  quantum drive, the ship picture (on foot, the figure in its health ring),
  protection, gauges, warning lights; on foot vitals and the suit line; and
  three new small cards a ship can show beside the protection readings:
  **target** (the lock read off the screen: name, stance, range closing or
  opening, its speed, how hurt it looks, EM, IR and cross-section),
  **guns** (each gun by name, ready, powered or off, the one that will not
  fire first) and **power** (which systems are switched on, struck through
  when off, and the pips when the power screen is read).
- **Situations** are the ones the app already tells apart: *in a ship*
  (cruising, in quantum, on a pad), *in a fight* and *landing* are the
  MFD's three FLIGHT views (`QwMfd.flightStep`), and *on foot* is the
  display's own foot mode. Nothing new is guessed to choose between them.
- **Quantum Wake's set** for each situation is the display as it was in
  1.4.36, so a pilot who never opens the settings sees nothing move. The
  three cards start off everywhere.
- **Where a module goes is the window's shape, never the pilot's.** A
  module switched off takes its track with it (`QwDisplay.grid`): with the
  flight readings and the headline off in a fight, the ship and protection
  share the width and the ship grows into it. A card the window has no room
  for is left out, power first and the target last, and the settings say
  which.
- **The settings** are a panel down one side, behind the gear as before,
  and only there when the desktop window is unpinned. It has a tab per
  situation (a green dot marks the one the game is in, an amber bullet one
  changed from Quantum Wake's), a tick per module with one line saying
  what it shows, *Back to Quantum Wake's for this situation*, a name and
  *Save*. While it is open the display is drawn smaller beside it, laid out
  exactly as at full size, so each tick shows at once. A situation the game
  is not in - often all of them, at the desk with the game closed - is drawn
  from example readings, and the display says *EXAMPLE · not your readings*
  over it.
- **Saved by name in the app** (`display-layouts.json`, `GET`/`POST
  /api/display/layouts`), as the Now page's and the Actions page's layouts
  are, so a set ticked at the desk is the tablet's too. Only the situations
  that were changed are kept; the rest follow Quantum Wake's. Which layout a
  screen wears is that browser's choice. A tablet cannot write to the app
  (LanGuard), so what it saves is kept in its own browser as *This screen's
  own*, and the panel says so.
- **Not done, and could be:** whole alternative designs of the display to
  choose between (a "minimal" or a "combat" look), rather than modules
  within this one; choosing where a module sits; the cards on foot.

## The Cockpit

"I would want them to be small widget once can have on a second screen
either transparent or not but we should be able to spawn multiple small
windows", and then "the cockpit should be the widget and should be breakable in
different one or just one big one" (Nicolas, 2026-12-31). **The Cockpit** is the
ship's own readings in windows of the desktop app, arranged by the pilot since
1.4.88: several readings in a window, or a small window for each. **The Overlay** is the other thing beside the game, the
dashboard's cards and pages in a panel. What was built, the endpoints and what
it costs are in docs/plan-display.md, *Widgets in windows of their own* and *The
Cockpit page*. What a pilot meets:

- **Cockpit**, beside Now in the navigation. The windows there are and *New
  window* on top; the one picked on a canvas, with every widget beside it to
  drag in and its background, opacity, pin and screen on the other side; the
  windows drawn on the pilot's own monitors; the pilot's layouts and five
  ready-made ones, *One big cockpit* among them. How the dragging works is in
  docs/plan-display.md, *Panels*.
- **Keys beside the readings** (1.4.89): the list beside the canvas has a
  *Keys* side, the Stream Deck's folders and a search over every action, and a
  key is dragged in and sized as a reading is. In its window it is pressed as
  on the Actions page. docs/plan-display.md, *Keys in a window*.
- **The first time**, the page asks how it should be: a new window to build, or
  a ready-made one. Nothing opens until one is picked. Someone who had the one window keeps it.
- **Tray → Show the Cockpit**, and **Tray → Cockpit**: open the page, one big
  or separate, add, change, close, layouts, pin all. Its words for a window
  that is not on the screen are the page's: *waiting*, *put away*, *closed*.
- **Ctrl+Alt+W** hides every window of it and brings them back, beside
  Ctrl+Alt+O, C, F and the arrows for the Overlay and Ctrl+Alt+M for MFD setup.
- **Ctrl+Alt+O** pins the overlay and takes it back; it does not show or hide
  it, which is the tray's and Settings' to do. Pinned, clicks reach the game,
  the game shows through a little and there is no scrollbar. The pin, the
  place and the strip survive hiding it and a restart. While the overlay is
  hidden none of its keys do anything. Unpinning takes the keyboard, since
  that is asking to use it; showing the overlay does not.
- **A lock or a landing** scrolls the overlay to its card, and 20 seconds
  after it is over the page goes back to where it was, unless the pilot
  scrolled meanwhile.
- **The mouse on an unpinned widget** brings up its handle: a strip to drag,
  with solid or see-through, pin and close, and a grip to size it.
- **Settings → Overlay** keeps a switch for it and the way to the page.
- **A pin** survives a restart and lets clicks through.
