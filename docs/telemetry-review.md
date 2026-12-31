# Telemetry against the logs and the screen: a feature review

Written 2026-12-19, at 1.3.79, for one decision: where the game's own
telemetry now covers a feature, which Game.log or screen-reading path should
be retired so the app stops maintaining two ways to know the same thing.

The rule this applies is Nicolas's: telemetry is the strongly suggested
setup, and when it brings a feature forward, the app uses it rather than a
second technology. This document says, topic by topic, what each source
gives, what would be lost, and what has to be seen working first. Every
retirement is a separate decision; what has been done since is marked in the
table and in the suggested order.

## Where the evidence stands

- **The install runs 5.0.** `Game.log` at 2026-12-19 02:28 UTC reads
  `FileVersion: 5.0.205.33738`, `Branch: sc-alpha-5.0.0`. The app's
  telemetry client connected five times in that session (`Client connected`
  appears 5 times).
- **Telemetry has been on and used for weeks.** `telemetry-wallet.json`
  holds 240 balance changes from 2026-12-01 02:45 to 2026-12-19 03:18 UTC.
  This review first said none of the 275 kept screen readings was a wallet
  reading. That was wrong: a balance is kept inside the reading of the screen
  it was on. Counted on 2026-12-31, 112 of 300 held one; the 27 taken while the
  game was streaming all matched its figure to the aUEC.
- **No 5.0 frame had been recorded** when this was written. One evening
  has been since (the app's recorder, 2026-12-20, 132,775 frames;
  docs/telemetry.md): location, operator mode and quantum travel came in
  it and read as expected, and the only events were ACTOR_ENTER_SEAT (4)
  and ACTOR_LEAVE_SEAT (2). The 4.10 recordings of 2026-11-29 sent no
  `events` section at all. Five more recordings have been made since;
  2026-12-29 has two deaths and a downed in it. **What leans on the respawn
  and spawn events still waits**: neither has ever been sent.
- **The log side, for scale:** the CLI over 151 backups reads 214 deaths,
  85 incapacitations, 3,089 quantum route lines, 1,415 quantum targets and
  3,475 vehicle identifications.

## One distinction decides most of it

Telemetry is **live only**. It knows the present while the game runs with
the switch on, and nothing about last month or the time before it was
turned on. The log parser builds *history* (Sessions, Casualties, the Map
trail, Places, Fleet, the 145-file backfill) as well as the live *now*.

So "retire the log path" almost never means deleting a parser. It means
the **live reading** of Now, the overlay, callouts and gates stops being
inferred from the log or the screen while a fresh frame is present, and
the log keeps writing history underneath. What genuinely goes away is the
inference: confidence levels, timing guesses, OCR loops.

A screen reader is different: it has no history role, so when telemetry
covers what it reads, the reader itself can go.

## Topic by topic

| Topic | Today | Telemetry (5.0) | Recommendation |
|---|---|---|---|
| Ship you are in | Telemetry first, log fallback (`LiveSessionService.cs:844`) | `vehicle.state.class_name` | **Done.** Nothing to retire: the log's ship list is history. |
| Wallet | Telemetry while a fresh frame has the balance; without one, the OCR readers of the mobiGlas, kiosk and refinery balances | `actor.state.uec_balance`, seen working | **Done.** No balance is taken off a screen while a fresh frame has one, and the first read after it is checked against the game's last figure (docs/screen-insight.md, *What stands down for the stream*). The readers stay as the fallback, so nothing was deleted. `WalletSecondLook`'s helpers also serve Mining, Freight and the cargo clock. |
| Crime stat | — | `actor.state.crime_stat` | Telemetry only already. |
| Location (live) | Log state machine with confidence (`LocationStateMachine.cs`, `LocationResolver.cs`, ~1,300 lines) plus the map screen's footer as a cross-check | `actor.state.location`: hierarchy of names, jurisdiction, armistice zone | **Done, decided once on the server since 1.4.74** (`NowWhere`): every surface shows the stream's location when fresh, with no confidence label, else the log's with its confidence. The log keeps building history and place ids, and the briefing, trade advice and flight plan still go by it. The map reader stays: the coordinates have no twin, and its footer is set against the log's guess only while the game names no place. *Open:* whether the hierarchy's ids join the resolver's place ids; the map matches by name. |
| Armistice, jurisdiction | A guess by system (`TerminalPlaces.SecurityOfSystem`) | `armistice_zone`, `jurisdiction` | **New on the console**, replacing the by-system guess live. |
| Hostile territory | The screen's banner (`HudWatch.SeeWhole`) | none | **Keep the reader.** This review first said it could go once armistice was seen. It cannot: the stream says when a pilot is in armistice, not when they are in hostile territory. |
| Quantum travel (live) | Log route and target lines (~110 lines) | state, destination, ETA, remaining distance | **Now's "travelling to" from the stream**, the log for jump history and origin. |
| Deaths, downs, respawns (live) | One settled figure, `casualties` on `/api/now` (`NowCasualties`), beside the log's own counts | `ACTOR_DEAD`, `ACTOR_DOWNED`; `ACTOR_RESPAWN` and `ACTOR_SPAWN` never seen | **Done, with the log still the floor.** An event shows a death about 30 s before the log can and says it is the game's; it never takes one of the log's away. History and "woke up at" stay the log's. *Evidence, six recordings:* 2 `ACTOR_DEAD`, both confirmed by the log; 1 `ACTOR_DOWNED` for 4 incapacitated toasts, so the events cannot stand alone (docs/telemetry.md, *Deaths and downs*). |
| In a cockpit | Screen: the flight HUD text (`HudWatch.cs:59`) | `actor.state.locomotion`, `seat_name`, `vehicle` | **Retire the flight-HUD reader while a frame is fresh.** |
| Incoming missile | Telemetry while a fresh frame carries a working MISL light; the screen's band without one | MISL annunciator | **Done.** Until this change only the voice stood down: the band was still copied and read every second of a fight. Now it is not read at all, and the stream's missile goes to the page and the fight record as well (docs/screen-insight.md, *What stands down for the stream*). One real missile has been seen in a stream. |
| Activity: mining, salvage, scanning | `MiningGate`: `MINING` turns the mining reads on, the hull rule decides otherwise; Follow Me reads the stream already | `actor.state.operator_mode` | **Done, short of trusting it alone.** No real stream has held `MINING`, `SALVAGE` or `SCANNING` yet, so another mode turns the reads off only in a ship that has already said `MINING` since the app started. The frame log says which rule decided. |
| Tracked contract | Log contracts and objectives; Contracts app OCR (~440 lines) | One tracked contract: title, giver, current objective, progress, end time | **Keep both.** Telemetry has one contract, not the list, the rewards, the legs or the outcomes. Use it to *add* the current objective and countdown to the console. |
| Handle | Login line in the log (~15 lines) | `actor.state.player_name` | **Leave as is.** The log also carries the GEID and per-session history; switching saves nothing. |

## What has no telemetry and must stay

From the log: kills and NPC classification, corpse loot, trades, shops and
the ledger, inventory and stash, fleet, party and channel notes, shards,
nearby hulls, the armour worn (the suit check needs it), and all history
and backfill.

On the screen: the target panel and hologram, radar pings, fracture bars,
power pips (telemetry sends no pip counts), kiosk prices, refinery orders,
freight, fleet, reputation, loadout, item tooltips, mission objective
health, and `/showlocation` coordinates from the clipboard.

## The risk of no fallback

CIG has switched telemetry off in PTU builds before (docs/telemetry.md,
*Builds without it*). Every switch above keeps the log or screen path
for when no fresh frame exists, so a build without the stream degrades to
today's behaviour rather than going dark. The two exceptions proposed,
the flight-HUD reader (not done) and the screen balance (done), are retired
only *while a frame is fresh*, so they degrade the same way. Retiring any path outright,
fallback included, is a further step this review does not recommend yet.

## Making telemetry the suggested setup

**Chosen and built: recommended, first, and a standing line. Not ticked by
default.** The three options were:

- **Mark it recommended** in the first-use question and say what is missing
  without it. *Done.* It is also the first thing asked and the first group in
  Settings; it was third and last.
- **Tick it by default** there, still a choice the pilot sees and can untick.
  *Not done.* Each feed staying its own opt-in is an earlier rule, this one
  bends it, and nobody has decided to.
- **A standing line on Now and the console** while it is off, with *Set it
  up*. *Done*, for on-but-silent as well as off, and it can be put away for
  good. What it says in each state is in docs/telemetry.md, *Asked once at
  start*.

Now is also the only page for it: *Flight → Telemetry* and the cards that drew
the same readings were folded into the console and its *All readings*
(docs/telemetry.md, *On the page*).

## What to check in game

One evening on 5.0 with *Settings → Game telemetry → Record the stream to a
file* on (1.3.81), then `--telemetry-check <file>` (1.3.82) for the timeline
beside Game.log, or `--telemetry-replay <file> --only <path>` for one field:

1. `actor.state.location`: the hierarchy's ids and names at a station, in
   space, on a planet, in quantum; whether `armistice_zone` drops when
   leaving a station.
2. `vehicle.state.quantum_travel`: states through one jump, the destination
   name, ETA and distance against the HUD.
3. `events`: a respawn or a spawn, and a down that a medic ends. Deaths and
   seats have been seen.
4. `actor.state.operator_mode`: mining, salvage, scanning, combat.
5. `actor.state.tracked_contract`: tracking a contract, its objective
   changing, the revision counter.

## Suggested order

1. Record the evening above. No code.
2. Location, armistice and quantum travel on Now and the console from the
   stream (the biggest visible gain: no confidence guessing while it runs).
   **Done**: shown since 1.4.4, one resolved answer for every surface since
   1.4.74.
3. Mining gate on operator mode and the screen-balance readers standing down
   while a frame is fresh (both done, see the table); the flight-HUD reader
   the same way (open). The saving is OCR; the fallback code all stays.
4. Live deaths and downs from events. **Done**, set against the log's rather
   than instead of them.
5. The tracked contract's objective and countdown on the console.
6. Whichever onboarding option is chosen above. **Done**, see there.
