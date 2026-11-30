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

`BenchTests` covers the setup, the timing of stories, numbering across
repeated stories, the jump's origin, log rotation, holding and letting go of a
value, a refused path, and `--fresh` refusing a folder the bench did not make.

## Limits

- **Screen reading is not simulated.** The OCR path reads the pilot's screen;
  nothing here draws one.
- **Pressing a key does nothing.** The deck, voice and MFD press keys in the
  game; with no game, the sortie does not react. Hold the switch on the page to
  see what the app would show after the press.
- **The sortie is made up.** A Hornet F7C Mk II with plausible numbers; a
  recording is the way to test against what a ship really sent.
