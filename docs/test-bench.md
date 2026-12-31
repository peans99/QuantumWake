# Test bench

One command puts the app in front of a pretend game, so a change can be tried
without launching Star Citizen:

```powershell
.\bench.ps1                 # build, start, open the page
.\bench.ps1 -Fresh          # start over with a new fake install and empty data
.\bench.ps1 -Fresh -MyData  # start over with a copy of your own data folder
```

It opens **http://127.0.0.1:31339**, the bench page, and runs a sandboxed copy
of the app on **http://127.0.0.1:31338** (the *Open app* link in the page's
header). Ctrl+C in the script's window stops both.

## What it starts

| Piece | Where | What it is |
| --- | --- | --- |
| Fake install | `%TEMP%\QuantumwakeBench\install\LIVE` | LogSim's logs: 10 earlier sessions in `logbackups`, and a `Game.log` that has run every focused scenario and ends in the world at Port Tressler, written so its last line is now. |
| Data folder | `%TEMP%\QuantumwakeBench\data` | The sandboxed app's own. `setup-done` is written so there is no wizard, and `telemetry.json` is switched on and pointed at the stand-in. |
| Telemetry stand-in | `127.0.0.1:2952` | The mock from [telemetry.md](telemetry.md#the-mock), on 2952 rather than the game's 2942 so it can run while the game does. |
| The app | `127.0.0.1:31338` | `Quantumwake.Server` from the repo's Release build, started with `--path` on the fake install and `QUANTUMWAKE_DATA` on the data folder. |
| The page | `127.0.0.1:31339` | Drives the two above. |

**Nothing of the pilot's is written to.** The installed game is only *read*:
its `Data.p4k`, through `QUANTUMWAKE_GAME_FILES`, so ships, items and places
have their real names rather than raw ids, and its `actionmaps.xml`, copied
into the fake install, so FLIGHT/POWER, the deck and voice show the pilot's
keys. `-MyData` copies the data folder; it never points at it. The copy
leaves out `WebView2`, `text-overlay-backup` and the `sessions*.db` files,
which the app rebuilds anyway because the fake install has its own database.
`-MyMfd` (1.2.121) copies only the settings that put the app on the pilot's
own screens - `mfd.json` (each panel's monitor, place and Cougar),
`overlay-layout.json`, `overlay.json`, `voice-commands.json`,
`live-screen.json` and the Cougar hand-over under `controls` - and does it on
every start, so a panel moved in the real app is where the bench puts it next
time. Never `telemetry.json`, which keeps the bench's endpoint, and never a
session. It is the switch for watching a run on the real MFDs: "I want you to
use my mfd data so I can see it" (Nicolas, 2026-12-04).

`-Fresh` deletes the bench folder only when it holds the
`.quantumwake-bench` marker the bench writes, so a mistyped `--dir` cannot take
anything else with it.

The app the pilot normally runs on 31337 is left alone. `start.ps1` stops
every `Quantumwake.Server` before it builds; `bench.ps1` stops only the one
an earlier bench recorded in `bench.json`, by process id and start time
together.

## The page

**Ship and pilot.** The mock's 130 s sortie runs on a loop. A row of scenes
jumps to a moment and pauses there (on foot, powered on the pad, lifting off,
in space, missile lock, final approach...), and a slider scrubs the loop. A
recording made with the CLI's `--telemetry --out` plays in its place.

**Switches.** Every value the app lights a lamp or guards a voice command
from: gear, VTOL, landed, coupled, the four assists, night vision, lights,
the power switches, shields, gimbals. Each has *script*, which follows the
sortie, and the settings it can take. A held value stays until it goes back
to *script*. The right-hand column is what the frame carries now. *not sent*
means the value is at its default, which the game leaves out of the frame
and the mock does too, so a reader has to treat a missing value as 0 or off.

**Gauges.** Speed, radar altitude (and *In space*, which sends the
`float.MaxValue` the game sends out of the atmosphere), vertical speed, G,
hydrogen, boost, oxygen, health, body and outside temperature. Then the
wallet, with *+45,000 (paid)* and *−12,500 (spent)* for the ledger, and the
decoy and noise counts.

**Warning lights.** The ten annunciators, each at any level. MISL and HIT
drive the spoken callouts and PROX the landing follow.

**Events and the menu.** The six game events, sent once; *in the menu*, which
makes the mock send nothing, as the game does; and any path in the schema
held at any value.

**Game.log.** Arrive at a place, quantum jump to one (from wherever the log
last put the pilot), send a notification, log out to the menu, or start a new
session, which moves `Game.log` into `logbackups` under its start time the way
the game does at launch. *Stories* plays any LogSim scenario into the log at
once; hovering one shows what the app should make of it. *Raw lines* appends
whatever is pasted, stamped now unless a line brings its own `<stamp>`.

## Scenario runs

*Stories* write a whole scenario at once, which tests what the app makes of a
finished log but not what it does while one grows. A *run* (1.2.89) plays a
scenario live: each step's `Game.log` lines are written at its moment, and
the 130 s sortie is flown alongside, so the Now page, the MFD, the deck lamps
and the callouts move the way they would in an evening in the game. Speed is
1×, 4×, 10× or 30× (anything from 0.25 to 100 over HTTP).

| Run | 1× length | What happens |
| --- | --- | --- |
| `combat-sortie` | 184 s | On foot at New Babbage, a Covalex recovery accepted, seated and lifting off, a jump to microTech L1, missile lock and hits (MISL, HIT, SHLD), a pirate kill and a destroyed Cutlass, the pickup step, the jump home, landing, *Contract Complete* and the +45,000 balance. |
| `cargo-haul` | 126 s | 16 SCU of Quantainium bought at New Babbage for 9,600, flown to Port Tressler and sold for 12,480; the telemetry balance is held at each receipt (1,250,000 → 1,240,400 → 1,252,880). |
| `busy-evening` | 298 s | Made to be looped (1.2.107): New Babbage, a Covalex recovery, 16 SCU bought, thirst 18 and hunger 20 (hydration and glucose callouts), lift-off, night vision on with lights off and gimbals locked, shields off with SHLD lit, a jump to microTech L1, MISL/HIT/SHLD with COOL and WPN lit, two kills, hydrogen 15% (callout) and boost 20%, a jump and a landing at Port Tressler, the sale and +45,000, oxygen 15% at −40 °C with no air (callout), lift-off again, an ambush, death and a medical bed at New Babbage, where the next lap starts. |
| `systems-drill` | 78 s | Made to be looped (1.2.120), for watching lamps: seated and powered on the pad at New Babbage, doors open, then shut and locked, then unlocked; lights off with night vision on; gimbals locked and decoupled; weapons off with no gun ready and WPN lit; shields off with SHLD lit; coolers off with COOL flashing; engines off with THR lit; RADR and QDRV lit; decoys 4 and noise 0; then every switch back. |
| `bounty-hunt` | 160 s | A real Bounty Hunters Guild contract (1.2.120), the generator, contract, definition id and notification wording copied from a 2026-06-02 log on this machine: *Verified Bounty: Hank Marlow* accepted at New Babbage, lift-off, a jump to microTech L1, the find, engage and neutralize objectives, heart rate 124, MISL/HIT/SHLD, the target and its Gladius destroyed, *Contract Complete*, +22,500 (a bench number: the pay is not in the log), the jump home and a landing. |
| `survival-trek` | 70 s | Made to be looped (1.2.120), for the You card and the body callouts: on foot at Shubin SM0-22, out with no air at −45 °C, oxygen 90 → 70 → 48 → 32 → 18% (callout), heart rate 88 → 148 with the game's *Stamina* warning, body 36.1 → 34.6 °C, back inside to breathe, hydration 22 and nutrition 26 with the game's *Hunger & Thirst* hint (callouts), then fed, watered and rested. |
| `trade-loop` | 300 s | Three legs (1.2.120): 32 SCU of Laranite Port Tressler → Crusader LEO, 64 SCU of Agricium Crusader LEO → Area18, 128 SCU of Processed Food Area18 → New Babbage, each with a lift-off, a jump and a landing; hydrogen 55%, 30%, then 14% (callout) and refuelled at the end; the wallet held at every receipt, 1,250,000 → 1,260,880. Prices are bench numbers. |
| `shot-down` | 112 s | Lift-off, missile and hits, health 35 then 5 with HIT and PWR lit, the Hornet destroyed, `ACTOR_DOWNED` and an incapacitation, a player death and `ACTOR_DEAD`, then `ACTOR_RESPAWN` and a medical bed at New Babbage. |
| `two-deaths` | 170 s | The two real deaths of 2026-12-29 as they came: seat left, `ACTOR_DEAD` and `ACTOR_DOWNED` in one frame with an incapacitation, the corpse in the log 30 s later, awake with no respawn event; then a death with no downed event. For the live count on `/api/now` (`casualties`). |

How it is put together, and why:

- **The sortie is moved by the run, not left on its clock.** The mock is
  paused and sought forward each tick, so 10× flies the take-off ten times as
  fast, and a thirty-second jump holds the ship in space instead of letting
  the loop land it. Seeking forward is what makes the sortie's own events
  (spawn, enter seat, leave seat) fire as their seconds are crossed.
- **The log's ship is the telemetry's ship.** Quantum lines name
  `ANVL_Hornet_F7C_Mk2_9000000001`, the vehicle the stream sends, so the
  log and the stream agree on what the pilot is in.
- **Each run has its own contract id**, so a run played twice, or after the
  stories, is a new contract rather than a repeat of one the app has seen.
- **Each step goes through the same write as the stories**, so its last line
  lands now and the notification numbering carries on.
- **Starting a run clears what the page held**, so the app sees the run's
  flight, and stops any run already playing. **Stop** lets go of exactly the
  values the run held (a value the page held afterwards stays held) and puts
  the sortie back on its loop. A run that finishes stays on its last frame
  until stopped, as a game left running would.

**Loop** (1.2.107), ticked by default on the page, starts a run again from
its first step when its last is done, until Stop. Between laps everything the
lap held is let go, so a dead pilot's health 0 does not sit over the next
lap's flight, and the lap's contract id is dropped, so each lap is a new
contract rather than completing the last one again. The panel counts laps.
Over HTTP it is `loop=true` on `/run/start`, or `/run/loop?on=` while one plays.

On the bench at 10× (2026-12-03, ports 31448/31449/2962), three laps of
`busy-evening` fed through `QwMfd.followWant`/`followStep` turned the right
frame to Target at each missile lock and the ambush, to Flight only on the
descent into Port Tressler (radar 71 m, −47 m/s), and left it alone on both
lift-offs.

The panel shows the step, the run clock and, under it, every step done with
what it wrote and held. Hovering a run lists its steps.

## The bench is the game

From 1.2.108 the bench starts the app with `QUANTUMWAKE_BENCH_GAME` set to
its own page address, and the app then treats the bench as Star Citizen:

- **The game counts as running.** Every check that asks whether
  `StarCitizen` is running answers yes (`GameProcess.IsRunning`), so
  `/api/telemetry`'s `game.running`, the session's *game running* and the
  controls pages behave as they would with the game open.
- **A press goes to the bench, never to a window.** An MFD button, a voice
  command and, since 1.4.79, a Stream Deck key come to `POST /game/press` as the game action they press
  (`spaceship_movement/v_toggle_landing_system`), with the keys and the hold.
  No key is sent to Windows, so nothing is typed into whatever window happens
  to be in front. Without this the sandboxed server could not press at all,
  because only the overlay supplies a keyboard.
- **A key held under a finger comes in two halves**, `phase` "down" and "up".
  The switch moves on the first, and the list says how long it was held.
- **The ship answers.** The bench flips what the game would flip in the
  telemetry, held over the sortie like a switch on the page: gear and VTOL go
  through *RETRACTING*/*DEPLOYING* for 2 s and then settle, power toggles every
  power system, a decoy or noise launch takes one off the count, and lights,
  decouple, engines, shields, weapons power, gimbals, night vision and the four
  assists flip. Any other action is listed as pressed with no effect. Out of a
  ship nothing moves, as the game ignores a ship's key there. Set the switch
  back to *script* to hand it back to the sortie.

The page lists the last 25 presses and what each did; `/status` carries them
under `presses`. A run that starts clears what the presses held, as it does
for the page.

The variable is only honoured for an `http` address on this machine.

## The game's action calls (1.3.57)

Since 1.3.54 every press the app makes asks the game to run it first
(`TriggerGameAction`, docs/telemetry.md) and presses the key only when the
game cannot. On the bench the game is the telemetry stand-in, and until
1.3.57 it answered OK to anything on its list and did nothing with it: a
gear press through the game left the gear where it was, and none of the
refusals could be reached. `GameSdk` (src/Quantumwake.LogSim/GameSdk.cs)
now plays the game's side of both calls.

- **The list** is every action the bench can show the effect of
  (`BenchPresses.Modelled`, from the same `ActionStates` table the lamps are
  read from; 30 with the stand-in's own), each offered unless
  unticked on the page. Taking one off is how the app is seen getting
  UNKNOWN_ACTION and reading the list again. The names are our own presets',
  never the game's list.
- **An OK moves the ship** exactly as the same key press does, through
  `BenchPresses`, and shows in *Presses from the app* marked *through the
  game*.
- **The answer comes from where the bench is**, in this order: a forced
  answer; Game Telemetry Actions off (answering FAILED unless set otherwise);
  not offered (UNKNOWN_ACTION); a hold on an action that cannot be held
  (HOLD_NOT_ALLOWED); the menu or a load, an open menu, or a downed pilot
  (FILTERED); a ship's action out of a ship (MAP_INACTIVE); the same action
  again inside the debounce, 150 ms unless set, or while its own hold runs
  (RATE_LIMITED); else OK. A refusal carries the reason as the game's
  message, so the app's "the game said no" line says what happened. The
  order is our reading of api.proto's descriptions, not something seen from
  the game; what the game answers with actions off has not been seen at all.
- **The page** sets all of it while the app is connected: actions on or off
  and what off answers, an answer forced on every trigger (any status, or
  none at all, which the app waits a second for), a delay before answering,
  and the debounce. The panel logs the last 40 triggers with the answer and
  what it did.

| Endpoint | Does |
| --- | --- |
| `GET /sdk` | The setup, the actions with which are offered, and the last 40 triggers, newest first. |
| `POST /sdk` | `{actionsOn, offAnswer, force, delayMs, debounceMs}`; `force` is a status name, `NoAnswer`, or null to play the game. |
| `POST /sdk/offer?action=<map/name>&on=` | Offers or withdraws one action. |

Checked 2026-12-18 on ports 31378/31379/3952 with the game closed, pressing
through the app's own `/api/game/press`:

- the first gear press went by key while the app read the list in the
  background, as 1.3.54 does; the next two went through the game and the
  gear went DEPLOYING → DEPLOYED and back;
- with a menu open the press stopped with "a menu is open"; forced
  RATE_LIMITED stopped with "forced";
- forced FAILED, actions off and a withdrawn action each pressed L instead,
  in 3-4 ms; no answer pressed L after 1.01 s.

## Why stories are written twice

The app's "now" for a live session is its newest line, so a story must not
run into the future. Every scenario is a pure function of its start time, so
the bench writes it once to a scratch file to learn how long it runs, then
again onto the end of `Game.log` with its start moved back by that much: the
last line lands now. It also carries the notification and ship numbering from
one story to the next (in `bench.json`), because a second *contract-complete*
starting from the same numbers would repeat ids the app has already seen.

## Scripting it

Everything the page does is plain HTTP on the bench port, so a check can be a
`curl` line rather than a click, and Claude can drive the bench while the
pilot is away:

```powershell
curl -X POST "http://127.0.0.1:31339/log/jump?id=Stanton3_Area18"
curl -X POST "http://127.0.0.1:31339/log/scenario?name=contract-complete"
curl -X POST http://127.0.0.1:31339/tm/set -H "Content-Type: application/json" -d '{"vehicle.state.flight.state.gear":"RETRACTED"}'
curl -X POST http://127.0.0.1:31339/tm/set -H "Content-Type: application/json" -d '{"vehicle.state.flight.state.gear":null}'
curl -X POST "http://127.0.0.1:31339/run/start?name=combat-sortie&speed=10"
curl http://127.0.0.1:31339/status
```

| Endpoint | Does |
| --- | --- |
| `GET /status` | The app's state and console tail, the frame being sent, what is held, the log's tail. |
| `GET /catalogue` | Scenarios, places and event types. |
| `POST /tm/set` | Holds values (JSON path → value); `null` lets one go. A path the schema lacks is refused with its name. |
| `POST /tm/clear`, `/tm/pause`, `/tm/resume`, `/tm/seek?seconds=`, `/tm/event?type=`, `/tm/world?inWorld=` | The mock's controls. |
| `POST /tm/script?replay=<file>` | Plays a recording; with no `replay`, back to the sortie. |
| `POST /log/location?id=`, `/log/jump?id=`, `/log/notify?text=`, `/log/scenario?name=`, `/log/leave`, `/log/session`, `/log/raw` | Writes to `Game.log`; answers with the number of lines and the tail. |
| `GET /runs` | The runs, with each one's steps and length. |
| `POST /run/start?name=&speed=&loop=`, `/run/pause`, `/run/resume`, `/run/speed?speed=`, `/run/loop?on=`, `/run/stop` | Scenario runs; `/status` carries the run's state under `run`. |
| `POST /app/restart`, `/app/stop` | The sandboxed app, e.g. after rebuilding the server with the bench still open. |

Without the script: `Quantumwake.LogSim --bench --help` lists the options
(`--dir`, ports, `--story`, `--backups`, `--game-files none`, `--no-app`).

## Checked

Run 2026-11-30 against this install, with the game closed:

- the sandboxed app came up on 31338 with `/api/setup` answering
  `{"done":true}` and `/api/telemetry` showing the stand-in's endpoint, and
  connected to the stand-in by itself;
- a quantum jump to Area18 from the page put `/api/now` at Area18
  (`confidence: High`) three seconds later, with the ship read from telemetry
  as "ANVL Hornet F7C Mk2";
- holding the gear up on the pad turned `/api/streamdeck/state`'s three
  landing-gear keys `off`.

Runs, 2026-11-30, on ports 31458/31459/2972 with the game closed:

- `combat-sortie` at 10× took 18.4 s. Sampled every ~2.3 s, `/api/now` went
  New Babbage → travelling with the ship read from telemetry as "ANVL Hornet
  F7C Mk2" → microTech L1 Rest Stop → kills 1 → 2 → New Babbage, and the
  telemetry balance went 1,250,000 → 1,295,000 at the end. Out of the seat
  the Now page went back to the log's ship.
- `shot-down` at 10×: MISL went NOMINAL → MAJOR_FLASHING → NOMINAL, health
  100 → 35 → 5 → not sent (0) → 100; `/api/now` then counted one more death
  and one more incapacitation, and its recent events read *Killed by
  AI_CRIM_Gunner_Medium_02*, *Incapacitated* and the Hornet destroyed.
- `/run/stop` left nothing held and the sortie playing again.

At 10× the missile lamp is lit for under a second, so a check of a callout
is better made at 1× or 4×.

`BenchTests` covers the setup, the timing of stories, numbering across
repeated stories, the jump's origin, log rotation, holding and letting go of a
value, a refused path, `--fresh` refusing a folder the bench did not make,
and runs: a cargo haul at 100× writing its steps in order and leaving the
balance at 1,252,880, Stop releasing only what the run held, a second run
stopping the first, and an unknown run refused with its name.

## Limits

- **Screen reading is not simulated.** The OCR path reads the pilot's screen;
  nothing here draws one.
- **A Stream Deck plugin older than 1.2.13.0 still presses real keys when the
  game will not**, into whatever window is in front. From 1.2.13.0 the app
  presses them, so on the bench they come here like the rest. The deck's keys
  carry the port they were built on: build a profile from the bench's own page
  to press at the bench.
- **The page was dead from 1.2.108 to 1.3.57.** A line break inside a string
  in its script was a syntax error, so the page drew and none of its buttons
  or panels did anything; everything here was driven over HTTP. A WebTest now
  parses the script.
- **The sortie is made up.** A Hornet F7C Mk II with plausible numbers; a
  recording is the way to test against what a ship really sent.
