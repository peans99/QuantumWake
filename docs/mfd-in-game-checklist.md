# The MFD in game: one evening's checklist

Everything on the MFD's FLIGHT, POWER, SHIELDS and BODY pages was built
against the game's telemetry schema, two real recordings (a Hull B on
2026-11-29, docs/telemetry.md) and the test bench. Much of it has never been
seen on the Cougars in a real game. This list is what one evening of ordinary
flying can settle, most of it without going out of the way. Each item says
what to look for and what to bring back.

## Before you fly

1. **Record the stream.** With the game's telemetry on (Settings → Game
   telemetry), run `pwsh -File tools\record-evening.ps1` and leave it running.
   It keeps one-minute pieces in `Documents\Quantum Wake recordings\<date>`.
   The game numbers each client that connects (`Client connected (id=N)` in
   the log), so the app and the recorder can both read it. Two clients at
   once has not been seen yet. If the app's telemetry stops while the
   recorder runs, that is a finding too.
2. **Hand the Cougars over** (MFD setup → Who runs the Cougar buttons →
   Quantum Wake) **with the game closed**. On 2026-12-02, 22 Cougar buttons
   were still bound by the game. Applied while the game runs, the change
   arrives as a pp_rebindkeys import file instead.
3. **Note the time you start.** It lines the recording up with `Game.log`.

## While you fly

Tick what you see, or note what you see instead.

| # | Do | Look for | Built in |
|---|---|---|---|
| 1 | Press any FLIGHT/POWER switch from the Cougar | The game reacts; nothing else fires | 1.2.104 |
| 2 | Climb above 1 km over a planet | FLIGHT's tape reads **R-ALT km** with a figure (radar), or **ALT km** (sea level) | 1.2.106 |
| 3 | Come down to a pad | Under 300 m and descending: the FLIGHT button lights (or the page turns, if Landing is ticked) | 1.2.77, 1.2.123 |
| 4 | Descend under 100 m with the gear up | **GEAR UP** in amber | 1.2.83 |
| 5 | Get locked or shot at | **MISL** / **HIT** lamps on POWER, the right frame turns to Target | 1.2.74, 1.2.107 |
| 6 | Toggle shield power | SHIELDS and POWER read **SHLD OFF** / **SHLD ON** | 1.2.79 |
| 7 | Stand up from the seat, walk, sit down | FLIGHT's legend reads **BODY** while out of the seat and turns back at once on sitting | 1.2.124 |
| 8 | Look at WEAPONS in a ship with guns | Each gun by name, **READY**, **NOT READY** or **OFF**, and the diamond on the guns in the group. Are the names the game's? | 1.3.14 |
| 9 | Change weapon group, or power a gun off | Do the diamonds move? Does the gun go **OFF**? | 1.3.14 |
| 10 | Decouple, then couple again | **DECOUPLED** beside FLYING, gone again when coupled | 1.2.141 |
| 11 | Use cruise control, if the ship has it | Does **CRUISE** appear? Only the field's name says it should: never recorded | 1.2.141 |
| 12 | Walk into a radiation zone, if the evening takes you near one | BODY's **RADIATION** box: what figure, and does the game's HUD agree? | 1.2.141 |
| 13 | Get downed (a long fall will do) | FLIGHT turns to BODY with **DOWNED** at the top; it goes back on respawn or when you sit | 1.2.141 |
| 14 | Planet surface, outside the ship | BODY's **OUTSIDE** temperature: does it move off 21 °C? | 1.2.78 |
| 15 | Fly with a Stream Deck | Gear, lights, doors and assists lamps follow the game | 1.2.73 |

Items 11 to 14 are only for if the evening goes that way. The others come
with any flight.

### On Star Citizen 5.0 (1.3 line)

Only if the 5.0 stream answers at all (Settings → Game telemetry says
streaming). It was off on the PTU when last tried.

| # | Do | Look for | Built in |
|---|---|---|---|
| 16 | Switch NAV and SCM | FLIGHT shows **NAV** / **SCM** beside FLYING | 1.3.44 |
| 17 | Quantum jump | FLIGHT's **QT** line: aligning, spool and calibration climbing, the destination, ETA counting down | 1.3.44 |
| 18 | Take damage | POWER's **HULL**: a percentage or a big number? At what value does the game's own HUD call it critical? | 1.3.44 |
| 19 | Take a shot on one known side | SHIELDS' **READ** line: which numbered face drops? (Front = 1?) | 1.3.44 |
| 20 | Pick up a CrimeStat, if it happens | **CS n** on FLIGHT and BODY | 1.3.44 |
| 21 | Fire decoys until three are left, then noise | **"Decoys low"** once three or fewer decoys are left, **"Noise low"** the same for noise, each said once. A burst that jumps from 8 to 0 should still be called. | 1.3.67 |

## Afterwards

- **MFD setup**, under *Turn the page by itself for*, now shows what Follow
  the action did over the last week: how often it turned the page, for which
  reason, and how many of those turns you pressed away from within ten
  seconds. A reason whose turns are mostly pressed away from is a tick to take
  off, or a timing to change. That record is kept on every evening, not only
  this one, in `mfd-follow.jsonl` in the app's data folder.
- **Bring back** the recordings folder, the checklist with what you saw, and a
  screenshot of anything that looked wrong. A screenshot of the game's own
  Self Status screen (left MFD), healthy and damaged, would also unblock the
  hull-critical callout.

The recordings carry your aUEC balance. They are for checking the MFD, not
for committing as test fixtures.
