# The game's local telemetry stream

Star Citizen carries a small gRPC service, `sc.game.telemetry.v1`, meant for
tools on the same machine: a stream of ship, weapon and player state. CIG has
not documented it. Everything below was read out of the installed exe or
measured on this install, unless it says otherwise.

Status in 1.2.79: **the app reads it when switched on** (Settings → Game
telemetry), and shows what arrives on that card. Voice "gear down", "gear
up", "shields on" and "shields off" check through it before pressing
(docs/voice-commands.md), and
Stream Deck keys for the gear, VTOL, decouple, lights, gimbal, power and night
vision, G-safe, ESP, speed limiter and proximity assist light up from it (docs/stream-deck.md). Missile, hits, low hydrogen and low
oxygen are spoken callouts (below). The Ledger's cash on hand is the game's
balance, and moves the logs missed are listed. The ship on Now, the MFD and the overlay is
the one you sit in. The MFD has FLIGHT and POWER pages whose buttons show each switch's state, and FLIGHT turns up by
itself on an approach (docs/mfd-mode.md). The Now page sets the outside temperature
against your suit, and says when you step out of its range. It has been seen working on this install, on foot and in a ship (below).
A mock stands in for the game when it is not running.

## On the page: the console and All readings

Now is the telemetry page. The console draws the readings a pilot looks at
in flight (docs/interface.md, *The Now console*); **All readings**, a folded
card under the panel, lists the rest. Until this change there were three more
places: *Flight → Telemetry* (1.2.118), which drew the MFD's FLIGHT, POWER and
WEAPONS pictures and listed the ship and the pilot, the **Instruments** card
(1.2.113), the same pictures one at a time, and the **Current status** card,
the place, ship and session in words. What each showed, and where it is now:

| Was | Where it is |
| --- | --- |
| Speed, altitude, climb, G, shields and faces, hull, hydrogen, quantum fuel, boost, decoys and noise, warning lights, flight modes, gear, heading, quantum jump | The console: panel, gauge cards, chips. Unchanged. |
| Lights, doors, transformation, guns ready of fitted, which systems are off, quantum drive state, landed and coupled in words | All readings, *Ship* |
| WEAPONS: each gun by name with its state | All readings, *Weapons*, drawn by the MFD's own code |
| Health, oxygen, food and water in the seat; body temperature, heart rate, gravity, outside temperature, air, role, intoxication, the balance to the aUEC | All readings, *You*. On foot the console draws health, heart, oxygen, food, water and outside too. |
| The worn suit against the air, with its range | All readings, *You*; the panel's foot has the short of it |
| The whole chain of places, with where it is from; game mode; game build; why "Wake up at" says what it says; deaths and downs | All readings, *This session*. It needs no telemetry. |
| Performance | The Performance card (below) |
| The telemetry logbook | Flight → Logbook, folded above the timeline |

- Only paths that arrived are listed, and the -273.15 °C loading placeholder
  is not an outside temperature. Pressure is left out: its unit has not been
  established. A gauge sent without a max is shown as the number the game
  sent, with an empty ring, rather than a guessed share.
- The body's rings take the overlay strip's watch levels from
  `ReadingLevels.cs` (health 75%, oxygen 50%, nutrition and hydration 30%; red
  under half of each), so a ring changes colour when the strip starts naming
  it.
- It starts folded, and is remembered per browser (`qw-now-readings-open`). A
  browser that had the status or Instruments card on its page finds it open:
  that is decided once, from the card list the page already kept.
- **Old addresses.** `#telemetry` opens Now. A saved Now layout that names the
  old cards is worn without them. In the overlay the Telemetry tab and the
  retired cards leave their replacement on: All readings wherever one of
  them was on, the console where the status card's parts were, the gauges
  where the Instruments card was. A layout that had none of them grows no
  card (`OverlayLayoutStore`).
- In the overlay an approach still goes to Now and back afterwards, with the
  flight gauges first; the Instruments card did that before.

**One reading for the page.** Now, the Map's live card, Settings and the
Telemetry page each asked `/api/telemetry` on a timer of its own, with its own
copy and its own age for it. They now follow one, and so does the Ledger's cash
card (`followTelemetry` in `web/app.js`):
each says how often it wants a frame, or that it wants none, and the page asks
once at the pace of the most impatient.

| Who | Pace |
| --- | --- |
| Now, in a ship, or with All readings open | 500 ms, as before |
| Now, on foot | 2 s, for the balance; the body comes with the live snapshot |
| Map, in a jump / otherwise | 500 ms / 2 s, as before |
| Settings, with the group open | 1 s, as before |
| Ledger | 2 s, new: the cash card follows the balance |

A hidden page asks nothing. The MFD and the cockpit display are pages of their
own and keep their own poll.

### Performance (1.4.7)

The *Performance* card on Now, waiting under *Edit layout → Add a card*, shows `game.debug`: the game's own
frame rate and frame time, main and render thread times, GPU time, video
memory used of its budget, ping and packet loss, the server's frame rate and
hitches, and the shard. 5.0 sends the block only while *Game Telemetry Debug
Info* is on (Options → Comms, FOIP, VR & Head Tracking, or
`server.game.telemetry.debug.displayinfo = 1`; default off), refreshed "about
once per second" (SDK 5.0.4, types.proto and docs/telemetry-service.md).

- **Not sent, not shown.** Without a `game.debug.` path in the frame the card
  lists nothing and says how to turn the setting on. Each part is a line of
  its own, because the SDK leaves several out on their own terms: `gpu_ms`
  "when the renderer reports none", `vram` likewise, `network` "while not
  connected to a game server", `server` "until the game server has reported
  its statistics", and the shard while there is none.
- **Packet loss is the one zero shown.** It sits inside `network` and a zero
  is never sent, so with a ping in the frame and no loss the loss is 0%,
  which is what protobuf means by leaving it out. Without the ping there is
  no loss line either. This is the decoding of the wire, not an estimate,
  but it has not been seen on a real frame.
- **No thresholds.** The figures are the game's to read; nothing is coloured
  or called out, and there is no console tile, which would crowd the Now page
  for a reading most pilots look at only when something stutters. The
  Stream Deck's GAME key (1.3.55) already shows the frame rate.
- The setting is not one of the lines *Add the lines* writes: it is a debug
  switch with a cost the SDK does not state, so it stays the pilot's choice.

**Unverified:** no 5.0 frame with debug info on has been seen. The decoding
is the schema's, checked field for field against the SDK's protos by
`--telemetry-schema` (0 differences, 1.3.52). Checked against the stand-in
game with `game.debug.*` held on its control port.

## Builds without it (1.2.112, back on in 1.2.116)

**On again from 1.2.116.** Nicolas, 2026-12-04: "lets push telemetry but I
want the user to be able to enable or disable it". It was opt-in all along,
so the property is `on` again and the switch stays for a build that needs it
out. What it was for, and what such a build still does:

CIG switched the service off on the 5.0 PTU (13273298, 25 Nov 2026), and on
3 Dec 2026 there was still no word of it returning. Nicolas, the same day:
no release carries telemetry until that is confirmed. So it is a build
switch, `QuantumwakeTelemetry` in `Directory.Build.props`, set to `off`.

A build with it off:

- has no Settings → Game telemetry group, no start-question row, no user.cfg
  line offered, and no "In the seat" choice on Now;
- never connects, so callouts, the voice check, deck lamps and the Ledger
  balance fall back to what they do with the switch off;
- refuses the switch and the user.cfg button (409), so nothing in the game's
  folder is touched;
- keeps MFD FLIGHT and POWER as pages of switches, with one line saying the
  buttons press them, and no TELEM badge or lamp.

`telemetry.json` is left as the pilot set it, so a build with it on again
reads their old answer. The stamp is read from the started app only. A test
host carries none, so the suites cover telemetry either way, and
`QUANTUMWAKE_TELEMETRY=on|off` overrides it for a running app. The bench sets
`on` for its copy. To bring it back, set the property to `on`, or build with
`-p:QuantumwakeTelemetry=on`.

## What the exe holds

LIVE 4.10.3, `Bin64\StarCitizen.exe` dated 2026-11-19, changelist 13220821:

- Two embedded descriptors, `sc/game/telemetry/v1/types.proto` (7,390 bytes)
  and `api.proto` (626 bytes): 28 messages, 9 enums.
- One call, `GameTelemetryService.TelemetryStream(TelemetryStreamRequest)
  returns (stream TelemetryStreamResponse)`. The request is empty.
- No actions. `ListTriggerableActions` and `TriggerGameAction` are in the 5.0
  PTU exe only (8 references there, 0 on LIVE), so on 4.10.3 the stream is
  display-only. Voice and Stream Deck still have to press keys.
- Three settings in an `SGameTelemetryConfig`:
  `server.game.telemetry.stream.interval.ms`, `.test.data` and
  `.generate.without.clients`. None of them switches anything on. The
  `server.game.telemetry.enabled` that community guides tell people to put in
  `user.cfg` exists only in the 5.0 exe. On LIVE the line is ignored.

## Switching it on (LIVE 4.10.3)

`127.0.0.1:2942` is not a telemetry setting. It is the default address of the
game's general local gRPC host, `SServiceConfigGrpcClientServer`, whose switch
is described in the exe as "Boolean telling whether grpc services are hosted"
and is off by default. One line in `StarCitizen\LIVE\user.cfg` turns it on:

```
grpc.client.server.enabled = 1
```

Measured on this install, 2026-11-29. Without the line, a session that spawned
the player at Rough & Ready opened nothing on 2942, although the log said
`Initializing game telemetry component of local player`. Typing the setting
into the console mid-session did not open the port either. After a restart
with the line in `user.cfg`, the log shows:

```
[User CFG ] grpc.client.server.enabled=true
<Register Service> Service 'sc.game.telemetry.v1.GameTelemetryService' registered
   [sc.game.telemetry.v1.GameTelemetryService]: 127.0.0.1:2942 [Insecure]
<GameTelemetry> Client connected (id=1 total=1)
```

It takes about 14 s from the process starting to the service registering. The
same group also exists as `--grpc-client-server-enabled` on the command line
and `GRPC_CLIENT_SERVER_ENABLED` in the environment. Neither was tried, because
`user.cfg` is enough.

A connection made from the main menu is accepted and nothing is sent: in 35 s
of probing before the player spawned, not one frame came.

`--telemetry-schema` finds the descriptors in whichever exe is installed and
compares them field by field with the decoder's table. On the exe above it
reports 0 differences. Run it after every patch: a renumbered field decodes
without an error, as the wrong reading.

## The 5.0 passphrase (1.3.34)

PTU 5.0.203.55743 (P4 13359551, 2026-12-04) added a passphrase. The exe's
cvar `server.game.telemetry.passphrase` describes it as: "Passphrase that
telemetry clients send as 'authorization: Bearer <passphrase>'. Up to 128
characters. When empty while Game Telemetry is on, the game generates one and
saves it in the profile." `CGameTelemetryBackend::Authorize` checks it, and a
call without it is refused with gRPC status 16, UNAUTHENTICATED. The game's
own unit test requires that it neither starts nor ends with '-'. Its options
page offers it to copy ("Apps must send this passphrase to connect"), with a
Regenerate button that disconnects every app. `TelemetryStreamRequest` is
still empty, so the passphrase travels only in the header.

The profile is `user\client\0\Profiles\default\attributes.xml`, the file
that already held `GameTelemetryEnabled`. The build's
`Data\Libs\Config\defaultProfile.xml` maps the attribute
`GameTelemetryPassphrase` to the cvar. So the app reads it from there and the
pilot copies nothing (`TelemetryPassphrase.Find`). It is read again for every
connection, because Regenerate changes it under a running app. The order is:

1. One pasted into Settings → Game telemetry. It is kept in
   `telemetry.json`, as plain text, as the game keeps its own copy in the
   profile on the same PC.
2. The profile's `GameTelemetryPassphrase`.
3. A `server.game.telemetry.passphrase` line in `user.cfg`, the last one if
   there are several. Which of the profile and user.cfg the game keeps when
   both are set is unchecked.

Without any, the call goes without the header, as LIVE 4.10 has always taken
it. `GET /api/telemetry` reports `passphrase.source` (`typed`, `profile`,
`userCfg` or `none`) and never the value. A refused call is its own link
state, `unauthenticated`, so the page asks for the passphrase rather than
for a restart. The CLI's `--telemetry` probe takes `--passphrase`, or reads
the profile of the install `--path` names, and prints only where it came
from.

**Unchecked:** the PTU has not been run since the passphrase arrived. That
means three things are still unseen. First, the attribute has never been
seen written. Second, nobody has checked whether the game writes it at
start-up or only when the options are saved. Third, a regenerated one may
reach the file late. If the profile copy lags, the pasted one is the way
round.

## What the stream carries

One `TelemetryStreamResponse` per tick, each part optional:

| Part | What is in it |
| --- | --- |
| `vehicle` | Name, class name, maker, kind (ship, ground, gravlev, boat), lights; doors open and locked; ten annunciators (PWR WPN THR SHLD COOL QDRV RADR PROX HIT MISL, each off, nominal, minor or major, steady or flashing); landed, gear, VTOL, transformation; speed, hydrogen and quantum fuel, G meter, boost, altitude, radar altitude, vertical speed, air density, heading; the IFCS switches (coupled, cruise, G-safe, ESP, speed limiter, proximity assist and others); power to each system group |
| `weapons` | Firing preset by index and name, each weapon's name, powered and ready to fire, countermeasures by type and count, gimbal lock and the pip settings |
| `events` | Spawn, death, downed, respawn, entering and leaving a seat |
| `actor` | Health, oxygen, hunger, thirst and body temperature as current and max; heart rate, gravity, pressure, intoxication; on foot, EVA or seated; pilot, gunner or crew; seat name; **aUEC balance**; outside temperature, radiation, breathable air |
| `force_feedback` | Stick resistance and damping per axis, gunfire and stick shaker |
| `turret` | Light amplification |

On 4.10: no position, no location, no target, no cargo, no contract. 5.0 adds
a location and one tracked contract (see *What 5.0 adds*), still no position,
target or cargo; what that means for the log and screen readers is weighed in
[telemetry-review.md](telemetry-review.md). Next to the log and the
screen readers it would give exact values: the aUEC balance a wallet reading
now takes OCR for, the ship the pilot sits in, fuel, and hull and missile
warnings for callouts.

The schema is proto3, so a value at its default (0, false, empty) is not sent.
A missing speed means zero or not sent, and the two look the same. Whether a
whole part is present does tell: no `vehicle.state.flight` means not flying.

## What a real stream sent

**On foot**, 2026-11-29 at 21:14 UTC, 60 s from 10 s after spawning:

- 907 frames, 15.1 a second, 86,838 bytes, so about 96 bytes each. The first
  frame came 176 ms after connecting.
- Every frame carried `actor` and nothing else. 17 paths had a value, and none
  were outside the table.
- `oxygen` is a fraction: current 1 of max 1. `health`, `thirst` and
  `body_temperature` run out of 100.
- `hunger.current` fell steadily (84.4 at the end) and changed in 746 frames.
  `heart_rate` changed 55 times and ended at 111.4.
- `uec_balance` read 10,477,490. The app's last screen reading of the wallet,
  at 06:54 UTC the same day, said 10,500,376, and the log recorded no money
  moving between the two. They agree to 22,886 aUEC (0.2%). The gap is not
  explained, so this is close but not yet a confirmed match.

**In a ship**, the same session at 21:18:49 UTC, 120 s in a MISC Hull B, from
the pilot's seat through take-off from the hangar and out into space:

- 1,903 frames, 15.9 a second, 859,448 bytes, about 452 bytes each. Every
  frame carried `vehicle`, `weapons` and `actor`, 89 paths in all, and none
  were outside the table.
- **Identity.** `class_name` is the record name (`MISC_Hull_B`), not the
  display name. `name` is the entity, `MISC_Hull_B_961684292478`, and its id is
  the same vehicle entity `Game.log` shows being spawned at 21:16:40
  (`SetVehicleSpawningInformations - VehicleEntityId: [961684292478]`). The
  seat comes as `MISC_Hull_B_Pilot_Seat_961684292529` and the role as
  `PILOT`. `manufacturer` was never sent.
- **Take-off**, frame by frame (the recording keeps no clock, so times are
  frames ÷ 15.9): `vtol` went DEPLOYED, RETRACTING (frame 151), RETRACTED
  (181). `is_landed` stopped arriving at frame 193, which is how a false
  shows on the wire. The gear went RETRACTING at 606 and RETRACTED at 710,
  about 6.5 s later.
- **Altitude.** `altitude` read 3.4×10³⁸, `float.MaxValue`, in all 1,903
  frames: a marker for "no reading", not a height. `radar_altitude` read
  7.0 m on the pad, climbed to 59.4 m and turned into the same marker at frame
  451. At that frame `heading` froze at 91.1° and `vertical_speed_indicator`
  stopped arriving, so these are surface instruments that stop in space.
  `atmospheric_density` was 1.2 inside and 0 outside.
- **Speed** went from 0 to 615.3 m/s. `hydrogen_fuel` is a fraction (1 down
  to 0.999). `quantum_fuel` was never sent, so it read zero for the whole run,
  which cannot be right for a Hull B: treat it as missing on 4.10.3.
- **Annunciators.** `prox` flashed MAJOR_ON 8 times between frames 212 and 466,
  while clearing the hangar and station. `thr` went MAJOR_ON for a frame as the
  VTOL started to retract (151) and just after the gear finished (720), then
  stayed on from 1,090 to 1,629.
  In frame 723, `qdrv` went OFF→NOMINAL and `shld` MINOR_ON→OFF together. The
  log has nothing at that moment. Leaving the armistice zone would fit, but
  that is a guess, not something checked. `hit` and `misl` stayed NOMINAL, as
  nothing shot at the ship.
- **Weapons**: two `AMRS_LaserCannon_S3_<entity>`, powered, ready and in the
  preset. Countermeasures were 48 decoys and 5 noise. `preset_name` was never
  sent. `uec_balance` did not move.

**A whole evening**, 2026-11-29 from 21:19 to 23:30 local (02:19 to 04:30
UTC): 130 pieces of 60 s each, recorded by the CLI while he played four Hull B
hauling contracts around Pyro (Starlight Service Station, Ruin Station,
Orbituary). The game closed during the last piece, which got no frames.

- **The balance follows the contracts.** `uec_balance` moved four times:
  11,268,840 to 12,064,590, then 12,860,340, then 13,656,090 (three times
  +795,750), then 13,651,829 (−4,261). Each +795,750 landed within about ten
  seconds after a `Contract Complete` notification in `Game.log` for an
  "Experienced Hauler Needed for Direct Large Shipment" contract, at 03:00:56,
  03:20:43 and 03:57:55 UTC. The −4,261 came at frame 820 of the piece that
  started at 04:07:32, so about 04:08:22 UTC: some 20 s after he took the
  pilot's seat (frame 494), 8 s after `Hangar Request Completed` and 3 s
  after `OnRequestFetchVehicles`. No log line names a charge. Four earlier
  departures from the same pads (03:04, 03:10, 03:40, 03:46) cost nothing, so
  a service paid on leaving, a refuel, repair or restock, would fit; which one
  is not in the log. A fourth contract
  completed at 04:29:54, nine seconds into the empty last piece, so its
  payout was not seen. The ledger had no entry for any of the four.
- **Flight assists: `active` moves on its own, `enabled` does not.** Across
  the evening `ifcs_g_safe.active` changed 29 times and `ifcs_esp.active` 21
  times, while every `.enabled` changed only 8 times, which is the `vehicle`
  section coming and going as he got in and out of seats. So `active` is the
  assist acting at that moment, and a switch's lamp has to follow `enabled`
  (as the MFD and the deck do since 1.2.83). Whether `enabled` follows the
  pilot's toggle is still unseen: nothing says he pressed one.
- **Warning lights seen**: `prox` MAJOR_ON (114 changes, around pads and
  stations), `thr` MINOR_ON and MAJOR_ON, `wpn` MINOR_ON and MAJOR_ON, `shld`
  MINOR_ON, `qdrv` and `radr` going OFF and NOMINAL. `hit` and `misl` never
  left NOMINAL: nothing shot at him.
- **Boost** sent `boost.engaged`, `boost.output` and `boost.critical` in two
  pieces only (112 and 123), and `boost.reserves` fell as low as 0.336.
- **Unchanged all evening**: `altitude` stayed `float.MaxValue`, the
  countermeasures stayed 48 decoys and 5 noise, `gimbals_locked` stayed true,
  and the outside temperature stayed 21 °C, as every seat was in a hangar or
  a station's air. Health dipped once to 98.954.

**On Star Citizen 5.0**, the app's own recording of 2026-12-20 from 02:19 to
04:14 UTC (the pilot's evening of 19 December): 132,775 frames, 31,799 of them
in a ship, an RSI Constellation Mk V Centaurus, from 03:04 to 04:10.

- **Radar altitude is always sent, and is not always a height.** It came in
  all 31,799 in-ship frames: float.MaxValue in 12,943, about 5.946×10¹⁰ m
  (59 million km, slowly changing) in 4,779, and a height from 0.66 m to
  22.6 km in the rest, with one frame of 127 km. Nothing came between 127 km
  and 59 million km. The 4.10.3 recording above had only ever shown the
  float.MaxValue marker, so the pages took that as the only "no ground" and
  printed "59462263.0 km". Since 1.4.20 a radar altitude is a height only
  under 250 km (`RADAR_CEILING` in `web/mfd-core.js`, and the deck's key):
  the top of the high tape's largest scale, ten times the highest steady
  reading, five orders of magnitude under the smallest marker. The marker
  also came near the ground: twice in 65 minutes, for 0.16 s and 1.15 s,
  while flying 300 to 500 m over a surface, so the height can blink out for
  a second on an approach.
- **Height above sea level** (`altitude`) came in 9,610 frames, from 1.1 to
  32 km, and was left out of the rest: it is no longer always the marker.
- **Seen for the first time, and read as the pages expected:** the location
  hierarchy ("Stanton System > Stanton > microTech > New Babbage"), the
  jurisdiction (MicroTech, ArcCorp, UEE) and the armistice flag, quantum
  travel (IDLE, ALIGNING, TRAVELING, COOLDOWN, with destination, ETA and
  remaining distance in 4,978 frames), operator mode (COMBAT 18,572 frames,
  QUANTUM_NAVIGATION 14,061), game state and mode (FRONT_END, LOADING,
  IN_GAME; SC_Frontend, SC_Default; menu open), seat name and crew role
  (PILOT), heading (31,793 frames), the G meter (current in 23,268, max in
  31,796), hydrogen and quantum fuel (31,636 each), the shield level
  (18,058) and four shield faces in every in-ship frame, the doors' open
  state, and the events ACTOR_ENTER_SEAT (4) and ACTOR_LEAVE_SEAT (2).
- **Warning lamps are lit most of the time.** At least one was MINOR or
  MAJOR in 89% of in-ship frames, a MAJOR in 14%. Weapons stood MINOR_ON in
  78% of them (6 runs, median 151 s, longest 549 s) and shields MINOR_ON in
  44% (8 runs, median 96 s); thrusters MAJOR_ON came 13 times (median 6.5 s)
  and proximity MAJOR_ON 19 times (median 3.3 s). Power, HIT and MISL were
  NOMINAL throughout, cooling OFF, and nothing flashed. Since 1.4.25 a steady
  caution is news only for its first ten seconds (docs/mfd-mode.md).
- **Still unseen:** a tracked contract, a crime stat, HIT or MISL lit, a
  flashing lamp, the hull below 1.0 (it read 1.0 in every frame), a ship with
  two shield faces or a bubble, a door lock, boost engaged, intoxication, and
  the death and downed events (since seen: *Deaths and downs*, below). None of
  them occurred or was sent.

**Connections**: each probe shows up in the log as `Client connected (id=N)`.
A client that goes away is only noticed when there is a frame to send: both
menu-time probes were logged as disconnected at the moment the player spawned,
a minute after they had ended. A reader should therefore reconnect whenever
the stream ends, and should not take a silent connection as a sign of anything.

## Reading it

```powershell
dotnet run --project src\Quantumwake.Cli -c Release -- --telemetry 30 --out stream.bin
```

This connects for 30 seconds and prints when the game accepted the call, the
first frames, how many frames carried each part, and every path with its last
value and how often it changed (`-` means it stopped arriving). It also lists
any field the table does not know, by number. `--out` keeps the raw messages,
each behind a four-byte little-endian length, so a real stream can become a
test fixture. `--telemetry-replay stream.bin [--only text]` decodes a kept
recording again and lists every change of every path by frame.

The failures are told apart because each means something else to do:

- **NotListening**: nothing on the port. The game is not running, or the API is
  off for this build.
- **GrpcStatus**: the service is there and refused the call.
- **NotGrpc**: something else holds the port.
- **BadFrame**: a bug here.

The client is about 150 lines over `HttpClient` (HTTP/2 with prior knowledge,
five-byte gRPC message prefix, `grpc-status` trailer). It uses no gRPC package
and no generated code, so a new build's extra fields come out by number
instead of vanishing into an unknown-field set.

## In the app

`TelemetryService` holds one connection while Settings → Game telemetry is on,
and none while it is off. The switch is stored in `telemetry.json` in the
app's folder, and nothing else turns it on. Turning it off drops the connection
at once rather than at the next frame. `GET /api/telemetry` gives the state of
the link, the newest frame's values and whether `user.cfg` has the line.
`POST /api/telemetry` takes `{enabled, endpoint}`, and an endpoint that is not
an http address on this machine is refused.

The link is said for what it means rather than as an error:

| `link` | Meaning |
| --- | --- |
| `not-listening` | Nothing on the port. The card says why: the line is missing, the game is not running, or it runs and was started before the line went in. |
| `quiet` | Connected and nothing sent: the main menu. |
| `streaming` | Frames arriving; the card shows the ship, gear, coupled, speed, hydrogen, warning lights (worst first), countermeasures, health, oxygen and balance. |
| `stalled` | A stream that had frames went 10 s without one. It is dropped and made again, since the game only notices a dead client when it next sends. |

**A game that goes away mid-stream (1.3.55).** Until 1.3.55 a connection cut
under a read - the game crashing, or killed, while it streamed - escaped the
reader, and a background service that throws stops the whole host: Quantum
Wake closed with the game. Found by killing the telemetry mock under a
running app. A dropped connection is now `quiet` with "The connection to the
game dropped" and is made again after a second (then `not-listening` while
the game stays closed). Anything else the link throws is logged and retried
in ten seconds rather than taking the app down. Covered by
`A_connection_cut_mid_stream_is_a_dropped_link_not_a_crash`, which fails
without the change.

A frame is offered as the game's state for 2 s only. After that a reader gets
nothing, so a gear state from before the game went back to the menu is never
acted on.

**One freshness, one place, one set of levels (1.4.74).** The choice between
the log and the frame was made late and many times, and the copies disagreed.

- **Fresh is 2 s everywhere** (`Freshness.Frame`; `FRESH_MS` in
  `mfd-core.js`). The deck's live keys had 5 s, the figure StarDeck uses, so a
  key read as live for three seconds after Now and the MFD had let the same
  frame go. The power pips keep 5 s (`Freshness.Screen`): they age a look at
  the screen, taken at most every 0.9 s, not a frame. The wallet's 10 s and
  the quantum leg's 30 s answer other questions and stay.
- **Where you are** is `where` on `/api/now` (`NowWhere`): the game's place
  while a frame is fresh and names one, else the log's with its confidence,
  with `source` saying which. In the main menu or a loading screen it is
  null. Now, the top line, the overlay strip, the cockpit
  display, the map's marker and the MFD's LOCATION rows all show it. The
  log's own `location` fields stay beside it: the briefing, the trade advice
  and the flight plan need the log's place id. In open space the game names
  only the system (below).
- **Closed, menu, loading or playing** is `gameState` (`GameStateNow`). A
  fresh frame proves the game runs, whatever the process check and the log
  say, and its game block beats the log's gamerules. With no frame it is the
  process and the log, as before.
- **Levels** are in `ReadingLevels.cs`, copied to `QwMfd.LEVELS`; tests hold
  the copies equal. Hydrogen and quantum fuel are low under 20% on the MFD,
  the display, Now, the deck and in the callouts (the deck had 25%).
  Hydrogen also has a *watch* level, 50%, where the strip starts naming it.
  Since 1.4.76 boost is there too, low under 20% (the deck's live key had 40%
  with no reason written down, above the 33.6% that ordinary flying reached
  on 2026-11-29), and so are shields and hull, 50%, red under half of that.

Checked by tests and against the mock, not in a live game.

**Open space is a place of its own (1.4.76).** Out of any place's reach the
hierarchy holds only the system ("Nyx System", seen in a jump on 2026-12-29)
or the system and its star ("Stanton System > Stanton"). 1.4.74 showed that
name as the system and again as the place. `NowWhere.Read` now says it once,
for every page, the deck's Location key and the quantum leg:

| The game names | `kind` | `place` | `chain` |
| --- | --- | --- | --- |
| the system, or the system and its star | `space` | Open space | Stanton System, Open space |
| a planet or moon and nothing on it | `body` | microTech | Stanton System, microTech |
| anything further in | `place` | Port Tressler | Stanton System, microTech, Port Tressler |

- The star is dropped from the chain, since it carries the system's name.
- A planet and a station at the star sit equally deep and the stream sends no
  type, so planets and moons are known by name. One the app does not know
  reads as a place. No recording has shown a hierarchy ending at a planet; it
  is handled in case one does, and says "at", since the names do not tell
  orbit from ground.
- For the first two, `lastKnown` is the log's last named place. Now, the
  display and the MFD's LOCATION SOURCE row show it as "last
  known Lorville, game log". The map keeps its marker there, labelled LAST
  KNOWN PLACE instead of YOU ARE HERE.
- In a jump the place is still open space; the destination has its own line,
  and leads on the top line, the strip and the MFD's Nav page.

**Asked once at start (1.2.94), first in the list since the console became its page.** The start
question that offers screen reading and voice offers telemetry above them,
marked *Recommended* and still off unless ticked, with "Add the lines the game
needs to user.cfg" under it, ticked with it and shown only when the file is
found and lacks a line. It says what the stream gives now, what is missing
without it, and that this only reads: running actions is Star Citizen's own
*Game Telemetry Actions* option (below). Until then it stood third, sold the
MFD's FLIGHT and POWER pages, and said the app sends nothing to the game, which
stopped being true for a pilot with game actions on in 1.3.54. On a new install
the setup wizard reloads the page when it is done and the question comes then.
Any answer, there or in Settings, sets `Asked` in `telemetry.json`; a pilot who
already turned it on is never asked. The switch alone was in Settings only, and
on 2026-11-29 his running copy had it off, so the MFD pages had nothing to show
all night. In Settings, *Game telemetry* is the first group; it was the last.

**What is missing, said once.** While no readings come, Now has a line under
its headline saying why (`telemetryGap` in `web/app.js`), with the button that
would change it. All readings and the Performance card show the same words.

| State | The line | Button |
| --- | --- | --- |
| Off in the app | Game telemetry is off, so there is no speed, shields, fuel or warning lights here, no quantum arrival time, and your place is what the logs suggest. | Set it up |
| On, `user.cfg` lacks a line, nothing listening | Game telemetry is on in Quantum Wake, but Star Citizen is not set to send it, so there are no readings. | Set it up |
| On, game running, nothing listening | Star Citizen is running but not sending telemetry. It reads its user.cfg only when it starts, so restart it if telemetry was set up while it ran. And that this version of the game may have it switched off. | |
| On, game not running | Game telemetry is set up. Speed, shields, fuel and the rest appear when Star Citizen runs. | |
| Connected, nothing sent | Connected to the game's telemetry. Readings appear once you are in the world. | |
| Passphrase refused, or a fault | Which of the two. | Open Settings |
| Streaming | Nothing. | |

- *Set it up* is the Stream Deck page's one press (`setUpTelemetry`): the app's
  switch, then the lines. The line says beside it that two lines go into Star
  Citizen's `user.cfg`, where they are missing.
- *Don't show this* puts the line away until the switch is next moved
  (`LineDismissed` in `telemetry.json`). It is kept by the app rather than in
  the browser because the overlay is a browser of its own, and a no on the
  dashboard would be asked again over the game. The ship panel then says it in
  a few words, and All readings, when opened, still has the button.
- The overlay shows a short form, only for what the pilot could change, and no
  *Set it up*: the button changes a file of the game's, and the widget has no
  room to say so.
- Whether the game's build has the service at all cannot be told from outside
  while nothing listens, so it is offered as a possibility and never stated.

**Add the lines** appends what is missing of `grpc.client.server.enabled = 1`
and `server.game.telemetry.enabled = 1` to the install's `user.cfg`, only when
pressed. The file as it was is kept beside it as `user.cfg.before-quantumwake`
the first time. Nothing else in the file is touched. The game reads the file
when it starts, so it takes effect at the next launch.

Both lines since 1.2.116. LIVE reads only the first: this install's file has
carried both since 2026-11-29, and LIVE's Game.log on 2026-12-04 has
`[User CFG ] grpc.client.server.enabled=true` and nothing for the second, with
the service registered. The second is the 5.0 exe's own switch, logged as true
on the 5.0 PTU. A file with only the first still counts as serving (`serves`
in `/api/telemetry`), and is offered the second, not told it is broken.

**Take them out** (1.2.116, `DELETE /api/telemetry/user-cfg`) removes every
line for either setting, the pilot's own included, and leaves the rest byte
for byte, with the same backup. It is offered whenever the file has a line,
even with the app's switch off: turning the app off does not stop the game
serving the stream, and Settings says so while the lines are there. The page
shows the file's path, so the pilot knows which install the buttons change.

**From the Stream Deck page (1.2.116).** *Light keys from the game's
telemetry* decides whether the exported keys carry the state address at all
(`lamps` in the export; false builds keys that never ask). It starts at the
app's switch and is kept with the deck choice. Ticked while the switch is off
or the file lacks the LIVE line, it says which, and *Set it up* turns the
switch on and adds the lines in one press; nothing changes before it. Now has
the same button.

## Callouts (1.2.74)

`TelemetryWatch` turns frames into four spoken callouts, through the same
switches as every other one: the voice, the group's switch, and the kind's own
row in Settings → Callouts.

| Kind | Said | When | Said again |
| --- | --- | --- | --- |
| `missile` | "Missile inbound" | `annunciators.misl` lit at any level | after 5 s dark |
| `hit` (combat) | "Taking hits" | `annunciators.hit` lit at any level | after 15 s dark |
| `fuel` (ship) | "Hydrogen low" | `hydrogen_fuel` below 0.20 | after it goes back above 0.30, or in another ship |
| `oxygen` (ship) | "Oxygen low. …" (three lines in turn since 1.2.95) | oxygen below 0.25 of its max | after it goes back above 0.50 |
| `suit` (ship, 1.2.78) | "Too cold for this suit. …" or "Too hot for this suit. …" (three lines each, in turn, since 1.2.96) | the outside reading beyond the worn suit's range | after 20 s back within range |
| `hydration` (ship, 1.2.95) | one of three lines, in turn | `thirst` below 0.25 of its max | after it goes back above 0.50 |
| `nutrition` (ship, 1.2.95) | one of three lines, in turn | `hunger` below 0.25 of its max | after it goes back above 0.50 |
| `hull` (combat, 1.3.44) | "Hull critical" | 5.0's `vehicle.state.health` below 0.25, never for a figure above 1 | after it goes back above 0.40, or in another ship |
| `countermeasures` (combat, 1.3.67) | "Decoys low", "Noise low" | `weapons.countermeasures` of that type down to 3 or fewer, once this ship has carried more | after it goes back above 3 (a resupply), or in another ship |
| `crime` (ship, 1.4.9, starts off) | the new level's line, or "Crime stat cleared." | 5.0's `actor.state.crime_stat` rising, or back to 0, within one jurisdiction | on every change; a new jurisdiction is taken in silently |
| `armistice` (ship, 1.4.9, starts off) | "Entering armistice zone." | `actor.state.location.armistice_zone` true after a frame with the pilot and no flag | after 10 s outside |
| `quantum-arrival` (ship, 1.4.9, starts off) | "Quantum arrival." | `quantum_travel.state` leaving TRAVELING with the ETA last seen at 15 s or under | on the next jump |
| `quantum-fuel` (ship, 1.4.9, starts off) | "Quantum fuel low." | `quantum_fuel` below 0.20, the MFD's amber line | after it goes back above 0.30, or in another ship |
| `contract-ending` (missions, 1.4.9, starts off) | "Contract ends in under ten minutes." | the tracked contract's `ends_at_unix_ms` 10 minutes or less away, by the frame's game clock | once per contract and deadline |

- **Any lit level counts.** Which level the game shows for a real lock or a
  real hit has not been seen: HIT and MISL stayed NOMINAL on the one real
  flight.
- **Hydrogen needs a value that arrived.** A missing one may be an empty tank,
  but it is as likely a vehicle the game sends no tank for. An empty tank was
  called at 20% on its way down anyway.
- **The voice needs no screen reading.** With telemetry on, the voice switch
  can be turned on while reading the screen is off. Then these four are the
  only callouts said.
- **"Missile inbound" is not said twice.** While a fresh frame carries a
  working MISL light, the screen is not read for a missile at all, and with
  live reading on the stream's goes to the page and the fight record in its
  place. When one takes over from the other mid-missile, the second stays
  quiet if the first had it within 5 s (`MissileWarnings`). A MISL light that
  is OFF or missing leaves the screen reader on.
- **The clips are recorded.** "Taking hits", "Hydrogen low" and "Oxygen low"
  were added to the af_bella pack by `make-pack.mjs` with an empty names list,
  so only those three were recorded: 0.81, 0.94 and 0.90 s, beside "Missile
  inbound" at 0.94. A test fails if a telemetry callout has no clip.
- **"Hull critical" went unrecorded for 22 versions.** The clip test listed
  its kinds by hand and 1.3.44 did not add `hull`, so it was said in the
  Windows voice. The test now reads `TelemetryWatch.Kinds`. 1.3.67 recorded
  it with "Decoys low" and "Noise low": 0.79, 0.80 and 0.70 s.
- **Countermeasures are low at three.** That is where the MFD rings and the
  deck's Decoys and Noise keys already turn amber. The stream gives a count
  and no capacity, so a fraction of the load would need the app to have seen
  the ship spawn. The Hull B took off with 48 decoys and 5 noise on
  2026-11-29; a ship that never shows more than 3 is never called low.

Checked against the mock: through its missile, "Missile inbound" was said
exactly once, and with the missile row switched off it was noticed but not
said.

**Hydration, nutrition and oxygen, with jokes (1.2.95).** Asked for witty,
so each has three lines said in turn (`TelemetryWatch.HydrationLines`,
`NutritionLines`, `OxygenLines`), e.g. "Hydration low. Even your sweat is
thirsty.", "Glucose low. Eat something before you start chewing the
controls.", "Oxygen low. Did you forget your helmet again?". Every oxygen
line opens with "Oxygen low." so the warning is in the first two words. The
nine clips were recorded with `make-pack.mjs`, 2.2 to 3.7 s each, and a test
fails if any line has no clip.

### Callouts with a sense of humour (1.4.9)

Five callouts from the 2026-12-19 review, and Nicolas on the same day:
"make some of those callout funny, specially like crime stats". They are in
the table above as `crime`, `armistice`, `quantum-arrival`, `quantum-fuel`
and `contract-ending`.

- **They start off.** Every callout before them is on until switched off
  (`LiveScreenSettings.Muted`). These carry `OffAtFirst` and are heard only
  once ticked, kept in a list of their own, `Heard`, so a settings file saved
  before they existed reads them as off. Hydrogen low was already a callout
  (1.2.74) and stays as it was, on and plain.
- **Playful lines**, a switch at the top of Settings → Callouts, on unless
  turned off. On, each call picks one of three lines at random, never the
  one it said last time. Off, it says the plain fact. The danger calls (hull,
  missile, hits, countermeasures, oxygen) are not touched and stay plain.
- **The fact comes first.** Every playful line opens with the plain one, so
  "Crime stat two" lands before the joke does; a test holds every line to
  that.
- **Crime stat by level.** A wink at one, mock alarm at four and five. A
  level above five is said as five. types.proto calls the rating the one "in
  the jurisdiction the player is in", so crossing into another jurisdiction
  changes the figure with nothing done; that change, and the first figure
  seen, are taken in silently. Going down is not said until it reaches zero.
- **Armistice** is said only after ten seconds outside a zone, so spawning in
  a station is not "entering" one and a zone's edge is one call. Outside is a
  frame with the pilot in it and no flag, since protobuf never sends a false.
- **Quantum arrival** is TRAVELING given up with the ETA last seen at 15 s or
  less. The SDK says the ETA "clears early if the travel ends early", so a
  jump dropped with minutes to go is not called an arrival.
- **The contract** is the one `ContractMemory` keeps (1.4.5), and its end is
  measured against the frame header's game clock, which the deadline is set
  on, falling back to this PC's clock when the header has none.

The lines, all in `CalloutLines` (src/Quantumwake.Data/CalloutLines.cs):

| Callout | Plain | Playful |
|---|---|---|
| Crime stat up to 1 | Crime stat one. | Crime stat one. Somebody noticed. Act natural.<br>Crime stat one. Just a little paperwork, nothing to worry about.<br>Crime stat one. A small smudge on a spotless record. |
| Crime stat up to 2 | Crime stat two. | Crime stat two. That is no longer a misunderstanding.<br>Crime stat two. Security has learned how to spell your name.<br>Crime stat two. Maybe stop doing whatever that was. |
| Crime stat up to 3 | Crime stat three. | Crime stat three. Your face is on a poster now. Not a flattering one.<br>Crime stat three. You are officially somebody's paycheck.<br>Crime stat three. Landing at a city is now a bold choice. |
| Crime stat up to 4 | Crime stat four. | Crime stat four. This is the part where the sirens start.<br>Crime stat four. Bounty hunters are clearing their calendars for you.<br>Crime stat four. Your mother would be very disappointed. |
| Crime stat up to 5 | Crime stat five. | Crime stat five. Alarm, alarm. Certified menace on board.<br>Crime stat five. Every gun in the system would like a word.<br>Crime stat five. Congratulations, you are the main event. |
| Crime stat cleared | Crime stat cleared. | Crime stat cleared. Nobody needs to know about any of that.<br>Crime stat cleared. Welcome back to polite society.<br>Crime stat cleared. Your record is spotless. Officially. |
| Armistice | Entering armistice zone. | Entering armistice zone. Weapons are now strictly decorative.<br>Entering armistice zone. Play nice, everyone is watching.<br>Entering armistice zone. Holster the attitude, pilot. |
| Quantum arrival | Quantum arrival. | Quantum arrival. Please keep your limbs inside the ship.<br>Quantum arrival. Hope you enjoyed the light show.<br>Quantum arrival. Wake up, pilot, we are here. |
| Quantum fuel low | Quantum fuel low. | Quantum fuel low. Long jumps are now a matter of faith.<br>Quantum fuel low. Refuel before it becomes a very long walk.<br>Quantum fuel low. The next jump may be a short one. |
| Contract ending | Contract ends in under ten minutes. | Contract ends in under ten minutes. The client is tapping their watch.<br>Contract ends in under ten minutes. Less sightseeing, more delivering.<br>Contract ends in under ten minutes. Clock is ticking, pilot. |

**To change a line**, edit it in `CalloutLines`, add the new text to the
phrase list in `tools/voice-pack/make-pack.mjs` and run the recorder as for
1.3.67's clips (an empty names list records only what is missing). Until it
is recorded the line is said in the Windows voice, and
`Every_telemetry_callout_has_a_row_and_a_recorded_clip` fails, which is the
reminder. The 40 clips here were recorded on 2026-12-19 in the af_bella
voice, 0.9 to 4.5 s each, 704 KB together.

Checked against the stand-in game, with values held on its control port and
the server's own log of each callout raised: crime stat 0 to 2 to 5 said the
two and five lines; clearing the hold, which dropped the jurisdiction for a
moment, said nothing, as a jurisdiction change should; 3 to 0 in one
jurisdiction said "Crime stat cleared. …"; with Playful lines off, 0 to 1
said "Crime stat one."; the armistice flag after a stretch outside said
"Entering armistice zone. …". **Against the real game** (the recording of
2026-12-20, 132,775 frames): the jurisdiction is steady within a zone
(MicroTech for 97 minutes, ArcCorp 10, UEE 6.5, three changes and no
flicker); the armistice flag changed 22 times with no stretch under 5 s, so
it does not flicker at a zone's edge; COOLDOWN came 5 times, median 0.8 s,
longest 9.4 s; the ETA ran down to 0.0 before TRAVELING ended on all 6
jumps, so the 15 s line is reached; and `quantum_fuel` is sent on 5.0, in
31,636 of 31,799 in-ship frames. **Still unseen:** `crime_stat`, never sent
that evening because no crime stat occurred, so whether it follows the HUD
figure frame by frame is open.

What the gauges do, from the 130 minutes recorded on 2026-11-29 (one
reading per minute of recording, first and last frame of each piece):

- `hunger` and `thirst` count **down** from a max of 100: they are how fed
  and how watered, not how hungry. The page calls them nutrition and
  hydration for that reason.
- After eating, `hunger` went from 67.3 to 100 within one piece (21:21) and
  then held at exactly 100 for 72 minutes, until 22:33. After that it fell
  about 0.5 a minute, to 71.6 at 23:30.
- `thirst` held at 100 until 21:32, then fell about 0.7 a minute to 61.3,
  went back to 100 at 22:25 (a drink), and held there for the hour left.
- So a quarter left is roughly an hour and three quarters after the full
  plateau ends for hydration, longer for nutrition. 0.25 is our threshold,
  not the game's: where its own effects start was not in anything read.

**Absolute zero is not air (1.2.96).** A second after spawning on
2026-11-29 the stream sent `external_temperature` = -273.15 for 185 frames
(about 12 s) with no `breathable_atmosphere`, then 21. That is the game's
placeholder while the world loads, and read as a temperature it made the
suit callout fire on every load. `SuitCheck` now treats anything at or below
-273 °C as no reading: no verdict, no callout, and no "Outside" line on the
Now page until a real value arrives.

## In the seat (1.2.95)

`SeatNow.From(frame)` turns a fresh frame into the Now page's **In the
seat** reading (`seat` in the live
snapshot) and the overlay strip's fourth line. It is null without a fresh
frame, so it hides itself when nothing streams.

- **In a ship**: speed, hydrogen, boost reserve, flying or landed, coupled
  (the same `ifcs_coupled.active` the Stream Deck lamp reads), gear, guns
  ready of guns listed, decoys and noise left, and every lit warning light,
  worst first. Quantum fuel is left out: 4.10.3 never sends it.
- **Always**: health, oxygen, hydration and nutrition as fractions of their
  max; on foot, the heart rate.
- **Only what arrived.** A part the frame did not send is null, not zero. A
  speed is 0 only when the instruments came without one, and a ship with no
  hydrogen value has no hydrogen line rather than an empty tank.

The strip line (`Attention`) is kept short on purpose:

| Raised | When | Red when |
| --- | --- | --- |
| HIT, MISL | lit at any level | always |
| any other light except PROX and THR | MAJOR | always |
| decoys and noise left | while HIT or MISL is lit | — |
| hydrogen | below 0.50 | below 0.20, where it is low (0.25 until 1.4.76) |
| health | below 0.75 | below 0.375 |
| oxygen | below 0.50 | below 0.25 |
| hydration, nutrition | below 0.30 | below 0.15 |

PROX and THR are left out of the strip because they light up in ordinary
flying: on the evening of 2026-11-29 PROX changed 114 times around pads and
stations, and THR stayed MAJOR for about half a minute of normal flight. A
strip that is always amber is one nobody reads. The Now page still lists
them.

## The wallet (1.2.75)

The game sends the aUEC balance in every frame. `TelemetryWalletService`
reads it once a second into `telemetry-wallet.json` (`TelemetryWalletStore`),
keeping only the changes, up to 5,000, plus when it was last seen at all.

- **Cash on hand** (Ledger and the Now page) takes the game's figure whenever
  it is newer than the last screen reading. It is "Live from the game" while
  it was confirmed in the last 10 s, and "Last read from the game's telemetry
  <when>" otherwise. As with a screenshot, ledger lines after it carry it
  forward as an estimate.
  The card follows the balance in the page's own reading of the frame and is
  drawn again a second or two after it changes. Before, only a balance read
  off the screen redrew it, and since the screen is not read for one while
  the game gives it, a purchase at a kiosk left the old figure standing
  (seen against the mock: 1,250,000 shown while the server had 777,123).
- **Money the logs did not record.** Each change in the game's balance is
  matched to ledger lines of the same amount within 20 s, one, two or three
  of them, nearest first, so a payout and a purchase a second apart are not
  mixed up. What no combination explains is set against the lines inside the
  interval, and the remainder is listed under Cash on hand as moved without a
  line in the logs. A remainder across a gap of more than five minutes (stream
  off, app closed) is said as "between <from> and <to>", because only the sum
  is known.
- A balance of exactly 0 never arrives (proto3 leaves zeros out), so it is
  not recorded.
- **The screen is not read for a balance** while a fresh frame holds one; it is
  again from the first look without. The first figure it then reads is checked
  against the game's last one ([screen-insight.md](screen-insight.md), *What
  stands down for the stream*).

The first check this is for: on 2026-11-29 telemetry read 10,477,490 while
the morning's screen reading was 10,500,376, with no log line between. That
22,886 is the kind of move this lists. What it was is still unknown.

### Earning rate and money by day (1.3.83)

The trading rate on Now divides commodity profit by in-game hours, because
commodity trades are the only income the logs write. The balance has
everything: on 2026-12-13 it rose 6,366,000 with no trade in the log to
explain it. So since 1.3.83 the store also keeps **streamed spans**, the
stretches the balance was being reported (a silence over two minutes ends
one), and `BalanceRates` works from them:

- **Earning rate** = what the balance did inside streamed spans ÷ their
  hours. The balance at a span's start is the last point at or before it, so
  money moved while the stream was off (the next span's first point) is left
  out rather than credited to an evening it was not earned in. It is net:
  repairs and fines are subtracted, and cargo not yet sold counts as spent.
  Since 1.4.6 a second in the main menu, a loading screen or Arena
  Commander is not a streamed second, where 5.0 says so (below, *The game's
  own state*). Over the last 30 days once there are 30 streamed minutes, all time
  otherwise; under half an hour Now keeps the trading rate. When it leads,
  Now calls the card *Earning rate*, shows trading alone beneath it, and a
  spending stretch reads below zero rather than being hidden.
- **The goal** counts down from the balance: `toGo` = target − balance, and
  the hours are of play at the earning rate. Without the balance it stays
  target ÷ trading rate, as before.
- **Money by day** on the Ledger, newest first: net, in, out, streamed hours
  and per hour. A span is filed under the local day it started. Days from
  before 1.3.83 add up the changes within the day and have no hours, since
  an unchanged hour left no trace; the change carried in from the day before
  is left out, as when it happened is not known. On this install the 240
  points give 13 such days, from −6,951,244 on 2026-11-30 to +6,202,608 on
  2026-12-13, the same figures as a count straight from the file.

### The Ledger's money section (1.4.1)

`/api/ledger/money?days=N` (`MoneyStats`), on the Ledger under Cash on hand,
over the Ledger's own period:

- **Every change put down to a source.** `WalletMoves.Explain` matches each
  balance change to ledger lines as the unlogged list always did (one, two or
  three lines within 20 s), and keeps the kinds: *Cargo sold*, *Contract
  paid*, *Cargo bought*, *Item bought*, and what they leave as *Not in the
  log*. The unlogged list is now built from the same pass. Not in the log is
  shown as such, not guessed into a kind: coming in it is contracts that write
  no payout line, bounties and refunds; going out, repairs, fines, fees and
  purchases the parser does not know.
- **Counted** by the earning rate's rule: changes inside a streamed span, and
  before spans, changes within one local day.
- Tiles for net, in, out, per streamed hour and the best day; the balance as
  a stepped line (it holds until the next change) with a crosshair; bars for
  where it came from and went; the largest single gain and cost and the worst
  day; weeks from Monday; sessions, a span of five minutes or more, with its
  net, length, rate and main source; and money by day.
- Fills are `#22a9d6` in and `#d27f1c` out, the nearest steps of the app's
  cyan and amber that pass the dataviz checks on `--panel` (#0a121c):
  lightness 0.48-0.70, colourblind ΔE 23. The app's own `--cyan` and
  `--amber` sit above the band for fills.

On this install's 240 points, all time: net −3,653,110, the same as the 13
day nets added up; 26,008,039 in, 17,213,436 of it cargo sold and 8,794,603
not in the log; 29,661,149 out, 13,276,024 not in the log over 139 changes,
13,004,260 cargo bought, 3,380,865 items. The biggest single gain was
+4,953,312 for Iron · 1456 SCU on 2026-12-17, bought for 4,064,633 an hour
before.

## The ship you are in (1.2.76)

The log knows the ship last retrieved, which is not always the one flown: a
second ship claimed, or a friend's ship crewed. While a fresh frame has a
vehicle, the live snapshot's ship is the seat's own: `vehicle.state.class_name`
with underscores as spaces. That is the same "MISC Hull B" the log's maker and
model make, so the Reference link and the maker's logo behave the same.

The Now card adds the seat's role ("MISC Hull B · pilot"), and the header's
ship says where the name came from on hover. On foot the frame has no
vehicle, so the log's last ship retrieved stands, as before. The MFD and the
overlay strip read the same field.

## Your suit against the air (1.2.78)

The stream sends the outside temperature, radiation and whether the air is
breathable, plus your body temperature. `SuitCheck` sets the outside reading
against the worn suit:

- **What is worn**: the newest log sighting in each of the five armour ports
  (`Armor_Helmet`, `Armor_Torso`, `Armor_Arms`, `Armor_Legs`,
  `Armor_Undersuit`), looked up by class in the install's armour. The classes
  in the log's attachment lines match the armour records exactly; checked for
  every piece worn on 2026-11-29.
- **Its range** is the narrowest of the worn pieces, the Climate tab's rule
  (docs/armoury.md). How the game combines different sets is not in the
  files, so a mixed outfit is judged the same way and labelled a guess.
  Without a core or an undersuit the body is unprotected: 4 to 35 °C.
- **Worked example**, the outfit worn on 2026-11-29: Arden-SL helmet, arms and
  legs (−38 to 68 °C), Arden-SL core (−35 to 65) and an Odyssey II undersuit
  (−30 to 60). That makes −30 to 60 °C, set by the undersuit, named Arden-SL
  after the core, and marked mixed.

The Now page shows it under the ship: "Outside 22 °C · Arden-SL copes (−30 °C
to 60 °C) · mixed outfit: a guess from its narrowest piece · body 36.5 °C",
in amber with how far out when the air is outside the range. "Outside suit
range" is a callout (ship group, its own row), said once and again only
after 20 s back within range, so a doorway is one call. It needs a fresh
frame and a known suit; it says nothing otherwise.

Not checked in game: what the outside reading does on a planet, and how the
body temperature moves when the suit is outmatched. Only 21-22 °C inside a
station has been seen.

## What 5.0 adds (1.3.44)

`--telemetry-schema --full` against the PTU exe of 2026-12-11 (build in
`D:\rsiptu`) printed every message the exe defines. Against the 4.10 table it
had 37 differences. 1.3.44 adds the ones the pages use, field for field from
that dump. After that the PTU check shows 17, all listed below as left out.
The LIVE 4.10 exe (2026-11-19) still matches every field it has. Its 20
differences are the 5.0 additions it lacks, so 4.10 frames decode exactly as
before.

| Path | Type | On the pages |
|---|---|---|
| `vehicle.state.shields.level`, `.faces[]` | float, repeated float (packed) | SHIELDS: a READ line, level and faces numbered in the stream's order |
| `vehicle.state.health` | float | POWER: HULL; the "Hull critical" callout |
| `vehicle.state.master_mode.mode`, `.spooled` | NAVIGATION / SCM / STEALTH, bool | FLIGHT: NAV, SCM or STEALTH beside FLYING |
| `vehicle.state.quantum_travel.*` | state (OFF IDLE ALIGNING TRAVELING COOLDOWN), spool and calibration ratios, destination id and name, ETA s, remaining distance (double, m) | FLIGHT: a QT line while aligning, travelling or cooling down |
| `actor.state.crime_stat` | uint32 | FLIGHT and BODY: CS n in amber |
| `actor.state.operator_mode`, `.location`, `.tracked_contract`, `.player_name` | enum, message, message, string | Stream Deck keys (Location, Mission, Pilot) and Follow Me since 1.3.55-71; not yet on Now, see [telemetry-review.md](telemetry-review.md) |

What is not known, because no 5.0 frame has been seen (the PTU stream was off
when last tried):

- **Health, level and faces have no max beside them.** The pages treat a
  value within 0..1 as a fraction and show anything larger as sent. The
  callout stays quiet for a ship whose figure went above 1, rather than
  guess a maximum.
- **Which face is which.** `faces` is a list of floats with no names, so the
  READ line numbers them. A hit from one known side, watched on the line,
  will say which is which. The pressed picture stays as it was.
- **`spooled`** is decoded and not shown: it could be the mode switch's
  spool or the quantum drive's.
- **Left out of the table:** the frame header, the `game` frame and the two
  action calls. 1.3.52 added all of them; see below.

The decoder gained two things for this: a `Double` kind (wire type 1, for the
remaining distance) and packed repeated floats, read either packed or one
tag per value. The mock and the tests encode them packed, as proto3 does.

## CIG's SDK and game actions (1.3.52)

On 2026-12-18 CIG published the API as official, in the comm-link
*Introducing Telemetry & StarDeck*:

- docs at `developers.robertsspaceindustries.com/sc/sdk/5.0.0/telemetry/`;
- the Star Citizen SDK 5.0.4, game 5.0.0, with `api.proto` at Perforce 13359035
  and `types.proto` at 13267051 (`github.com/cig-oss/starcitizen-sdk`);
- their own Stream Deck plugin, StarDeck.

What that settled:

- **The table was right.** All 34 messages and 12 enums it had match the
  published protos field for field, number for number.
- **What it lacked** is now in it: `header` (1: `sequence` as uint64, game time
  in ms), `game` (9: `GameState` FRONT_END / LOADING / IN_GAME, `menu_open`,
  `game_mode`, and `debug` while *Game Telemetry Debug Info* is on) and the
  action calls' own messages. `--telemetry-schema` against the PTU exe of
  2026-12-18 (5.0.205.26720) now prints **0 differences**, where it printed 8.
- **Shield faces** are health ratios 0..1 in the order Front, Back, Left,
  Right, with 1, 2 or 4 of them. `health` is a ratio 0..1. `spooled` is the
  master-mode switch, not the quantum drive.
- **`altitude` is `optional` in 5.0** and is set only near a planet. The
  float-max marker the 4.10 stream used should therefore not appear in 5.0.
  This has not been seen in a 5.0 frame yet.

The two calls are unary and use the stream's connection code
(`TelemetryClient.ListActionsAsync`, `TriggerAsync`). The bodies are written
by hand in `TelemetryActions`, like the frame:

| Call | Request | Answer |
|---|---|---|
| `ListTriggerableActions` | empty | `actions[]`: `action_name`, `category` (the action map), `holdable` |
| `TriggerGameAction` | `action_name`, optional `hold_ms` (clamped to 10 s, holdable actions only) | `status` (OK, UNKNOWN_ACTION, MAP_INACTIVE, RATE_LIMITED, FAILED, HOLD_NOT_ALLOWED, FILTERED) and `message` |

CIG's docs set three rules for actions:

- The game runs an action whatever the pilot's bindings are.
- It never offers combat actions.
- It runs nothing until the pilot turns on *Game Telemetry Actions*, either in
  Options → Comms, FOIP, VR & Head Tracking or with
  `server.game.telemetry.trigger.actions.enabled = 1` in user.cfg.

**The list comes whole with the switch off.** On 2026-12-19 the game on build
5.0.205.33738 answered `ListTriggerableActions` with 191 actions, 5 of them
holdable (`foip_viewownplayer`, `v_ifcs_speed_limiter_down`,
`v_ifcs_speed_limiter_up`, `v_invoke_ping`, `v_scanning_trigger_scan`), every
door action among them, while user.cfg had `server.game.telemetry.enabled = 1`
and no actions line, and the game had never run a press for the app. So the
list says what the game *can* run, never that it will. Since 1.4.21 nothing
treats a listed command as needing no key until the game has run one press on
the installed build (`GameRoute.Runs`, the same proof the Pressed by the game
card already waited for).

What `TriggerGameAction` answers with the switch off is still unseen. The app
assumes it is a refusal that sends the press to the key (FAILED, or anything
that is not MAP_INACTIVE, RATE_LIMITED or FILTERED). Before any proof it then
says Game Telemetry Actions is probably off; the stand-in game answers FAILED
for it unless the bench is told otherwise.

Settings → Game telemetry offers that line on its own button. *Add the lines*
never adds it, because reading the game and pressing things in it are two
separate permissions. *Take them out* removes it with the rest.

The rules the app keeps, from the SDK's Developer Terms (section 4) and the
game's rate limit:

- **Only on a press.** A trigger always answers something the pilot did:
  a key, a spoken command, a button. Telemetry may redraw a key, never press one.
- **A bounce is held back here.** A second trigger of the same action
  within 150 ms is not sent. The game would refuse it with RATE_LIMITED,
  which reads as a fault.
- **One way in.** Every trigger comes through `GamePress`, from a deck key, a
  spoken command, the MFD or the Actions page. The endpoint that sent one
  directly, `/api/telemetry/trigger`, had no caller and went in 1.4.79.

`TelemetryActionService` keeps the game's list in `telemetry-actions.json`
with the exe version it was read from. A page can then say what the game
offers before the game is running, and can say when the build has changed
since. Settings shows the count and has *Ask the game for its list*.

Auth codes the stream only named before:

| Code | Meaning |
|---|---|
| RESOURCE_EXHAUSTED (8) | After a burst of wrong passphrases, every call is locked out for up to a second. |
| UNAVAILABLE (14) | The game has no passphrase yet. |
| UNAUTHENTICATED (16) | The passphrase is wrong. Making a new one in the game also ends every open stream this way. |

The error message now says what each one means.

Since 1.3.54 the deck, voice and the MFD's buttons press through this call
first and fall back to the key; which presses go where, and what each status
does, is in [stream-deck.md](stream-deck.md#presses-through-the-game-1354).

**Not measured yet**, because no 5.0 session with actions on has run here:

- the real list for this build;
- what a trigger answers when *Game Telemetry Actions* is off;
- what `trigger.debounce.ms` defaults to.

The stand-in game (below) offers eight actions taken from our own presets,
not the game's list. It answers UNKNOWN_ACTION and HOLD_NOT_ALLOWED as the
docs describe.

### The list is not in the game files (1.4.3)

The game's list of actions can be had only by asking the running game, so
the app reads it as soon as the stream is up (docs/stream-deck.md). Looked
for on 19 Dec, against LIVE 5.0.205.33738:

- **No data record.** `SGameTelemetryConfig` and the message "Allowlisted
  action '$$' not found in map '$$'" are in the exe. Game2.dcb has no
  telemetry struct but `SLocalPlayerTelemetryParams`, and Data.p4k's only
  telemetry files are four small analytics levels under `Libs\Telemetry`.
- **No table in the exe.** 723 action names sit together there, but they
  include `v_attack_all` and `v_target_lock_selected`, which the allowlist
  excludes. It is every action the game knows, not the ones it runs for an
  application.
- **The exe shows two more settings:** `server.game.telemetry.trigger.debounce.ms`
  ("Minimum interval (ms) between repeats of the same triggered action"), and
  a console command `gt_trigger <action_id> [hold_ms]`.

## The logbook (1.4.2)

**The lamps in the lists (1.4.25).** On the first real 5.0 evening the
`lights` topic was 107 of the logbook's 247 lines, nearly all a steady
caution coming and going, printed raw ("Warning lights: wpn MINOR_ON"). The
file still keeps every change. The telemetry logbook now shows only a
warning coming on, a lamp turning MAJOR or starting to flash, in words
("Proximity came on"): 38 lines that evening, proximity 19, thrusters 13,
shields 5, weapons 1. Tonight so far keeps only a missile or hit warning, or
anything flashing, none of which came that evening (`logbookWarnings` in
`web/app.js`).

**The evening's one missile (1.4.38).** "None that evening" was the first
day's file. The second, `logbook-2026-12-20.jsonl` (267 lines, the hours
after midnight UTC of the same session), has one: `misl MAJOR_ON` at
05:31:31.1 UTC by Comm Array ST2-28, flashing from 05:31:31.6, all lamps out
at 05:31:37.2. Decoys went 96 to 94 at 05:31:36.5 and noise 10 to 8 at
05:31:37.2, so both were fired, not only noise. Tonight so far tells it as
one sentence; see the Now page in `docs/interface.md`.

**A warning held two seconds (1.4.28).** Read whole the next day, the same
evening's recording (21:19 to 00:34 local, 224,303 frames) has proximity
lit MAJOR 41 times, a median 0.8 s each, 24 under a second, and 20 of the
40 relit within 2 s of going out. It also has the first missile seen in a
real stream: at 05:31:31.1 UTC `misl` went MAJOR_ON, MAJOR_FLASHING half a
second later, and NOMINAL at 05:31:37.2, while the pilot fired two noise
charges (NOISE 10 to 8); shields went MAJOR, MINOR and NOMINAL inside a tenth
of a second at 05:31:34. `flightAlerts` now keeps a warning up for
`WARNING_HOLD` (2 s) after the game last showed it, including while the lamp
sits at a caution. Played back through `flightStep` at ten steps a second,
the evening's proximity warnings appear 21 times instead of 39, thrusters
25 instead of 26, the missile once either way. The logbook lines above are
unchanged; the file still keeps every change. HIT never lit, and the tracked
contract and crime stat were never sent once in the 3 h 15.

**"Pull up" (1.4.30).** `TelemetryWatch.TerrainCloses` says it when the ship
sinks at 30 m/s or more and would need over 0.75 g to stop before the ground:
`vertical_speed_indicator`² ÷ (2 × `radar_altitude`). Seconds-to-impact was
tried first and is useless: all ten landings in the 2026-12-19 recording pass
under five seconds at walking pace. The figures that set the rule, from that
recording's 69,600 in-ship frames:

- Both are metres: over 18.9 s (03:22:20 to 03:22:38 UTC) the radar altitude
  fell 1,402 m, 74.2 m/s, against a mean vertical speed of −74.1.
- The firmest approach, 67 m/s down at 495 m with the gear coming out, needed
  0.47 g. Under 275 m no landing sank faster than 28.1 m/s; all ten touchdowns
  passed under five seconds to impact.
- Replayed at the callout service's 150 ms, the evening says nothing at
  0.75 g or at 0.5 g with the 30 m/s floor; at 0.4 g it speaks once.
- Radar altitude jumps: 2,122 m to 495 m in one second over a structure, and
  21.7 m for a single 50 ms frame on leaving quantum (04:04:59.81 UTC),
  between FLT_MAX and 5.9e10. So the condition must hold 300 ms, and anything
  past 250 km is not a height (1.4.20).
- Far from a body the vertical speed equals the speed, signed (−629 m/s at
  04:05:12 UTC with no ground under 250 km), which is why the ceiling matters.

**On the glass too (1.4.42).** `QwMfd.terrainCloses` and `terrainStep` in
`web/mfd-core.js` are the same rule with the same two figures, kept in
`flightStep`'s memory: held 300 ms before it shows, kept up `WARNING_HOLD`
(2 s) after the last frame inside. `flightAlerts` puts PULL UP first in its
lit list, flashing, so FLIGHT's band, the cockpit display and the Now panel
all show it; it is never shown without the memory, since the game lights no
lamp for it. `WarningLampTests` hold the page to the voice's figures (the
six points of the 03:22 UTC approach show nothing; the 21.7 m blip shows
nothing). Rendered on a stand-in frame at 520 m sinking 104 m/s.

**The hold is a height seen to fall, not a time spent looking (1.4.52).** A
pre-release review found the 300 ms was counted in looks. The callout service
looks every 150 ms at the newest frame, and a frame stays the newest for 2 s
after the stream stalls (`Freshness.Frame`), so the one 21.7 m frame
followed by a stall of 0.45 s - the game streaming a planet in on leaving
quantum - was three looks inside and a spoken "Pull up". On the pages the Now
page steps each reading on its 500 ms poll and again on its 1 s tick: the same
frame stepped at 0 and 400 ms showed PULL UP for two seconds (reproduced in
node). Three things changed, the same in `TelemetryWatch` and `terrainStep`:

- The hold runs from the first reading inside to a later reading that is
  *lower*. The same reading seen again counts for nothing.
- Lower by at least half of what 30 m/s covers in that time. A ship sinking
  35 m/s down a slope with a steady 50 m under it is 1.25 g by the vertical
  speed alone and is not a dive; neither is a height creeping down 1 m/s.
- A reading higher than the last starts the hold again, and so does a gap in
  the stream: a dive begun before a loading screen used to fire on the first
  frame after it.

Not changed, and still as written above: the rule reads vertical speed and
height only. A steep descent from orbit trips it by design (1,300 m/s down at
100 km needs 0.86 g), and it has still never fired against the real game.

Not seen yet: a real crash, so the warning has never fired against the game.
The stream has no pitch and no terrain ahead; level flight into a hillside is
not warned of. What a hull can brake at is not sent, so 0.75 g is one pilot's
evening, not a ship's thrust.

**The seat card in words (1.4.31).** The Now page's older *In the seat*
card still printed the server's lamp names ("Warning lights: MISL flashing,
SHLD, WPN"). It now goes through `flightAlerts` like everything else
(`seatLampAlerts` and `lampSentence` in `web/app.js`): with the frame to hand
it uses the flight memory, so the steady caution and the two-second hold
apply; without it the server's
`warnings` are put back as the lamp states they were read from and said with
no memory. The overlay strip's lamp item ("MISL") and Settings'
Warnings line use the same words.

Until 1.4.2 the app kept one thing from the stream, the balance; the rest was
shown and forgotten. `TelemetryLogbook` keeps a line for every change of:

| Topic | From | Example |
|---|---|---|
| `game` | `game.state`, `game_mode`, `menu_open` (5.0, 1.4.6) | `in game · SC_Default · menu open` |
| `ship` | `vehicle.state.class_name` | `ANVL_Hornet_F7C_Mk2` |
| `seat` | `actor.state.locomotion`, `crew_role` | `SEATED · PILOT` |
| `mode` | `actor.state.operator_mode` (5.0) | `MINING` |
| `place` | `actor.state.location.hierarchy` (5.0), outermost first | `Stanton > ArcCorp > Area18` |
| `law` | jurisdiction and `armistice_zone` (5.0) | `ArcCorp · armistice` |
| `quantum` | `vehicle.state.quantum_travel` state and destination (5.0) | `TRAVELING to Hurston` |
| `contract` | `actor.state.tracked_contract` (5.0) | title, giver, n/m, objective, end |
| `crime` | `actor.state.crime_stat` (5.0) | `2` |
| `lights` | the ten annunciators, those not off or nominal; the lists show less (1.4.25, below) | `misl MAJOR_FLASHING` |
| `countermeasures` | `weapons.countermeasures` amounts | `DECOY 46 · NOISE 5` |

**The contract is remembered, not read per frame (1.4.5).** The game sends
`ActorContract.details` once per revision, "in the first frame of that
revision or shortly after"; every other frame carries the revision alone, and
the SDK says to "keep the last details received" (types.proto, 5.0.4). The
logbook (1.4.2), `--telemetry-check` (1.3.82) and the console (1.4.4) each read
the details off every frame, so a contract would have shown for one frame in
twenty a second and the logbook would have written "(no title)" after it.
`ContractMemory` now keeps them: one per reader that sees every frame, and a
new one per connection, since each connection is sent them afresh. A new
revision whose details have not arrived keeps the last ones. The deck's
mission key (1.3.55) already did this. Found by reading the proto against our
readers, before any real 5.0 frame was seen. `details.contract_id`, "stable
across accepts of the same contract", is kept too, for naming what paid.

and every event (`ACTOR_DEAD`, `ACTOR_DOWNED`, ...). Gauges that move every
frame are left out. The 5.0 rows are written as soon as the game sends them;
nothing gates them, so tonight's recording only confirms what will already
be in the logbook.

- **Where:** `telemetry-logbook/logbook-<local day>.jsonl` in the app's
  folder, one JSON line per entry `{at, topic, value}`, appended and flushed
  as it goes. A line cut short by a crash is skipped on reading.
- **Stretches:** a silence over two minutes (the wallet's span gap) writes
  `stream off` at the last frame; the next frame writes `stream on` and says
  every topic afresh. A topic never sent since the stream opened is not
  written; a topic the game stops sending is written as null ("no longer
  sent").
- **Size:** against the mock's 130 s flight, 19 lines and 1,641 bytes in the
  first 100 s: spawn, into the Hornet, gear and thruster warnings, the
  missile warning, two decoys (48 to 46), the hits with shields down.
- **Read back:** `/api/telemetry/logbook?days=N` (1 to 90), newest first, at
  most 1,000, with `cut` saying when there were more; `&since=<Unix ms>`
  (1.4.52) gives everything from a moment on instead, up to 20,000, which is
  how Tonight so far reads an evening. *Flight → Logbook* lists them, under *From the game's telemetry*. Leaving a ship
  shows as one line: lights and countermeasures going with it are folded
  into "ship no longer sent".

- **Checked against the log:** a `casualty` line says how each death or down
  in the stream compared with the log's, once both have been heard (below).

It is the history the next features read: money by activity, contracts
named against balance jumps, hours by ship and place.

## Deaths and downs

What the six recordings from 2026-12-19 to 12-31 hold, read with
`--telemetry-check` beside each evening's log:

| Moment (UTC) | Stream | Log |
|---|---|---|
| 12-29 05:13:15.5 | `ACTOR_LEAVE_SEAT`, `ACTOR_DEAD`, `ACTOR_DOWNED` in one frame; health gone | "Incapacitated" 0.2 s later, corpse lines 29.7 s later |
| 12-29 05:17:04.1 | `ACTOR_LEAVE_SEAT`, `ACTOR_DEAD` in one frame; health gone | Corpse lines 30.0 s later |
| 12-21 03:07:28.9 | No event; the pilot seated at health 91 before and after | Corpse lines: counted as a death, probably wrongly |
| 12-29 05:16:27.8 | No event; health 100 | "Incapacitated" |
| 12-29 20:12:20.0 | No event; health gone, awake at New Babbage 26 s later | "Incapacitated", no corpse lines |
| 12-29 20:14:26.8 | No event; health 100 | "Incapacitated" |

- **Neither side is enough alone.** The log is 30 s late for a death and can
  count one that was not; the events miss downs, and missed the pilot's
  health going at 20:12. `ACTOR_RESPAWN` and `ACTOR_SPAWN` have never come,
  not after either death.
- **One figure, never the sum** (`NowCasualties`). Each event takes the first
  log line from 10 s before it to 90 s after it, one line to one event. The
  total is the log's count plus the events no line answered, so it is never
  below the log's. A death only the stream saw counts at once and stays.
- **An event can be sent twice.** 3 of the 83 frames with an event repeated
  the frame before, about 50 ms on: seat events all three, but nothing says a
  death could not be. A sighting within 10 s of the last is the same one,
  however long it is held.
- **A restart** reads the events back from the logbook. Until the log's first
  line gives the session a start, no event is counted.
- **What the page says:** "from the game" when the stream reported every one,
  "inferred" when none, and otherwise how many of each it did.
- **`casualty` lines** in the logbook record the comparison: `ACTOR_DEAD at
  05:13:15.4 UTC: the log's death came 29.7 s later`, `no death in the log
  within 90 s`, or `The log's death at ...: no ACTOR_DEAD came` when the
  stream ran throughout. They are what will say whether the log can be
  dropped from the live count.
- **Unknown:** `ACTOR_DEAD` came with the "Incapacitated" toast, before the
  body was given up. Whether a pilot a medic then saves was also sent one is
  not known; the count would keep it.

`two-deaths` on the bench plays both real deaths, log and stream.

## The game's own state (1.4.6)

5.0 added a `game` block that the SDK's types.proto calls "always present":
`state` (FRONT_END for the main menu, LOADING, IN_GAME), `menu_open` ("true
while the pause menu is open") and `game_mode`, "for example SC_Default or
EA_Duel". Until 1.4.6 one Stream Deck key read it. `GamePhase` now reads it
for everything below.

**What sends it today.** Nothing that has been seen. The 4.10 stream had no
field 9 at all: the on-foot sample carried `actor` alone and the ship sample
`vehicle`, `weapons` and `actor` (above). The stand-in game sends no `game`
block either, and models 4.10 by sending nothing at all in menus. 5.0 is
expected to keep streaming through menus and loading screens, which is what
made this worth doing: without it the page would sit on the last place and
ship as if frozen.

**Mode names**, from the string table of the LIVE `StarCitizen.exe` on this
machine: `SC_Default` (the universe), `SC_Frontend` (the main menu), and 28
`EA_` modes (the names that appear three times each in the string table; the other
`EA_` strings, such as `EA_Timer_Tick`, appear once and read as sounds and
messages), whose names are Arena Commander's, Star Marine's and the
races': `EA_Duel`, `EA_FreeFlight`,
`EA_VanduulSwarm`, `EA_PirateSwarm`, `EA_SquadronBattle`, `EA_Elimination`,
`EA_TheatersOfWar`, `EA_GravRace`, `EA_ClassicRace`, the twelve
`EA_ExperimentalMode_n` and more. So `EA_` means not the universe. A name the
app has not met counts as the universe, so a renamed mode does not lose an
evening.

Where it is used:

- **The earning rate's hours** (`TelemetryWalletStore`): a second counts as
  streamed play only when the game is not in the main menu, not loading and
  not in an `EA_` mode. Such a second still records the balance, but it closes
  the open span, so the next second of play opens a new one rather than the
  two-minute gap bridging a trip to the menu. When the main menu sends no
  balance at all, the span is closed anyway (`OutOfPlay`). Money that moves
  outside play is kept as a point and left out of the rate, as money moved
  with the stream off always was.
- **The pause menu counts as play.** The universe does not stop while it is
  open: a quantum jump, a refinery job or a cargo timer carries on. The log's
  own in-game hours, which the trading rate divides by, count it too, so the
  two rates keep the same clock. "Menu time is left out" on the trading card
  means the main menu, and still does.
- **Now.** The console says *Main menu* or *Loading* where the place goes,
  with a MAIN MENU or LOADING chip, instead of the last place and ship. The
  top bar's mode line and the Flight ribbon say the same. The pause menu adds
  a MENU OPEN chip and changes nothing else. An `EA_` mode adds an
  ARENA · <mode> chip (`EA_VanduulSwarm` reads *Vanduul Swarm*). The overlay
  strip's first line says Main menu or Loading.
- **The logbook** has a `game` topic: `front end · SC_Frontend`,
  `loading`, `in game · SC_Default · menu open`. The Logbook list reads
  SC_Default as "universe". Opening and closing the pause menu writes a
  line each time.

Without the block every one of these reads as before, and a closed game is
closed whatever its last frame said.

Checked against the stand-in game, with values held over its script on the
control port: `/api/now` read `game` as null with nothing held; with
`game.state = FRONT_END`, `game_mode = SC_Frontend` it read
`countsAsPlay: false`; with IN_GAME, `EA_Duel` and `menu_open` it read
`arena: true`; the logbook wrote `front end · SC_Frontend`,
`in game · EA_Duel · menu open`, then null when the hold was cleared.
**Against the real game** (2026-12-20): 5.0 sends the block in the main
menu, FRONT_END with SC_Frontend for 183 frames (9.5 s) before the first
load. `actor.state.uec_balance` does not come with it there, nor in 1,602 of
the 1,662 LOADING frames. LOADING lasts long enough to see: two loads, one of
99 s. `menu_open` was true for one stretch of 69 s. **Still unseen:** whether
it covers mobiGlas or only the Esc menu; nothing in the frame says which was
open.

## Recording it (1.3.81)

*Settings → Game telemetry → Record the stream to a file* keeps the
stream in `telemetry-recordings/telemetry-<local time>.qwtel` in the app's
folder, so an evening of 5.0 can be read afterwards. It exists because the
feature review ([telemetry-review.md](telemetry-review.md)) found that no 5.0
frame had been looked at, and the CLI probe needs a console open beside the
game.

- **The file** starts `QWTEL1\n`, then per frame the Unix milliseconds
  (8 bytes), the length (4) and the message as the game sent it, all
  little-endian (`TelemetryRecording`). Undecoded, so a field this build's
  table lacks is still in the file. `--telemetry-replay` reads it and the
  CLI's untimed files alike, and labels each change with its UTC time,
  Game.log's clock.
- **Thinned** (`TelemetryThinning`): kept are the first frame, any frame
  with an event, any whose sections or non-float values changed, and one a
  second otherwise. Against the mock's flight, 74 of about 1,150 frames in
  72 s, 30,627 bytes, with every gear and lamp change at its own time.
- **Read against the review** with `--telemetry-check <file>` (1.3.82,
  `TelemetryCheck`): location, quantum travel, events, operator mode, the
  tracked contract, the seat and the balance, each when it changed, merged
  with the Game.log events of the same minutes (`--log <file>`, or the
  install's log and backups) into one timeline, `T` for telemetry and `L` for
  the log. A field the table does not know is listed first: it means the
  game's schema moved on. Against the mock, whose 4.10-shaped stream sends
  none of the 5.0 fields: 95 frames, every 5.0 topic `(not sent)`, the seat
  and two events.
- **Its own switch** in `telemetry-recording.json`, not in the telemetry
  settings, whose changes remake the connection. One file per recording,
  opened at the first frame, closed when switched off; it stops itself at
  512 MB. The file being written cannot be deleted from the card; nothing
  outside the folder can be named.

## The mock

For when Star Citizen is not running. The [test bench](test-bench.md) starts it
together with a sandboxed app and gives it a page of switches and gauges;
on its own:

```powershell
dotnet run --project src\Quantumwake.LogSim -c Release -- --telemetry-mock
dotnet run --project src\Quantumwake.LogSim -c Release -- --telemetry-mock --replay stream.bin
```

It serves the same HTTP/2 gRPC stream on the game's own port, 2942, so the app
needs no change of address. It cannot start while the game holds the port;
`--port 2952` picks another, and the address then goes in the endpoint
setting. Without `--replay` it plays `TelemetryFlight`, a 130 s loop:

- 8 s of menu, sending nothing;
- on foot, then seated and powered up on a planet pad;
- lift-off at 42 s, gear up at 50 s, space at 62 s;
- a missile warning at 75 s with two decoys fired, hits at 82 s, decoupled
  from 90 to 96 s;
- landing at 118 s, out of the seat at 124 s and 45,000 aUEC paid at 126 s.

The values follow what the real stream did: a surface instrument turns into
the "no reading" marker or stops arriving in space, quantum fuel is never
sent, and a value at its default is left out. The ship is a Hornet with
made-up entity numbers. Its shape is plausible, but nothing in it was measured
on a Hornet.

The control page on the next port (2943 by default) seeks the script,
pauses it, holds any value over it (gear down, decoupled, missile warning,
hydrogen at 8%), fires an event or sends the stream back to the menu. Its
`POST /set` takes `{"path": value}` with the same paths the decoder prints.
Since 1.3.52 it also answers the two action calls, and its `/state` lists
what it was asked to run under `triggered`, newest last. That is how a deck
key or a spoken command can be checked without the game.

Checked on this machine, 2026-11-29: with the mock on 2952 and a second
server pointed at it, the Settings card read 15.8 frames a second and showed
the Hornet, the flashing missile warning and the decoy count falling to 47.
An endpoint of `http://192.168.1.5:2942` was refused. Pressing "Add the line"
twice on a LogSim install added one line and kept one copy.

## History

- **2026-12-18:** CIG made the API official and published SDK 5.0.4 and
  StarDeck (see above). The PTU of the same day (5.0.205.26720, 13461600)
  matches the table with 0 differences.

- **5.0 PTU, 2026-11-25 onward:** the server stopped answering from build
  13273298 (GitHub issue ROBdk97/star-citizen-local-telemetry#1). On this
  install, build 13284307 with `server.game.telemetry.enabled=1` in `user.cfg`
  logged the setting as true, but nothing listened on 2942. A
  `<CVar Config loaded> /cvars/environment:PTU/...` loads from CIG at start-up,
  which is the likely kill switch.
- **5.0 PTU 5.0.203.55743, 2026-12-04:** the passphrase arrived (see above),
  with options to copy and regenerate it. The schema is still 47 messages and
  14 enums, every difference from the LIVE table an addition.
