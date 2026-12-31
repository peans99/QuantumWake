# Screen insight

A plan for reading a Star Citizen screenshot and saying what is in it: what the
item is, what the install knows about it, and what UEX says it sells for.

Written before any code. Everything under **Verified** was checked on this
machine and carries what was found; everything under **Not yet known** is
waiting on a real screenshot and is marked as waiting rather than guessed at.

---

## The one rule this feature is built around

**The app reads a file. It never reads the screen.**

> Since 1.1 this is the rule for screenshots, and no longer the rule for the
> app: on 2026-11-05 Nicolas chose to read the screen live as well, opt-in and
> asked at start. What changed, what did not, and why is under
> [Reading the screen live](#reading-the-screen-live-2026-11-05) below. This
> section is left as it was written, because the reasoning in it is what the
> live reader is still held to.

Enumerating windows, grabbing a framebuffer, or hooking a hotkey that captures
the display is the class of thing anti-cheat exists to notice, and it is not
worth a feature. A PNG the pilot saved is inert — reading it is the same act as
reading `Game.log`, which this app has always done.

So: no capture APIs, no window handles, no screen hotkey. The pilot takes the
shot however they already do; the app watches a folder or accepts a drop.

That is a constraint on the implementation, not a limitation to apologise for.
It also means the feature works on a screenshot taken last week, on another
machine, or sent by somebody else.

---

## What the licence actually says

Read from the [EULA](https://robertsspaceindustries.com/eula) and the
[Terms of Service](https://robertsspaceindustries.com/tos) rather than from
forum wisdom. Quoted so the wording can be checked rather than trusted.

Nobody here is a lawyer and this is not advice. It is the text, and what the
text plainly does and does not cover.

### Named and prohibited

| Clause | Where | Does this feature do it? |
|---|---|---|
| "any software that reads areas of RAM used by the Game to store information about a character or the game environment" | EULA §I | **No.** Nothing touches the game process. |
| "intercept, emulate or redirect the communication protocols used by RSII" | EULA §I | **No.** No network traffic of the game's is touched. |
| "Modify or cause to be modified any files that are a part of the Game Client in any way not expressly authorized by RSII" | EULA §I | **No** — for this feature. See below for what does. |
| "Use cheats, automation software (bots), hacks, mods or any other unauthorized third party software designed to modify the Game experience" | EULA §I | **No.** Nothing is automated and the game experience is unchanged. |
| "'auto' software programs, 'macro' software programs or other 'cheat utility' software" | ToS | **No.** No input is generated. |
| "'bots', 'spiders', 'scrapers' … data scraping or harvesting" | ToS | **No.** That clause governs the RSI Services - their site and servers - which this app never contacts. |

### Not mentioned at all

**Neither document says anything about screen capture or screenshots.** Not
permitted, not prohibited — absent. So the honest position is that reading a
screenshot is unaddressed rather than blessed, and the argument for it is that
it does none of the things that *are* named.

What the ToS does address is fan content, and generously: "You may make review,
gameplay, tutorial, or fan commentary videos using RSI Content". A player is
plainly expected to capture what is on their screen. What they may then do with
it locally is not restricted anywhere in either document.

### Where the real exposure is, and it is not here

Two things this app already does sit closer to the line than anything in this
plan.

**The label overlay writes to the game folder.** Installing item labels — and
StarStrings — replaces `Data\Localization\english\global.ini`, which is a file
that is part of the Game Client. The EULA's wording is "Modify or cause to be
modified any files that are a part of the Game Client in any way not expressly
authorized by RSII". A text mod is a long-standing and openly tolerated part of
this community, and the app is careful to back the file up and put it back — but
tolerated is not the same as authorised, and this document should say so rather
than let a screenshot reader carry a worry that belongs elsewhere.

**The catalogues are read out of `Data.p4k`.** Item names, ship data and the
star map's own paragraphs come from the install's proprietary archive, which
requires understanding its format. Whether that is "reverse engineer" or merely
"read a file the user owns" is a question this doc cannot settle, and it is
worth knowing that it is the older question.

Neither is a reason to stop. Both are reasons not to pretend the new feature is
where the risk lives.

### The limit this feature sets itself

Reading a saved file does none of the named things, and it is also the variant
that stays furthest from the game process: no window handles, no capture APIs,
no hooks, no hotkey that grabs the display, and nothing running while the game
runs. The image is a file on disk like `Game.log` is a file on disk.

If that ever stops being enough, the answer is to stop — not to find a cleverer
way in.

---

## Reading the screen live (2026-11-05)

Nicolas decided to prototype reading the screen while the game runs, on the
`dev110` line, as a feature each pilot turns on or off and is asked about when
the app starts. This section is the evidence that decision was made on.

### The clause the table above left half-quoted

The EULA's §I bullet is longer than the table quotes it. In full it opens:
"Use any unauthorized third party software that intercepts, "mines", or
otherwise collects information from or through the Game or the Website" - the
part about reading RAM is its example, not its limit - and it ends by saying
RSII "may allow certain third-party user interfaces at its discretion". That is
broad enough to reach a screen reader. It is equally broad enough to reach what
this app has done since its first release - read `Game.log` and `Data.p4k` -
so reading the screen live is more of the same exposure, not a new kind. The
Terms of Service were updated on 2026-10-30 and still say nothing about screen
capture.

### What others do, openly

Smart Citizen 3.0 (released 2026-11-04) has an overlay that reads pixels under
the radar and reads `Game.log`; its FAQ says "CIG has not said anything about
overlays like this". SC Toolbox and SC Assistant capture the screen with
`mss` and run OCR on it. Datarunner OCRs trading terminals for UEX. Each draws
the same line: no memory, no injection, no input. No report of a ban for any of
them was found - which is not evidence of safety, and is said as such to the
pilot when asked.

### The line it holds

- Pixels copied from the desktop over the game's window - what a screenshot
  key would save - and nothing else.
- Only while Star Citizen is the window in front. Alt-tabbing stops it.
- The game is found by its window title and class. Its process is never opened,
  its memory never read, nothing is injected or hooked, no input is sent.
- Each frame is overwritten by the next and deleted when reading stops. What is
  kept is the reading, not the picture.
- Off until the pilot says yes. The question is asked once at start - after
  first flight on a new install, on the next start on an existing one - and
  "Not now" is an answer that is kept.

Voice commands (1.2.0) are the exception to "no input": a separate switch,
off until turned on, that presses one game key per spoken command. That is
not this feature, and turning one on never turns on the other; their own
reading of the macro clause is in [voice-commands.md](voice-commands.md).

### Why GDI, and what that settles for the Store

Windows.Graphics.Capture was the obvious API and the wrong one here. With a
package identity - the Microsoft Store's MSIX - a program capturing a window on
its own needs the `graphicsCaptureProgrammatic` capability and sits behind a
per-app "Screenshots and screen recording" privacy switch, which has been
reported to default to off and to turn itself off again across updates; hiding
the yellow border needs a second capability and a second consent. All three
capture capabilities are general-use, not restricted, so none would have needed
Store approval - but the downloaded exe and the Store copy would have behaved
differently, and the Store copy unreliably.

`BitBlt` from the desktop needs none of it. The desktop is already composited,
so a game in borderless or windowed mode is on it; the copy works the same in
both editions, with no capability, no prompt and no border. The one thing it
cannot see is exclusive fullscreen, which never reaches the desktop and copies
as pure black - detected, and said on the page.

### The prototype

One screen: the mining scan panel, which the screenshot reader already reads.
A frame every two seconds goes through exactly the screenshot path - same
engine, same second looks - and a scan is kept as one reading a rock, updated
while the rock stays selected (`LiveRocks`). Every other kind of frame was
read and shown as "last seen" on the Log page, and not stored.

**1.1.21: live replaces the screenshot.** Every screen the screenshot reader
has a reader for is now kept from live frames too - Loadout, Map, Contracts,
Fleet, Reputation, Kiosk, Refinery - so with reading on, Print Screen is not
needed for any of them. `LiveScreens` keeps one reading a screen, under the
`live-<time>` name it was first kept as:

- *Which screen* is what the screen names: the ship in the loadout, system and
  place on the map, the selected contract (or the list), the organisation and
  tab in Rep, the kiosk's side and ship, the refinery's station and stage. The
  Fleet Manager is one screen. A frame that names nothing is not kept.
- *Never from one frame.* The next whole-frame read, two seconds on, has to
  name the same screen. A tab flicked past or a frame mistaken for a terminal
  is not what a screenshot would have been taken of.
- *Replaced, not added to.* A later frame replaces the reading when it filled
  in more values (every value the readers filled, counted alike), or when it
  reads as much but says something different on two frames running - a kiosk
  after a purchase, not a digit the engine read differently once.
- *Two minutes away* and the next look is a new reading.
- *Not kept live:* tooltips, because hovering down an inventory would keep one
  an item and push the one loadout reading of a ship out of a 300-entry log;
  frames of nothing, and mobiGlas apps with no reader whose balance did not
  read, which would be the same unreadable line every two seconds.
- *The balance alone (1.1.22).* A mobiGlas app with no reader is kept when the
  balance in its bar read, as one wallet reading whichever app it was on - the
  home screen is where a pilot looks at their cash. In Nicolas's log 72 of 155
  readings carry a balance, and 9 of those are such screens, which 1.1.21 left
  behind. Because the Ledger counts the cash on from it, a wallet reading needs
  the same figure on two frames running before it is kept at all, not just the
  same screen; a new figure renews it the same way. These readings stay out of
  the Log's review queue, which is for screenshots a reader could be written
  from and has no capture to show for a live one.

Screenshots stay the way in wherever live reading is not used: on Linux, which
has no capture and so never offers the switch, and for any pilot who leaves it
off - the screenshot watch and its buttons are unchanged, and nothing about them
depends on the live switch. Screenshots the pilot takes are still read while it
is on, too, so a screen photographed then is in the log twice: once by its
file, once live. A live reading the pilot invalidates stays invalidated as
later frames renew it (`ScreenReadingStore.Renew`); a file read again on a
press starts afresh, as it always did. A renewal moves `ShotAt` to the newest
frame and keeps the first in `FirstAt` (1.1.23): the haul planner ties a
Contracts card to the haul it was opened by when it is seen within 15 s of the
acceptance, and a live card renewed for a minute had moved out of that window,
which brought back the 25 Oct mix-up where one Carbon haul took the other's card.

One check says less live than it does from a file: a renewed live kiosk's
wallet is checked against the newest balance *before* it, which is the same
reading's previous version a few seconds older, so it reads as matching. The
ledger's baseline is still right; only that verdict in the Log carries no news. A live reading
has no file, so the Log page offers no "Read again" for one, and the queues that
re-read old screenshots (`Unmeasured`, `Misfiled`, `Doubtful`, `Unjoined`) skip
it because they ask for the file first.

Not yet checked on real footage: none of the recordings on this machine shows a
terminal or a mobiGlas app for long (the 2026-11-05 OBS recording is combat,
the Elguapoe and Risbo streams are mining), so how often a live kiosk or Fleet
frame reads as fully as a screenshot of it is still unmeasured.

### The Freight Manager (1.1.24)

`ScreenKind.Freight`, the hangar's freight terminal, written from frames of a
4.10 video rather than this install - the evidence is in
[delivery-run.md](delivery-run.md#what-the-freight-manager-shows-1124). Read
whole by Windows and anchored on `FREIGHT MANAGER`, which it read on all 35
frames; checked before the commodity kiosk, whose rows a confirmation's tiles
resemble. Two stages: `list` (the elevator's and warehouse's capacity, each
contract's issuer and title) and `confirm` (per contract its title, time
remaining, and each crate size with its commodity). `FreightSecondLook` reads
each tile again at ×2 with the panel reader, for the commodity's spelling and a
size whose digit the whole read lost. On the four fixture frames, through the
same path the live loop takes: every title, three of four capacities (the
fourth read `n Isooo`, past folding back), all six tiles' sizes, five of six
commodities - the sixth is under the pilot's cursor.

**Crate counts are not taken**, and the negative result is the point of
writing it down: the `11/11` under a tile read as `1/1` on about half the ONNX
reads at every scale and patch tried, which is a manifest 80 SCU short that
looks right. Kept live like the other screens: the list as one reading, a
confirmation as one per set of contracts on it. It was up five or six seconds
each time on the video; a pilot who clicks CONFIRM straight away leaves
nothing behind.

This install has four frames of the same terminal (12 Sep, 24 Oct), seen at an
angle: Windows' `TextAngle` was 7.4, 10.5, 10.3 and -5.3 degrees on them, and
-3.6 to 2.1 on the video's. Its word boxes are positions in a copy of the frame
it has turned straight, not in the frame - rotating them back by `+TextAngle`
about the frame's centre lands within a few pixels of ONNX's own boxes (24 Oct
21:58: `B SCu` at 1409,612 → 1433,558 against ONNX's 1431,559; the video's
3:42: 892,607 → 886,632 against 887,628). Uncorrected, a close read sized off a
Windows line looks 50 px from the tile on a 10° frame, which is how the next
contract's title was taken for a tile's commodity. 1.1.24 reads these frames
without the correction.

**1.1.25: close reads are cut where the text is.** `WindowsScreenReader`
keeps the angle of each whole read (`ITiltedReader`), and every second look in
`ScreenInsightService` goes through `ScreenGeometry.Straight`: the patch, worked
out from the whole read's lines, is turned onto the frame (the box around its
four turned corners) and read there. The whole read's lines are **left in the
engine's straightened copy**. Turning them all onto the frame was tried first,
and it slanted the Fleet Manager's rows on a frame at -8.1 degrees and lost a
ship from it. What a second look reads comes back into that copy when it is
added to the whole read's lines (the wallet, the Freight Manager), and stays on
the frame when the look parses its patch alone (the mining scan panel, which is
HUD type drawn level even when the engine's angle for the frame is not).

Measured over all 155 screenshots in this install's folder, before and after,
reader by reader (the run before was repeated and matched itself exactly): 3
changed, none for the worse. The Freight Manager's four frames went from 6 of
13 crate tiles with a commodity named to 11 (CARBON and POTASSIUM on 24 Oct),
and a 19 Sep loadout frame now reads its
balance, 2,316,338 aUEC - the figure three screenshots seconds earlier had read,
which this one did not use. No kind changed; the 25 Rep readings, 38 Contracts
and 5 Fleet frames are identical.

A negative result from the same run: the first attempt also turned a 3 Oct
mining scan from unreadable into Raw Silicon, 4,294 kg, and that was luck. The
panel's close read flips between all and nothing when its patch moves by a
pixel - 2615.8,522.5 read the panel, 2616.3,521.5 read nothing - because it needs
two of four sizes to agree. It is not claimed as a fix.

Not yet seen on a running game: the window class (`CryENGINE` is assumed, and a
mismatch says what it found instead), how long the engine takes over a live
frame at full resolution, and whether a scan read live agrees with the same
panel screenshotted.

### The target panel (1.1.2)

Measured on Nicolas's OBS recording of 2026-11-05 (`2026-11-05 20-55-25.mp4`,
2 h 24 min at 1716x720, half his 3440x1440), a Tactical Strike Group run with
two long fights. Frames were taken every 6 s over 00:29-00:36 and
01:57-02:04, scaled back to 3440x1440 and read with
`Quantumwake.Cli --target <folder>`. Nothing was measured on a live game yet:
live reading was not switched on that night (no `live` folder), and the
recording is blurrier than the screen, so these numbers are a floor.

**`Game.log` names the hulls around, never the one locked.** That session's
log has an `ATC_Reset_VehiclesBeingStoredCleared` line for each ship that
streamed in - `ANVL_Paladin` 33, `VNCL_Blade` 21, `VNCL_Scythe` 18,
`VNCL_Glaive` 17 - and `CEntity::OnOwnerRemoved` force-detaching a ship's
parts when one went away (`VNCL_Glaive_Thruster_side_left`). No line says
which ship was locked, whether it was hostile, or its name as the panel
prints it; `SD-5313`, the callsign on a locked Outlaw, appears nowhere. So
the screen is the only source for the lock. The log's list of hulls nearby
is a cross-check the signature candidates could use - not used yet.

**What the panel carries.** Under the mission box, top right, four rows in
the same order on both ship HUDs seen: three signature figures - EM, IR, CS,
each with a smaller figure under it - then the name, `FACTION`, and
`VELOCITY` with the range in brackets: `VELOCITY • 43M/S (2.55KM)`. One HUD
writes the rows as loose text, the other in boxes with label and value
apart, and the panel sits in a different place in each - so it is found by
its words, never by position.

**The name is often UNKNOWN.** Most fighters stayed `UNKNOWN / FACTION •
UNKNOWN` for their whole fight; a name appears once the target is scanned,
and the moment it does - 02:00:10, `UNKNOWN` turning into `VANDUUL BLADE` -
is the "target identified" callout.

**CS names the hull anyway.** The third figure is the hull's largest
cross-section face times its armour, cut (not rounded) to a hundred:
Idris-P 60,000 read `60.0K`, Perseus 35,430 read `35.4K`, Vanduul Blade 10,418
read `10.4K`, Glaive 11,922 read `11.9K`, Gladius 9,779 read `9.7K`, Paladin
28,580 read `28.5K` - the Paladin is the one that shows it is cut. It is
steady through a fight (23.9K on every frame of one lock for 30 s), so an
UNKNOWN can be narrowed to the hulls in that hundred; `ShipSignatureBook`
does it from the Garage digests. The Blade's `10.4K` was on screen for 25 s
before the game printed its name.

**The hologram is damage, not hostility.** It turns red, but the Idris-P the
party was defending (ship health 24%) was drawn red, and Vanduul fighters
went from white to red over a fight. Hostility is the colour of the locked
target's label in the world - the only label with a speed in brackets,
`1.2km (26m/s)` - red for hostile, blue for party; and, when that label is not
read, a faction that was only ever shooting: Vanduul, Outlaws, Shattered
Blade.

**0 m/s is not disabled.** The Idris-P and a turret both sat at 0 m/s for
minutes. "Target disabled" is said only of a lock seen moving above 15 m/s
that then reads zero twice.

**The engines are not equal here.** Over the 137 frames:

| | panel found | named | CS | speed | time a frame |
|---|---|---|---|---|---|
| ONNX, whole frame then panel | 109 | 56 | 68 | 71 | ~1 s whole, ~130 ms panel |
| Windows OCR alone | 73 | 27 | 45 | 10 | ~120 ms whole, ~30 ms panel |
| Windows whole frame, ONNX panel | 109 | 57 | 67 | 68 | ~175 ms whole + panel (~256 ms with the label search), ~126 ms panel |

Windows' engine read the boxed HUD's `VELOCITY` and `FACTION` labels on no
frame at all, and named a Vanduul fighter on two. So the panel is read with
ONNX whenever its models are already on disk - never fetching them for this -
and the panel's own range, upper-case `KM` in a bracket, finds the row when
the label is missing.

Misreadings folded, all seen: `VELOCTY`, `VELOCY`, `VELCCITY`, `l_VECCtry`;
`FAETION`, `PACTION`, `FASTION`, `FACTON`, `AGTON`, `CTION`, `STION`; `UNKNOWH`,
`UMKOWN`; `OM/S` for 0, `1B3M` for 183, `IO.4K` and `10.AK` for 10.4K;
`Yanduul`, `Vandull`, `Vanduley`.

**Not ONNX for everything (1.1.5).** Asked whether to switch fully. On the
recording, ONNX for the whole frame as well read the panel no better (found
109, named 56 against the mixed 109 and 57) and the lock label somewhat more
often (47 frames against 34; 13 hostile locks against 11), at about 1.0 s a
whole frame against 0.26 s. On the 83 screenshots in this install, through
the whole screenshot path, ONNX took 978 ms a shot against Windows' 105,
read the Map footer on 2 where Windows read 5, lost a refinery quote's price
and a scan's SCU, and gained one Mining and one Reputation frame. The
screenshot readers were tuned on Windows' engine; it stays for whole frames,
and ONNX for the target panel and the label search.

**Odds for an UNKNOWN (1.1.5).** `ShipSignatureBook.Weigh` turns three clues
into rough odds: the cross-section (a hull inside the panel's hundred counts
in full, one just outside a third), the ship classes `Game.log` saw stream in
over the last twenty minutes (`NearbyHulls`, x8), and the faction line
(Vanduul x20 for a Vanduul hull, any other faction x1/20 for one). They are
weights, not measured frequencies, and both pages say "rough odds". Replayed
on the recording with the session's own log (`--target <frames> --log
<Game.log> --start <UTC> --step 6`): an 11.9K fighter that stayed UNKNOWN
from 02:00:54 to 02:01:18 into the recording showed Vanduul Glaive 80%,
Mustang Gamma 10%, Mustang Omega 10% - the game printed VANDUUL GLAIVE on a
lock of the same figure at 02:02:48, though whether it was the same ship
the frames cannot say; the first fight's 13.5K fighter showed RSI Scorpius
75%, Ares Ion 20%, Aurora Mk II 5%.

The same replay found two lock-tracking faults, fixed with it: a 12% change
of figure was taken for the same ship, which kept the Glaive (11.9K) on the
Scythe's named lock (13.5K is 12.7% away); and an unread figure between two
changed ones reset the count, so the switch from the Perseus to a Blade was
missed. Now 5%, an unread figure counts for nothing either way, and a named
lock that reads UNKNOWN twice is a new ship.

Open: the same numbers on a live game at full resolution, how much the
second-a-tick pace costs the game's frame rate, and whether a lock label read
live is red as often as the panel says hostile.

### The scan panel at 2560, from a MOLE (1.1.10)

Measured on a public stream rather than this install: Elguapoe's "Star
Citizen 4.10 | Solo Mole Mining High QUALITY MINERALS -- LIVE"
(<https://www.youtube.com/watch?v=I_-XJnIwOy0>, 2026-08-31), 2560x1440, MOLE
turret at Daymar's dust. Two stretches, 01:06:00-01:20:00 and
01:31:30-01:34:00, one frame every 5 s: 200 frames, read through the whole
screenshot path. The stream is someone else's and stays out of the repo.

| | frames made a scan | time a frame |
|---|---|---|
| Windows' engine alone | 3 | ~106 ms |
| ONNX alone | 135 | ~1.6 s |
| Windows whole frame, ONNX second look (1.1.10) | 128 | ~0.7 s |

Every rock in the stretch was read on at least one frame by the last; the
one exception is a 121 kg rock ONNX also caught on one frame only.

Three things stood in the way, each seen:

- The rock's floating label runs into the title: "117RKICAN RESULTS",
  "117kb6CAN RESULTS". Any line ending RESULTS is the title now; the three
  labels under it are still what make it the panel.
- Windows' engine often loses the title altogether. The second look then
  starts from COMPOSITION with an SCU figure on its row (the 839 kg rock,
  "COMPOSITION" / "3.39 SCU"), or, when COMPOSITION is lost too - read
  "z:coMAOS1it0N" - from the difficulty word with an SCU figure 3.5 heights
  under it (the 1,036 kg rock, "EASY" / "4.22 scu"). The words are the
  game's: Easy, Medium, Hard, Challenging, Impossible
  (`ui_Mining_MiningLaser_DifficultyForecast_*`).
- The second look now reads with ONNX when its models are on disk, and a
  scan two of its looks agree on makes the frame a scan even when the whole
  read did not.

During extraction the panel keeps its title and shows 0.00 for everything;
those frames read as "0 kg, 0% resistance, 0 SCU", which is what is there.

Single frames still misread a digit - 5,198 for 6,198 kg, 939 for 839 kg -
which LiveRocks' 2% mass rule would take for a second rock.

Seen on the same frames and not read yet: LASER INTENSITY; the laser and
module stats; and the CARGO block - "CARGO 10.22 / 100.00 SCU" with each
material's quality and SCU underneath.

### The charge window (1.1.11)

Same stream, 01:06:00-01:20:00 at one frame a second: 845 frames.

**What the HUD draws.** Right of the reticle, two green arcs climb from
CHARGE LEVEL: the outer one is the charge, the inner one the laser
intensity. The optimal window is a short yellow bar, about 60 x 24 at 1440
high, with "◄ OPTIMAL" beside it and OVERCHARGE above; the charge arc's top
meets the bar's right end. While the charge sits in the window the bar
turns green from the left, and when it is full the rock breaks and the bar
goes. Red on that HUD is the overcharge zone; the bar never turned red.

**Read from pixels, not words.** Windows' engine read the "OPTIMAL" label on
none of 11 frames sampled, and "CHARGE" only as half of OVERCHARGE. So
`ChargeWindow` finds the bar by colour - its yellow, about 230/205/70, at
least 0.8 of its red in green and blue under 0.45 of the green, which
Daymar's sand (232/115/53) and sky (249/179/113) both fail - then reads the
fill as the bar's green share and the charge as the topmost green in a lane
just right of it. About 22 ms a frame, the pixel read included. While a bar
is held only its neighbourhood is read, so the loop takes a frame a second.

**The rock at 01:09:55-01:10:28**, second by second: the tip 5.8 bar heights
under the window, then 5.4-5.9 for fourteen seconds, 2.5, 1.5, 0.6; in the
window from 01:10:15 with the bar filling 3%, 14%, 22%, 28%, 33%, 43%, 50%,
57%, 66%, 73%, 79%, 87%, 91%, 96%; then no bar. Over the 845 frames the
watch said "In the window" and "Rock cracked" eight times each, and "Out of
the window" once. Two of the cracks, checked by eye: the rock in fragments,
then EXTRACTION MODE.

**Noise, and the rule it set.** Single frames made a bar of the ship's yellow
floor and of the cargo arc in extraction mode, a frame each. Every change
waits for two frames that agree, and a bar that goes away counts as a crack
only past 85% filled - every crack measured went at 91-97%.

**Not seen: an overcharge.** No frame of the stretch had the charge over the
window; the two that read so were the floor and the cargo arc. "Overcharge,
back off" is said on two frames of the tip above the bar, and is unproven
until a real one is recorded.

Replayed through the server (`--Replay` with the 48 frames of that rock):
`/api/live` went charging 5.8, ... 1.4, in the window with "In the window",
filling to 96%, then "Rock cracked" and a count of one.

### The radar ping (1.1.12)

The MOLE stream never pings, so this was measured on RisboTheBlade's "4.7
RICCITE - How To Scan For It, Signatures, Number Of Rocks"
(<https://www.youtube.com/watch?v=WyCv6-DQYDE>, 2560x1440), 80 frames two
seconds apart from 02:40. Also someone else's, also kept out of the repo.

**Where the figure is.** After a ping the contacts show as "UNKNOWN" with a
range; the signature of whichever one the pilot points at is a boxed figure
with a pin icon just above the compass heading - at 1280, 500 on every frame
that had one, the screen's centre a third of the way down. It read 17,080,
12,810, 25,620, 60,000, 96,000, 10,155, 47,385, 3,570 and 3,385 across the
sweep. The video's own caption says three Riccite read 10,155, which is 3 x
3,385 - this install's Riccite figure - so a ping is a whole number of one
kind of rock, as the Radar page assumed and had not seen.

**Read by ONNX only.** Windows' engine read nothing in that box on any of the
80 frames; ONNX read it on every frame that had one, at about 40 ms for the
patch. The compass headings under it - 240, 260, 280 - are three digits
without a separator and are skipped.

**What it decodes to**, against this install's 36 radar rows: 17,080 four
Iron, 12,810 three Iron, 25,620 six Iron, 3,570 one Borase, 10,155 three
Riccite, 60,000 fifteen I-type asteroid or ground deposit. 96,000 and
160,000 are more than the twenty rocks the Radar page reads to; 47,385 is no
whole number of any one rock; 3,386 is 3,385 misread. None of those is said.

**When it is said.** On two reads that agree, then not again for half a
minute while the figure stays. Replayed through the server, the sweep's Iron
figures - one frame each - were not said, and the Riccite cluster the pilot
held on for eight seconds was: "Three Riccite", then "One Riccite".

### The hologram's colour (1.1.13)

Measured on the 480 demo frames of the 2026-11-05 recording (3440x1440, one a
second, 00:31:00 and 01:59:30 for 240 s each), cutting the same rectangle the
MFD shows: from the panel's left + 120 and top + 230, 420 by 190, scaled with
the frame's height.

**What the colours mean.** Tiled side by side, every target seen at speed
starts white and goes orange in patches, then red; every target at 0 m/s after
moving is solid red. It is not the hostile marking: a Vanduul Blade with the
Vanduul faction line is drawn white until it is hit, and the Paladin went
white (a_037 to a_042, 0%) to orange (a_044, 47%) to red (a_070, 95%) over
half a minute of the fight.

**The measure.** A pixel is red with r >= 120, b < 0.55r and g < 0.45r;
orange with the same r and b and g below 0.85r; white with every channel
>= 150 and within 40 of each other. The nebula behind the glass is bright
but tinted green-blue past that spread. Damage is (orange / 2 + red) over
the lit pixels, and fewer than 400 lit pixels at 1440 lines is not judged.

**Why only the red end is said.** Two things lift a sound ship off zero. A
cockpit lit orange (b_006 to b_010) put white Blades at 41 to 55%, and one
frame in three swings as the hologram turns or fire crosses it: one lock read
46%, 87% and 49% on consecutive frames. So the band is the median of the
last three reads, the voice says "Target critical" only past 80% on a lock
seen moving, and the page shows sound (under 30%), damaged or critical
rather than a figure.

**What it said.** Seven "Target critical" calls over the 480 frames: the
Paladin at a_051, the Scythe at b_077, Blades at b_125, b_169, b_183 and
b_194 - every one a hologram plainly red - and a Glaive at b_236, red too.
The one doubtful call is b_141's Blade, orange with red tracer across the
cut. A ship already stopped when it is locked is red and never called.

### NPC ships the log names (1.1.13)

The same session's Game.log named nine NPC hulls by class in lines that are
not about air traffic: a wreck's debris (`SCItem_Debris_916483015360_CRUS_Starfighter_Ion_PU_AI_CRIM_…`,
nine wrecks between 02:24 and 03:47 UTC), physics-grid notices
(`RSI_Scorpius_Antares_PU_AI_CRIM_…`) and hit-effect budgets
(`Max Impacts: 'VNCL_Glaive_PU_AI_VAN_…'`). All nine are hulls fought in the
recording; no player ship carries `_AI_`. They weigh 16 in the odds, against
8 for a hull merely streamed in.

Debris is not a kill count: the line is written only when an item has to be
detached from a wreck, so nine wrecks were logged in a session that destroyed
far more Blades than that. It is not used to say "destroyed".

Replayed against the log, time-aligned (a frames from 02:26:25 UTC, b from
03:54:55): the same callouts with and without the NPC list. The odds on the
page moved only at the first lock (RSI Scorpius 75% / Ares Ion 20% / Aurora
5% became Scorpius 75% / Ares Ion 25%), because the ATC list already held the
same classes and a Vanduul faction settles a Blade on its own.

### Missile, territory, objective health and the flight HUD (1.1.14)

None of these is in the log. The 2026-11-06 session has one line naming a
missile at all (`Controller_Missile_…` detached from a wreck's debris), no
seat or vehicle-control line in its 33,215 lines - `Vehicle Control Flow`,
which the parser still knows, appears nowhere in it - and no
territory line. So all four come from the screen, measured on the same 137
frames as the target panel (a_000-a_069, b_000-b_066, 1 fps, 3440×1440), read
whole by the Windows engine as the live loop reads them. `--hud <frames>
--lines <dumps>` in the CLI replays them.

- **INBOUND MISSILE** is red (about 144,80,64 - orange by the hologram's
  rule, so that rule is not reused), ~30 px tall, and drawn on the canopy: it
  sat at 1487,413 on b_024 and 1617,311 on b_051. It showed on b_023-024 and
  b_051-052, two seconds each time, with a flare icon and a 2 beside it whose
  meaning is not known. The band from 0.17h to 0.37h down, ±0.32h across the
  centre, read with ONNX at scale 1, took 77 ms a frame on average and read it
  on all 4 frames (`INBOUND MISILE`, `INBLNDISILE`, `INBOUND MISSILE 3 2`) and
  on none of the other 133. Global chat about missiles (b_042-046, "getting a
  missle lock warning") is outside the band. The band is read on every tick
  that does not read the whole frame - with a panel held, or with the
  territory banner seen in the last 90 s - and the whole frame's own lines
  count too. None of it while the game's telemetry carries the missile; see
  *What stands down for the stream*.
- **HOSTILE TERRITORY** sits at about 1600,120 and was read on 107 of the 137
  frames; gaps of a few frames are the engine, so it is said again only after
  90 s unseen.
- **Mission health**: the right-hand panel under the contract title.
  `Ship Health: 24%` (Defend Tranquility, a_000), `Power Relay Health 100%`
  on one line (a_036), `Ship Hull Integrity` with `100%` a row above the
  label's middle (b_014, Escort Gabe). Taken only with its %: a_002 read 24%
  as `248`. The relay went 100, 83, 66, 50, 16 across a_047-a_053, which two
  agreeing reads would never have called in time, so a figure is taken on
  its own when the bar was already below 90 and this is a step of 40 or less
  further down; otherwise the milder of two reads in a row.
- **Flight HUD**: two or more of H-FUEL, Q-FUEL, SCM, NAV, GUN(S), MSL, ESP,
  CPLD on one frame. 125 of the 137 cockpit frames; 5 of the 154 screenshots
  in this install, and all five are cockpit shots (a MOLE three times, a
  hauling ship twice).

The mission toasts are the log's own and need none of this:
`SHUDEvent_OnNotification` across the backups has 1,288 New Objective, 383
Objective Complete, 100 Objective Withdrawn, 7 Objective Failed, 515 Contract
Complete and 40 Contract Failed. Each is logged several times under one
notification number; a number and text seen in the last minute is the same
toast, and one more than 30 s old is the start-up read of the log.

### A ping read against the place (1.1.15)

Two community tools do what the ping readout does, and were looked at for
what they add: Miner Scanner Tool (miner-scanner.com, Python, a hand-filled
table, an ore colour each and a filter by system) and SC_Signature_Scanner
(github.com/Diftic, Python/EasyOCR on screenshots, a detection log, tier
colours, salvage panels at 2,000 each). Both need a capture box drawn by hand;
the readout here finds its box. What was taken: the place, wanted rocks, and
the log of pings.

The install's `HarvestableProviderPreset`s give 45 places with mineables
(`--ping-places` in the CLI prints them), each with a SpaceShip group naming
the ship rocks by deposit ("Riccite Ore", "Aluminium Ore", "Sileron Ore") and
FPS and GroundVehicle groups. Spelt alike with the radar rows' ores (Aluminium
→ aluminum, Sileron → stileron), every table ore has a radar row. Asteroid
fields are the places named for a belt, ring, halo, cluster, Lagrange point or
Pyro's Cool/Warm/DeepSpace fields; the rest are bodies.

Over every ping a place's own rocks can make (1 to 8 of each, 4,864 pings),
more than one reading fits 16% against every rock and 10% against the place,
and the true reading is never dropped. Fields fall to 0-4 of 104-160; bodies
barely move (22 → 18-20 of 64-128), because hand (3,000) and ground (4,000)
deposits are on every surface and their multiples meet.

The place is the log's body, then its place, then the quantum target, matched
by name exactly; nothing maps the log's Lagrange stations to the tables'
Lagrange A-G, so those are picked by hand. A ping the place cannot read is
read against every rock and shown with no place - with RisboTheBlade's Riccite
video's frames replayed and Lagrange A picked (no Riccite there), 10,155 still came
out three Riccite.

### The fight record (1.2.21)

Between 6 and 9 November 2026 the live reader on this install took 7,796
frames; 1,390 of them held the target panel and 193 the missile band
(`live\frames-*.csv`, the `kind` column). Every one of those went into the
voice and the Now card and was gone: the combat watch held the current lock
and the last dozen callouts, in memory. The log cannot be asked afterwards -
it names the hulls that streamed in, never the one locked (see **The target
panel**).

So a lock now leaves a `LockRecord` when it ends - replaced by another ship,
or unseen past the six-second grace, which is also how a lock ends when the
game closes mid-fight, since no frame comes to say so. It keeps the hull
printed (read twice alike), or the hull the signature gave 60% or better,
with its odds; the faction, stance, median cross-section, closest range, top
speed, the worst band the hologram reached, whether it stopped after moving,
and how many panels were read. A lock read once is dropped: one panel is as
often a misread figure that started a "new" lock as a ship.

Every combat and HUD callout but "online" is kept beside the locks, and the
two are grouped into fights by `CombatLog.Fights`: anchored on locks, missile
warnings and an objective's falling health, split by two quiet minutes. The
territory banner joins a fight only when it falls inside one, because hostile
territory is also where rocks are mined in peace. The Sessions debrief asks
for the session's span and lays each fight beside the log's kills, deaths,
payouts and completed contracts from a minute either side.

**Off until turned on, and narrower than what the panel shows.** The privacy
page said from 1.1 that the targeted ship "is held in memory for the combat
page and never written down", and pilots said yes to live reading on that
page. So the record is its own switch under live reading, and it never
writes a name that is not a hull in the signature book, nor a faction that
is not one of the game's: the panel labels a player's ship with the player,
and an org can sit on the faction line. A test holds both.

Not yet checked against a real fight: no lock has been written on this
install, because the switch did not exist during the 6-9 November sessions.
The grouping is tested on built entries, and the lock records on panels shaped
like the 2026-11-05 recording's.

### The rock record (1.2.23), and the join it does not make

The same four days held 119 frames of the fracture bar
(`live\frames-*.csv`, kind `Fracture`), and none of it outlived the
callouts. `MiningWatch` now hands back a `FractureRecord` as each window
closes: when it was taken up and last seen, the fullest the crack bar got,
whether it went away at 85% or more (a crack) or before (let go), the seconds
the charge sat in the window and the overcharges. Time in the window is a
floor: it is counted between frames that both had the bar, from the frame
"in" was agreed, and a gap over three seconds counts three. Kept whenever
live reading is on, in `rocks\`, because nothing read off the screen is in
it - only colours turned into times.

**A window that never charged is not a rock (1.2.55).** By 16 November 2026
every window this install had kept was a phantom: 31 of 32 never got past
1% filled, never entered the window and never went over, and the game logs
for those times have the pilot in a Hermes, a Pisces, a Super Hornet and an
Ironclad, or on foot (02:51 UTC on the 16th, in an Area18 elevator two
minutes after spawning) - never in a mining ship. The frame log shows the
pattern: `Fracture` frames read in 4-8 ms alternating with `Unknown/other`
ones, so a yellow box of the bar's size held still for three frames and was
followed until it went. Nothing was said, since "below" has no callout, but
each became a rock let go and the Sessions debrief counted them. What the
box was is still unseen; no screenshot of it exists. The 32nd is the Fleet
Manager's bar from 14 November, before 1.2.41, and still reads as a crack.
`RockLog.Worked` now asks for a crack, 5% of fill, time in the window or an overcharge: windows
without one are not recorded, and the ones already in `rocks\` are passed
over when read rather than rewritten. A real charge that never reached the
window goes too, and it did nothing to the rock either.

**An overcharge has to come through the window (1.2.59).** On 16 November
at 22:17 local the pilot was on foot in New Babbage, the logs naming no
ship, when 17 `Fracture` frames came in over a minute between `Unknown`
ones and the voice said "Overcharge, back off". The window it kept was 0%
filled, never in the window, with one overcharge - the only overcharge in
33 recorded windows, and the reason 1.2.55's rule had kept it as a rock.
A charge rises through the window to get over it and fills the bar as it
passes, so `MiningWatch` now counts and says "above" only after an "in" or
5% of fill, and `RockLog.Worked` no longer counts an overcharge on its own.
A laser that jumps the whole window between two frames, a second or two
apart, goes unsaid. No real overcharge has been seen by this reader yet,
so that cost is a guess and this one false alarm is not.

**Only in a mining hull, and only through the window (1.2.60).** On 16
November at 22:56 and 22:57 local, in a Pisces at Lorville, "Rock cracked"
was said twice: two windows 100% filled from their first frame and never a
second in the window. With those, 35 windows were kept, and the only three
that counted as worked - those two and the Fleet Manager's bar of the 14th
- had no time in the window; the bar fills only while the charge is in it.
So `MiningWatch` calls a crack only after an "in", and `RockLog.Worked`
asks for time in the window and nothing else.

The live loop also takes a bar up only while the logs put the pilot in a
hull with a mining head (`MiningHulls.CanMine`). The changeable ports in
`digest-ship-slots.json` name 11 such hulls of 323 but miss the ROC, whose
arm is not marked changeable, so the Garage's loadout is asked too. On this
install that gives yes for the Prospector, MOLE, Golem, ROC, ROC-DS, ATLS
GEO and Hyun, no for the Pisces, Golem OX, Hornet, Fortune and Ironclad,
and unknown for the Hermes and Arrastra, which are newer than the data and
are let through. On foot is no, at the cost of hand mining's callouts,
unless the game's telemetry says MINING.

**Catching the box (1.2.58).** A switch on the Log page, off by default,
pictures it: `StrayBarCatcher` cuts two PNGs from the frame a bar is taken
up on - a third of the screen each way around it with the bar outlined in
magenta, and the whole frame 640 wide - holds them in memory, and writes
them to `live\stray-bars\` only when `MiningWatch.TakeStrays()` hands the
window back as never worked. A rock's are dropped when its window ends, a
terminal's when `Disown()` lets it go. At most 20 windows. Cut from the
first frame because by the time a window closes the bar has gone, and a
whole frame kept on every take-up would be a screenshot of every rock.

A scan of the rock, when the reading log holds one, is joined at reading
time: the scan read nearest the window's start, from three minutes before it
to its close, each scan given to one window only.

**What the rock refined to is not shown, on purpose.** The plan was scan
beside yield. It does not hold: a refinery order names a station and its
minerals, never the rocks that went in, and a run of several rocks has
nothing to share the yield out by. On this install it is also moot for now -
of the 239 readings kept between 8 Sep and 10 Nov 2026, none is a rock scan
and none a refinery terminal - so the scan join is tested on built readings
and the debrief's note says the yield is not there and why.

### What stands down for the stream

With the game's telemetry on, three readers leave the screen alone and one
check is not made. Tested on built frames and a stepped loop; none of it has
run against the live game.

**The missile band.** While a frame under two seconds old has a ship and a
MISL light that is NOMINAL or lit, the band is not read: not on the seconds
between whole frames in a fight, when no frame is copied either, not beside a
target panel (77 ms each), and the whole frame's lines are not searched for
it. The stream's missile is noted on the page and in the fight record where
the screen's was. The first tick without such a frame reads the screen again,
and a missile the stream had within 5 s is not called a second time. The
territory banner and mission health have no twin in the stream and are read
as before. The power screen's pips, read on every copied frame, come every
two seconds rather than every one in a fight with nothing locked.

**The mining reads.** The search for the fracture bar (about 22 ms) used to
run on every full tick and only its result was thrown away. It now runs only
where a bar would be taken up, or while one is being followed. `MiningGate`
decides:

| Stream | Hull can mine, or unknown | Hull cannot, or on foot |
| --- | --- | --- |
| None fresh, or no mode, INACTIVE, an unknown number | read | not read |
| MINING | read | read |
| Any other mode, ship has not said MINING yet | read | not read |
| Any other mode, ship has said MINING since the app started | not read | not read |

The third row is there because MINING has never been seen in a real stream.
The one evening recorded sent COMBAT in 18,572 frames and QUANTUM_NAVIGATION
in 14,061, so COMBAT is what plain flying says and may be what mining says
too. Nor is it known what the mode says on foot.

The radar's ping figure is read in any ship without a stream. With one, the
modes TURRET, MISSILE, QUANTUM_NAVIGATION, REFUEL and SALVAGE stop it once the
ship has said SCANNING or MINING; FLIGHT and COMBAT never do, because the ping
has its own key (`v_invoke_ping`, in the radar map) and needs no scanning mode.

Each change of rule is a `gate` line in `live\frames-*.csv`, for instance
`read: the hull; the stream says COMBAT, not yet trusted in this ship`. After
a real mining evening those lines, beside the `Fracture` ones, say whether the
mode can be trusted alone.

**The balance.** While a fresh frame holds `actor.state.uec_balance`, no
balance is taken off the mobiGlas bar, a kiosk or a refinery, and the bar's
sheared second look (two to six patch reads) is not taken. A kiosk's rows and
prices, a refinery's lots and everything else on those screens are read as
before. The reading says `not read off the screen: the game's telemetry was
giving the balance`, and a mobiGlas app kept only for its balance is not kept.
A frame without the field - the main menu, most of a loading screen, a wallet
at exactly zero - leaves the reader on (`StreamCover`).

What it costs, from Nicolas's log on 2026-12-31: 112 of the 300 kept readings
hold a balance, 33 of them from after telemetry was first on. 27 of those were
taken inside a stretch the game was streaming, and all 27 are the game's
figure to the aUEC.

*The money check* asks what moved without a line in the log. While the stream
has the balance the Ledger's list answers it from every change of the game's
own figure (`WalletMoves`), so the screen's check says it was left to the game.
The first figure read after the stream stops is checked against the last one
the game gave, when that is newer than the last screen one. Against the screen
one it would report again, in one sum, everything the list had already shown.

**The map's check on the log.** While the game names a place, by the rule every
surface shows it by (`NowWhere`), the footer is not set against the log's guess,
which nobody is being shown. The place, the coordinates, the distance and the
contracts line are read, kept and checked as before. In the same log 18 map
readings hold that check: 2 agreed, 16 could not be made, none disagreed.

Both are about a picture just taken, 30 s at most. One read out of the archive
is about its own evening and is read and checked in full.

Their `gate` lines in the frame log are `Balance` and `Map check`.

### The frames nothing placed (1.2.24)

5,018 of the 7,796 live frames of 6-9 November 2026 were filed Unknown, and
the privacy page promises that a screen the app cannot read is not kept - so
there was nothing to choose the next reader from. Not keeping them is right;
what was missing was any description of them. The frame log's kind column now
says `Unknown/<shape>`, a shape being one of six of the app's own words
(`UnplacedFrames`): no-text, inventory, flight-hud, chat, few-words, other.
The Log page counts a week of them under **What the reader saw this week**.

The shapes were drawn from the 42 screenshots of this install the reading log
had filed Unknown, whose text it does keep, and sort them 17 / 4 / 4 / 3 / 14
(no-text, inventory, flight-hud, chat, other):

- **All 17 no-text shots are one black picture.** Every one is the same
  136,061 bytes - a screenshot the game saved before the scene drew. Not a
  reader fault, and now said as "no text on it at all" rather than "nothing
  this app knows how to read".
- **8 of the 14 others are screens a reader now exists for**, kept from before
  it did: four Freight Manager frames (12 Sep, 24-25 Oct) and four refinery
  terminal frames (3 Oct). Re-read one by one, three of the refinery frames
  are placed by the server's engine, and the 12 Sep Freight Manager frame by
  the Windows engine; the three 24-25 Oct transaction confirmations were not
  re-checked on the Windows engine. **Read unplaced screenshots again** on the
  Log page puts all of them through today's readers at once.
- Chat sits over every other screen and wraps onto untagged lines - five
  tagged lines of thirteen on a chat-only shot - so a third tagged is chat.

The live frames before 1.2.24 carry no shape, and the page says so rather
than guessing at them.

---

### The cargo transfer clock (1.2.145)

Buying at a kiosk with the hangar's automated loading on leaves the crates
"pending transfer", and the ship cannot be taken out until a clock runs down.
The log has the purchase and nothing else: on 15 Dec 2026 it wrote
`SendCommodityBuyRequest ... autoLoading[1] quantity[172800.000000 cSCU]`
(1,728 SCU of Agricultural Supplies, 54 crates of 32) at 22:11:42 local, and
then no line about the transfer at all - not its length and not its end. The
log was still being written at 22:26 and has nothing at 22:22:42, when the
clock below ran out. The 7 Dec log does have three "Transaction Complete:"
HUD notifications at 04:20:08-13, eight minutes after that night's two
auto-loaded purchases (04:11:34 and 04:12:27), among personal-inventory moves
of drink bottles; they line up with no clock and tonight's transfer had none,
so they are not read as the end of one.

Two screens show the clock, and both read cleanly with the ONNX engine:

- The kiosk's confirmation, once, over the kiosk: TRANSACTION COMPLETE /
  SUCCESS / ITEMS PENDING TRANSFER / `00:10:51` / ACCEPT, the clock two of the
  heading's line heights under it. Read at 22:11:50, eight seconds after the
  purchase. The frame still reads as a kiosk, so the clock rides on
  `KioskReading.PendingTransfer`.
- The Fleet Manager, whenever it is opened: the row's INFO is "Processing /
  Automated / Cargo / Transaction" over four lines, the first of them two and
  a half line heights above the ship's name, and STATUS reads `7m 18s`. Read at
  22:15:24. The reader used to take a row as the name and three lines below
  it, which dropped "Processing" and the STATUS column was never read; a line
  now belongs to the row whose name it is nearest.

The first build (1.2.145) read neither on this install's running copy. Its
live reading uses Windows' engine, which read the next confirmation (22:44:51,
a sale) as five lines - TRANSACTION COMPLETE, SUCCESS, "ITENS PENDING
TRANSFER", ACCEPT, 78% - with no clock and nothing of the kiosk behind, so the
frame was no kiosk and the clock was never looked for. It had read both earlier
confirmations the same way ("ITEns"). From 1.2.146 the clock is asked of every
frame, the heading is matched with its letters folded away, and when the
clock is missing the patch under the heading is read again at twice the size
by the panel reader (ONNX), which read the clock on all three whole frames.

Windows' engine did read the kiosk's own estimate on the live frame of
22:44:14, before the sale was confirmed: `EST.` / `UNLOADING TINE 00:` /
`10:55`. The log wrote the sale at 22:44:48; 22:44:48 + 10:55 is 22:55:43, and
the confirmation's 10:53 at 22:44:51 is 22:55:44. So the estimate is kept for
five minutes, and a trade the log writes in that time starts the clock from
the trade's own moment - a transfer timed even when no confirmation reads.

22:11:50 + 10:51 is 22:22:41 and 22:15:24 + 7:18 is 22:22:42, so the two screens
agree to a second, and the first purchase's 8 s delay says the kiosk clock
started at about 11:00 for 1,728 SCU. One measurement is not a rate, so the
app does not estimate a clock it has not seen: it keeps each frame's end time
in `cargo-transfers.json` (`CargoTransferBook`), and a later frame of the same
ship replaces it.

From 1.2.147 the voice says the clock as it crosses ten minutes, five minutes
and zero (`CargoTransferWatch`, the "cargo" row under Settings → Callouts):
"Ten minutes left on cargo autoload", "Five minutes left on cargo autoload",
"Cargo autoload complete". It says only marks it watched the clock cross. An
app started seven minutes into a load says five and done, not ten, and a mark
crossed more than a minute before the app looked (the PC asleep) is skipped.
A re-read that puts the clock back above a mark does not say that mark again.
The 10:51 load above would have said ten at 22:12:41, five at 22:17:41 and
complete at 22:22:41.



Checked before designing anything, because several of these have been through
exactly the problem this doc is about.

**Star Citizen Navigation** ([Valalol](https://github.com/Valalol/Star-Citizen-Navigation))
does not use OCR at all, and that is the most useful thing in this section. It
watches the clipboard: the in-game `/showlocation` command copies the player's
global coordinates there, and the tool reads them as text. Exact, free, no
pixels involved.

The lesson generalises past navigation. **Before reading a screen, find out
whether the game will simply say it.** For coordinates it will. For an item's
name and price there is no equivalent command as far as this doc knows, which
is what leaves OCR on the table — but that is a thing to confirm rather than
assume, and it is cheap to confirm.

**Datarunner for UEX** ([shebuka](https://shebuka.github.io/SC-Datarunner-UEX/))
is the closest prior art to the half of this feature that matters most. It
reads trading terminal screens with Tesseract and pulls out the terminal name,
the commodity, SCU, stock level, price and whether the terminal buys or sells,
then submits it to UEX. That is the same class of text this feature wants, off
the same screens, and it works well enough that UEX takes the data.

**ContractTracker V2** ([Nexus](https://www.nexusmods.com/starcitizen/mods/34))
uses Windows 10/11's built-in recognition with Tesseract as a fallback. That is
the arrangement this doc arrived at independently, which is mild evidence it is
the right one rather than merely the convenient one.

**SC Signature Scanner**
([seneca0815-rgb](https://github.com/seneca0815-rgb/SC_Signature_Scanner))
does not feed the raw frame to OCR. It finds the scanner's pills with OpenCV,
applies adaptive thresholding and morphological operations, and only then runs
Tesseract in single-line mode for digits. Preprocessing is not a nicety on this
kind of source.

**SC Toolbox** ([ScPlaceholder](https://github.com/ScPlaceholder/SC-Toolbox-Beta-V2))
went further still: its mining signal reader is a purpose-trained CNN rather
than an OCR engine. Somebody reached for that because general-purpose OCR was
not good enough on that particular HUD element — which is the honest ceiling of
this approach, and worth knowing before promising anything about the scanner
HUD specifically.

### What that changes here

1. **Ask the game first.** A command that puts text on the clipboard beats any
   amount of image processing. Worth ten minutes before step 1.
2. **The in-box engine with Tesseract behind it is a known-good arrangement**,
   not a guess.
3. **Terminal and panel text is proven readable.** Datarunner does it in
   production. The scanner HUD is the hard case, and is not what this feature
   is aimed at.
4. **Expect to preprocess.** Every one of these tools does something to the
   image before the engine sees it.

One difference worth stating: most of these capture the screen live. This one
reads a file the pilot saved, which is the more conservative variant of an
established practice rather than a new idea.

---

## Verified on this machine

**Windows has an OCR engine, offline and in the box.**

```
C:\Windows\System32\Windows.Media.Ocr.dll      876,544 bytes
C:\Windows\OCR\en-us\MsOcrRes.orp              (English model, installed)
```

`Windows.Media.Ocr` gives text plus a bounding box per word, needs no network,
and ships with the operating system — nothing to download, nothing to bundle,
and no outbound request, which matters because standalone mode makes none.

Reaching it needs a Windows target framework. `Quantumwake.Overlay` is already
`net10.0-windows`, so the precedent exists.

PowerShell 7 could not resolve the type. That is PowerShell dropping its WinRT
bridge, not the engine being absent — the DLL and the language model are both
on disk.

**The alternative, for the record.** Tesseract is more tunable on awkward fonts
and costs a native binary plus roughly 15 MB of training data to ship. Worth
reaching for only if the game's font defeats the in-box engine.

---

## Measured

Step 1 has been done. Nine screenshots from this install went through the
in-box engine; every number below came out of that run rather than out of an
expectation.

### Where the game puts them, and in what shape

```
E:\rsi\StarCitizen\LIVE\screenshots\ScreenShot-2026-09-07_21-09-02-4D4.jpg
```

Lowercase `screenshots`, beside the install. Named
`ScreenShot-<date>_<time>-<hex>.jpg`.

**JPEG, 3440x1440, 726-931 KB.** That is 0.15 to 0.19 bytes per pixel, which is
firm compression — and it turned out not to matter, which is the more useful
half of the finding.

### The engine

`Windows.Media.Ocr`, `en-US`, reached from a `net10.0-windows10.0.19041.0`
console project with **no package reference at all**. `MaxImageDimension` is
10000, so a 3440-wide frame goes in whole.

| Input | Time | Lines |
|---|---|---|
| Full frame, 3440x1440 | **170 ms** | 59 |
| One 400x250 panel crop | **45 ms** | 7 |

Fast enough that cropping is an accuracy decision, not a performance one.

### What it read

Text heights ran 11 to 42 pixels; the item names that matter sat at 12-16.

The names come back **exact**, which is the whole ballgame:

```
Missile Rack 4
MSD-423 Missile Rack
DRAKE CORSAIR
Only showing ships and equipment located in Nyx.
```

`MSD-423 Missile Rack` is precisely the string that joins to the catalogue, and
it is character-perfect.

The errors are real but confined, and they are all punctuation and glyph shape:

| Read as | Should be |
|---|---|
| `[IR31 chaos' Missile` | `[IR3] 'Chaos' Missile` |
| `tCS31 Arrester Missile` | `[CS3] Arrester Missile` |
| `MSO-423 Missile Rack` | `MSD-423 Missile Rack` |
| `Missile Slot I` | `Missile Slot 1` |
| `129.Missile (Missile)` | `129,Missile (Missile)` |

Closing brackets become `1`, opening brackets become `t`, `D` becomes `O`, `1`
becomes `I`. Every one of them is a shape the engine confuses under 13 pixels,
and none of them touches a whole word. The same line read correctly elsewhere in
the same frame — `[IR3] 'Chaos' Missile` came out perfectly one row down — which
says this is marginal rather than systematic.

**The matching layer has to be tolerant of exactly this class of error and no
more.** Not general fuzziness: a scorer loose enough to fix `MSO` to `MSD` is
loose enough to confuse `P4-AR` with `P8-AR`, and that is the failure mode this
app cannot afford.

### The tooltip, which is the case the feature is for

An eighth screenshot arrived afterwards and is the most useful of the set: a
**looting view** with an item hovered, so the game's own tooltip is open. That
is the moment the whole feature targets — standing over a body, deciding
whether the rifle is worth the slot.

The tooltip crop is 470x490. It read in **47 ms**, 19 lines:

```
Arlington Rifle
Volume: 13000 pscu
Manufacturer. Hedeby Gunworks
Item Type: Rifle
Class: Ballistic
Magazine Size: 20
Rate Of Fire: 320 rpm
Effective Range: SO m
Attachments: Optics (S2). Barrel (S2),
Underbarrel (S3)
```

Every field the panel would want to key on is there, and the name —
`Arlington Rifle` — is again character-perfect. The errors are the same
confined class as before plus two new members:

| Read as | Should be | What happened |
|---|---|---|
| `pscu` | `μSCU` | mu has no ASCII neighbour, so it guessed `p` |
| `Manufacturer.` | `Manufacturer:` | colon flattened to a full stop |
| `SO m` | `50 m` | zero/O, five/S, in one two-character token |
| `(S2).` | `(S2),` | comma flattened to a full stop |

`SO m` is the one that matters, because it is a **number** being misread rather
than punctuation, and a number is what a price or a rating would be. It is also
the shortest token in the block — two characters with no word around them to
constrain the guess. That is the argument for reading tooltips **by label**
(`Effective Range:` → take the rest of the line) rather than scraping loose
numbers off the frame: the label survives, and it says what the number means.

The lore paragraph below the stats came back partially eaten (`accura
marksmanship`, `equall it f r the nt as`) because it is set over the item's
render and the contrast collapses. That is fine — nothing needs the lore.

### The map footer gives the place away for free

A ninth screenshot is the **mobiGlas Maps** view, inside a hangar. Its footer
strip reads, at full resolution and in one line:

```
PYRO > DUDLEY & DAUGHTERS   0.00° -155.25° 68.33GM
```

OCR returns that as:

```
9 PYRO DUDLEY B DAUGHTERS > 0.000 -155.250 68.33GM
```

System name, location name, and all three figures — correct. `&` became `B`,
and the degree signs merged into the numbers as trailing zeroes. `68.33GM` came
through exactly.

This is a direct answer to a question left open in
[precise-poi.md](precise-poi.md): `/showlocation` gives coordinates with no
name, and the app has to guess the place from the nearest catalogue body. **The
map footer gives the name and the position together**, which is the pairing that
turns one reading into a labelled point of interest.

Two cautions before anything is built on it. The trailing-zero problem means
`-155.250` has to be parsed as `-155.25°` — which is safe only because the
degree symbol is the *only* thing that can sit there. And upscaling made this
line **worse**, not better: at 3x the engine dropped `DUDLEY` entirely. Native
resolution is the right input, here and everywhere else measured so far.

### The one thing it will not read

**The wallet balance.** `1,971,263` sits at the bottom of the mobiGlas in an
italic display face, and the engine returns nothing for it — only the handle
`NEKRON` beside it.

That is not a size problem. Cropped tight, upscaled three times with Lanczos,
and contrast-stretched to greyscale, it still comes back with `NEKRON` alone:

```
wallet.png       ->  NEKRON
wallet_3x.png    ->  NEKRON
wallet_3x_bw.png ->  NEKRON
```

The regular UI face reads perfectly at 12 pixels; the italic face does not read
at 42. **It is the typeface, not the resolution.**

Confirmed a second time on the Maps screenshot, which is a different screen on a
different day with a different balance — same result: `NEKRON` reads at 1x and
at 3x, the number reads at neither.

This is the honest ceiling of the in-box engine, and it is worth knowing which
side of the line each ambition falls on:

- **Item names, part numbers, ship names, the system name** — the regular face.
  Read them today.
- **The wallet balance** — the display face. Needs Tesseract with a trained
  model, or something purpose-built. SC Toolbox reached for a CNN for their HUD
  for what is very likely this same reason.

Which is a shame, because the balance is a genuinely new signal: `Game.log`
records what was spent and earned and **never the total**, so the Ledger has a
running sum it has never once been able to check against the truth.

> **Overturned on 13 Sep 2026.** The face reads. What the engine drops is the
> slant, and only sometimes: see *The face reads after all, once stood up*
> under step 3. Kept here as written because the measurements above were real
> and the conclusion drawn from them was the wrong one.

### Step 2: what the catalogue makes of it

Built and measured on the same eight screenshots. The matcher is
`src/Quantumwake.Data/ScreenInsight.cs`; the harness is
`dotnet run --project src\Quantumwake.Cli -- --screen <lines.txt>`, which takes
the engine's output as plain text so a bad match can be reproduced by editing a
file. Reading a frame needs Windows; naming what was read does not, and keeping
them apart is what lets the matching be tested at all.

**The looting-view tooltip resolves to one item, certain**, against the 26,028
items this install holds:

```
Arlington Rifle  [Exact]
    class    hdgw_rifle_ballistic_01
    agrees   manufacturer, volume, item type, class
    against  (nothing)
```

Four independent agreements, and the volume is the good one: the tooltip prints
13000 μSCU and the catalogue holds 13000 micro-SCU, in the same unit, from a
completely different source. That is the same kind of check that caught the
centi-SCU error in commodity buying.

**`MSO-423` finds `MSD-423`**, which was the whole point of folding anything.
The measured confusions are undone and the comparison stays an equality - no
edit distance, because a scorer loose enough to repair `MSO` is loose enough to
read `P4-AR` as `P8-AR`, and there is a test holding that line.

#### Three things the catalogue does not say the way the screen says it

**The tooltip's words for what a thing is are not the catalogue's.** The
Arlington's tooltip says `Item Type: Rifle` and `Class: Ballistic`. The
catalogue's own `Type` and `SubType` for the same weapon are `WeaponPersonal`
and **`Medium`** - a size class, not an ammunition class. Comparing them
directly reported a contradiction on a candidate that was correct.

Those words do appear, in the *class name*: `hdgw_rifle_ballistic_01` carries
both "rifle" and "ballistic". So they are looked for there, and they can only
ever vouch for a candidate, never convict one - a class name is an id and owes
no particular words to anybody. Manufacturer and volume are the two fields that
can convict, because those the catalogue holds in the same words and the same
unit.

**The loadout screen does not print catalogue names.** It shows
`[IR3] 'Chaos' Missile`; the catalogue calls the same missile
`'Chaos' III Missile`. That is not a misreading - the screen decorates the name
with a tag the catalogue spells out in the class name instead
(`MISL_S03_IR_VNCL_Chaos` is infrared, size 3). No amount of glyph folding
bridges it, and it is why the missiles on those frames match nothing while the
racks beside them match exactly.

**"Available" is an item.** The catalogue holds entries named `Available` -
empty rack slots - so the loadout screen's own `Available:` heading matched
three of them exactly. A line ending in a colon introduces something rather
than naming it, and no longer counts.

#### A frame is usually not a tooltip

Six of the eight screenshots are loadout screens: thirty names, no labels to
anchor on, no stats to corroborate with, and no single thing the frame is
about. So there are two questions, not one. A tooltip is read and matched with
its fields; a frame is swept line by line, and a sweep refuses partial matches
outright, because with no manufacturer and no volume to check a guess against
half a name is not evidence.

| Frame | Result |
|---|---|
| Looting view, item hovered | one item, **certain** |
| Loadout × 5 | 14 lines named exactly, 21 ambiguous |
| Loadout, component tooltip | 2 named |
| mobiGlas map | nothing named, correctly |

The ambiguous ones are almost all honest ties: `DRAKE CORSAIR` matches twelve
catalogue entries all named "Drake Corsair" - `DRAK_Corsair`,
`DRAK_Corsair_Exec_Military`, and ten more. Reporting twelve is the right
answer. Picking one would be a coin toss with a confident face on.

#### Reading by position, not by order

**OCR line order is not layout order**, and the first version of this step
assumed it was. Taking the name to be the line directly above the first
labelled one worked on the looting tooltip and failed on the component
tooltip, where the engine returned `MAPS` - the toolbar item at the bottom of
the screen - immediately before `Manufacturer: Drake Interplanetary`. The app
confidently reported the toolbar as the item.

The engine gives a bounding box per line, so the question is geometric. The
thresholds come from the frames rather than from taste:

| | Name | First stat | Apart |
|---|---|---|---|
| Looting tooltip | x 1243, y 379 | x 1243, y 399 | **0 across, 20 up** |
| The misfire | `MAPS` x 1800, y 1329 | x 2097, y 995 | 297 across, *below* |

So the name is the nearest unlabelled line **above** the topmost label, within
**two line heights across** and **three line heights up**. Distances are
measured in line heights rather than pixels, so the rules hold at whatever
resolution the game is played at - the real gap is one line and the real
misfire was eighteen line heights away and on the wrong side.

The same geometry fixed something that had not been noticed: **stats are now
taken only from the anchor's own column**. A frame can hold two tooltips, the
item hovered and the one already equipped shown beside it, and the old rule
would have mixed their stats into one reading that described neither.

Re-run across all eight frames, the misfire is gone: the looting tooltip still
resolves certain, and the component frame now reports no name - which is the
truth, because the component's name is not in the reading at all.

#### Two halves of an answer that have not been introduced

That component frame is worth dwelling on. The tooltip gives:

```
Manufacturer: Drake Interplanetary
Type: Flight Blade
```

and no name. Meanwhile the sweep of the same frame finds, elsewhere on it:

```
"Drake Corsair Standard Flight Blade"  [exact]
    Drake Corsair Standard Flight Blade  (Controller_Flight_DRAK_Corsair)
```

The two agree completely and nothing joins them. A manufacturer and a type
with no name still narrow 26,028 items to a handful, and here they narrow it
to exactly the thing the sweep already found. **Matching on fields alone, and
crossing that against what the rest of the frame names, is the obvious next
move** - and it is only obvious because a real screenshot was measured rather
than imagined.

### What this settles

The feature is viable, with the in-box engine, on unmodified JPEGs, at full
resolution, in under a fifth of a second — for the text it was actually aimed
at. No Tesseract, no preprocessing, nothing to ship.

The scanner HUD and the display-face numbers are a different project, and this
document should not pretend otherwise.

## The fleet, where the logs say nothing at all

The idea this arrived at: a screenshot is not a second-rate source of the
things the logs already carry. For one thing it is the **only** source, and
that thing is what you have fitted to your ships.

### The measurement that settles it

Across the 179 log backups in this install:

| Searched for | Times found |
|---|---|
| `hardpoint` | **0** |
| Any `Port[...]` naming a ship component | **0** |

Every `Port[...]` the game writes is a person: `Armor_Helmet`,
`magazine_attach`, `weapon_attach_hand_right`, `inventory_pocket_2`. The logs
record what the pilot is wearing in exhaustive detail and record **nothing
whatsoever** about what is bolted to their ship.

What the Fleet page shows today is `ShipSlot.Fitted`, and its own summary says
what that is: *"The part in it as the ship comes"* - the factory loadout out of
the game files. It is the same for every player who owns that ship. If you have
swapped every component on your Corsair, the app has never known.

**So this is not a better source of truth. It is the first one.**

### What a loadout frame gives, measured

From `ScreenShot-2026-09-07_21-09-02-4D4.jpg`, the engine's own boxes:

```
[ 727  334 h16]  Missile Rack 4          <- the slot
[ 728  356 h14]  MSD-423 Missile Rack    <- what is in it
[ 746  421 h15]  Missile Slot 2          <- a slot with nothing under it
[ 750  507 h15]  Missile Slot 1
[ 739  591 h15]  Missile Rack 1
[ 740  613 h12]  MSO-423 Missile Rack
```

Three things fall out of that.

**The pairing rule is the one already built, upside down.** A fitted part is
the line directly *below* its slot label, in the same column: 22 pixels down
and 1 pixel across, against a 16-pixel line. That is the same geometry as a
tooltip's name sitting directly above its stats, and the same constants apply -
though the column tolerance has to be looser here, because the tree indents and
the left edges wander across 46 pixels between depths.

**An empty slot is visible as an absence.** `Missile Slot 2` at y=421 has
nothing beneath it until the next slot label at y=507 - an 86-pixel gap where a
filled slot has 22. A frame therefore says *this port is empty*, which is a
claim, not a silence.

**The frame says how complete it is.** The game prints its own caveat at the
top, and the engine reads it:

```
Only showing ships and equipment located in Nyx.
```

So a loadout frame is a statement about the ships at one place, not about a
fleet. Anything built on this has to carry that sentence through to the page
rather than quietly presenting a partial fleet as a whole one.

### What a fitting would have to be

Not a value on a ship, but a record with a provenance and a date:

| Part | Where it comes from | How certain |
|---|---|---|
| The ship | the frame, matched to the fleet | a name, exactly read |
| The port | the frame's slot label | as the game labels it, not the game's id |
| The part | the frame, matched to the catalogue | exact or corroborated only |
| When | the screenshot's own timestamp | exact |
| Where the fleet was | the frame's own caveat line | the game's words |

Two honesty constraints follow, and they are the whole difference between this
being useful and being a liability.

**A screenshot is a moment, never a state.** It says what was fitted when the
shot was taken. A page that shows it as *the* loadout is lying by a week. The
wording has to be "as you last photographed it, on 7 September", the same way
kit sightings are already worded.

**The slot labels are not the game's port ids.** The screen says `Missile Rack
4`; the data says `hardpoint_missilerack_4` or something else entirely. Joining
them is a separate problem and probably a partial one, so a fitting should
stand on its own terms - the pilot's words - and join to `ShipSlot` only where
the join is certain. Half a join is worse than none: it would put a real part
in the wrong port.

### Choosing the source

The idea of *selecting* a source of truth is right, but it is narrower than it
sounds, because there is only one source for most of this. Where both exist the
rule can be plain:

- **A port the factory fills and a screenshot confirms** - agreement, say so.
- **A port the factory fills and a screenshot contradicts** - the screenshot
  wins, and the page says the ship is not stock.
- **A port only the factory knows** - shown as the factory part, labelled as
  such, because that is a guess about this pilot's ship.
- **A port only a screenshot knows** - shown, dated.

That is a preference over provenance, not a switch to be flipped, and it can
be stated in one sentence on the page instead of being a setting.

### What the next screenshots need to show

Not more of the same. The frames measured so far are all missile racks on one
ship, which is the easy case - a repeated part in a repeated slot. Worth
having:

1. **A ship with mixed components** - shields, coolers, a power plant, a quantum
   drive - so the slot labels of different kinds can be read rather than one
   kind generalised from.
2. **A ship that is visibly not stock**, so the disagreement case is real
   rather than imagined.
3. **The same ship twice, some time apart**, which is the only way to see what
   a stale fitting looks like.
4. **A frame with the fleet list visible**, to find out whether ship names read
   as reliably as component names do.

---

## How the pieces would fit

The striking thing is how little of this is new.

1. **Load the file.** Trivial.
2. **OCR to text and word boxes.** The only genuinely new code.
3. **Match the text against catalogues the app already holds** —
   `LogLibrary.Items()` for install and community items with display names,
   `Community.Ships`, the commodity tables, and `UexData` for prices.
4. **Draw a panel.** The entity drawer already describes an item, a ship, a
   place and a commodity; this would open the same one.

Step 3 is solved. Step 4 exists. The feature is mostly plumbing between things
that are already here, which is why it is a small feature rather than a project.

### Shape

```
ScreenReading
  Source        the file, and when it was taken
  Lines         every line OCR read, with its box and confidence
  Candidates    what each line might be, best first

ScreenCandidate
  Kind          "part" | "ship" | "commodity" | "place"
  Id            the class the drawer resolves
  Name          what the catalogue calls it
  Read          the text OCR actually saw, kept verbatim
  Score         how close the two are
```

`Read` is not a debugging aid. It is the thing that makes a wrong answer
visible, and it belongs on screen.

### Where the code lives

OCR needs a Windows TFM; the server does not have one. Three options, in the
order I would consider them:

1. **A small Windows-targeted project behind an interface** — `IScreenReader`
   in Data, implemented in a new `Quantumwake.Ocr` targeting
   `net10.0-windows10.0.19041.0`, referenced by the server. Keeps the rest of
   the app free of a Windows target and makes the engine swappable if Tesseract
   ever wins.
2. **Bump the server's TFM.** Fewer moving parts, and the app is Windows-only in
   practice — WPF overlay, WebView2. But it drags every consumer of the server
   project along with it.
3. **Do the OCR in the overlay process** and post the text to the server. Worst
   of the three: the feature would only work while the overlay is running, and
   the dashboard is where somebody would actually sit and read this.

Option 1 unless the interface turns out to be one method with no second
implementation in sight, at which point option 2 is honest.

---

## What the panel must not claim

**OCR is a guess, and the panel shows its working.** If it reads `P4-AR Rlfle`
and matches `P4-AR Rifle`, both appear with the score between them. Silently
correcting is how somebody gets a confident answer about the wrong gun.

**A low score is a question, not an answer.** Below whatever threshold we
settle on, the panel offers candidates rather than naming one — the same
three-valued honesty the kit preparation uses, for the same reason.

**Rarity is not a thing the game states.** There is size, there is grade, and
there is whether anything in the dataset sells it — the text overlay already
marks gear nothing stocks. That last one is the honest analogue and a genuinely
useful answer. Inventing a rarity tier would be the app making something up.

**Prices are UEX's and carry their age.** The existing rule stands: a stale
price shown without its age is the one number on a card that can lose real
money.

**Nothing is written to the game folder, and nothing leaves the machine.** The
image is read and forgotten unless the pilot asks to keep the reading.

---

## Step 3: the folder, the sorter and the checks

Built and measured on the same eight frames, plus the app's own session data.
The sorter is `src/Quantumwake.Data/ScreenFrame.cs`, the checks are
`ScreenChecks.cs`, the beliefs they check against come from
`LibraryBeliefs.cs`, and the harness is still the CLI:
`dotnet run --project src\Quantumwake.Cli -- --screen <boxes.txt>`
now prints which screen a frame is and what that screen carries before it
asks the tooltip question. It took a `--handle` until the wallet stopped
needing one; see **The wallet is found by the bar, not by the name** below.

### The idea, in one sentence

A screenshot is dated by its own filename, so everything it says can be set
beside what the logs had led the app to believe **at that second** — and the
disagreement is the useful output. The logs never carry a balance, never say
where the pilot stood, and say nothing about what is bolted to a ship. A
screenshot does all three.

### Sorting a frame

Decided from anchor text the game prints, after the whole frame is read, and
never from where the pilot said they were:

| Anchor | Screen | Frames |
|---|---|---|
| `Vehicle Loadout Manager` | Loadout | 6 of 8 |
| A footer matching `place > 0.00° -155.25° 68.33GM` | Map | 1 |
| A tooltip with labelled fields | Tooltip | 1 |
| Six or more of the app bar's eleven words on one row | mobiGlas, unread | 0 |
| Nothing above | Unknown | 0 |

**The first version recognised no loadout frame at all.** The fold that undoes
the measured confusions turns D into O and L into I, so a literal written in
capitals never equals its own folded reading: `Fold("VEHICLE LOADOUT MANAGER")`
is `VEHICIE IOAOOUT MANAGER`. Every anchor is now folded on both sides. Worth
writing down because it will happen again to whoever adds the next anchor.

The app bar — `HOME HEALTH COMMS CONTRACTS MAPS JOURNAL ASSETS REP WALLET
LANDING VEHICLES` — read in full on every one of the seven mobiGlas frames,
and its words sit within a line height of each other. That is what separates
a mobiGlas screen from the same words scattered through a contract's text,
and it is the family a screen with no reader yet is filed under.

### The loadout, read

The tree of ports is anchored on the tab row (`Liveries` at x=730) and taken
to be everything under it within ten line heights of that edge; the detail
panel starts thirty heights away. A port label and its part are paired by
the same geometry as a tooltip's name and stats, upside down: the part is the
line within two label heights below (measured 20–22 px under labels of
14–19 px). A label with nothing that close beneath it has **nothing read
under it** — which is either an empty port or a turret whose greyed heading
the engine skipped and whose weapons are listed under it, and the frame does
not say which, so neither does the reading.

The screen decorates names, and the decoration is evidence:

| Printed | Catalogue | What the decoration says |
|---|---|---|
| `Civ/2/C Frost-Star EX` | `Frost-Star EX` | size 2, grade C = 3 |
| `Ind/3/A Parapet` | `Parapet` | size 3, grade A = 1 |
| `[IR3] 'Chaos' Missile` | `'Chaos' III Missile` | size 3, the numeral spelt as a tag |

Size and grade are checked against the catalogue the way a tooltip's volume
is — same fact, other source — and they are what tell the **Torrent quantum
drive from the Torrent point-defence gun** when the name alone cannot: both
are size 2, only the drive is grade 3.

Across the six loadout frames, 39 of 47 ports read with a part the catalogue
names, 4 had nothing readable under them, and 4 read as text that matched
nothing (`vanpuck se Gimbal Mount`, kept verbatim). Two readings were
deliberately withheld:

- **`MBA Cannon` was the M6A**, plainly, on the frame. With 6 read as B — a
  confusion measured here for the first time, and now in the list — the
  reading fits the M8A exactly as well, and the first version named the M8A
  with a confident face. It now names neither and shows both. Confidently
  naming the wrong gun is the one failure this feature is built not to have,
  and it took a real frame to have it.
- **`DUKE CORSAIR`** on one frame: the maker's word went wrong and the model's
  did not. The ship is offered as *looks like Drake Corsair* and nothing is
  built on it — no factory comparison, no fleet entry — because a
  resemblance is not a reading.

### The factory comparison

`Community.Slots` holds the parts a ship ships with, keyed by class; the
dataset's ship table joins the display name the screen prints to that class.
Matching is by part name and never by port, because the screen's port labels
are not the data's port ids and half a join would put a real part in the
wrong hole.

Run against the real data, the Corsair on these frames is **not stock**:

```
not stock: Genoa in Power Plant 1, Genoa in Power Plant 2, Parapet in Shield Generator 1
not stock: 'Chaos' III Missile in Missile Slot 2, ...
not stock: M5A Cannon in Slot, ...
not stock: Scorpion GT-215 Gatling in I-sot, ...
```

against a factory fit of DayBreak, 5CA 'Akura', Arrester III and M6A/M7A.
That is the first time the app has known anything about this ship that was
not true of every other Corsair in the game.

### The map, checked

The footer resolves through the existing terminal matcher: `DUDLEY & DAUGHTERS`
→ `RR_P6_L4`, Pyro. Two fixes on the way: a lone `B`, `6` or `8` between two
words is the ampersand (`DUDLEY B DAUGHTERS` once, `DUDLEY 6 DAUGHTERS` the next
time), and the degree signs the engine turns into trailing zeroes are dropped
on the strength of the game printing exactly two decimals.

The real frame was taken on 7 September at 21:30, and **no session covers that
moment** — `Game.log` was last written on the 5th — so the honest verdict is
*unchecked*, and that is what it says. Re-dated into the last real session
(Orison, 28 August) it reads:

```
differs   Where you were: "PYRO > DUDLEY & DAUGHTERS"  vs  "Stanton > Orison"
agrees    Contracts: "no accepted contracts"  vs  "none open"
```

`NO ACCEPTED CONTRACTS` is printed on the map screen, and it is a count the
logs can be checked against: contracts accepted before the moment and not
ended by it.

### The wallet, still

Every mobiGlas frame carries the balance beside the handle, the handle reads
on every one, and the figure reads on none — the same finding as step 1, now
said in the reading's own words rather than as an empty field. The check is
built for the day it does read: the first figure is a **baseline**, because
the logs carry no balance to compare it with, and every figure after that is
checked against the last one plus the ledger's movement in between. The
difference is money that moved without a line in the log, which is the number
the Ledger has never been able to show.

That day came from a different screen. The mobiGlas bar still reads on none;
the commodity kiosk on this install printed the balance in full on 10 Sep
2026, and that figure is the baseline - see *The kiosk on this install*,
below. "Still" in the heading is now about the bar, not about the number.

### The folder watch

A listing every two seconds, not a file-system watcher: the folder does not
exist until the first screenshot, and eight files cost nothing to list. A
file counts once its last write is two seconds in the past — the game writes
a JPEG over some tens of milliseconds, and reading on creation reads half a
file. **Everything in the folder the app has not read is read, newest first**
— the archive included, five files a tick so a fresh screenshot never waits
behind a hundred old ones, and only the newest three hundred files (the
store's bound) are ever considered, because a reading of anything older
would be dropped the moment it was made and the file would be back next
tick. The setting names the folder it follows and says how many are still
to come.

That is the reverse of how it shipped. From 0.10.1 to 0.13.30 nothing already
in the folder when the watch was switched on was read — "the pilot enabled
reading their screenshots, not their archive" — and on this install the only
photographs of the Hermes' loadout, eight Vehicle Loadout Manager frames and
the Fleet Manager's loadout estimate from 8 September 21:48-21:53, were taken
the evening the watch shipped and sat unread for a week while the Garage
said nothing. 0.13.29 added a **Read N older screenshots** button; 0.13.31
made the watch read the archive itself and kept the button for the pilot
with the watch off. The choice is the switch, and the way out is the same
switch, or invalidating a reading on the Log tab so nothing is believed from
it — not a second choice per screenshot. 34 unread on this install read in
about five seconds: 14 loadouts, 5 unknown, the rest kiosks, maps, contracts
and the Fleet Manager. A file the engine refuses is kept as a refusal once
it is a minute old — younger, it may still be being written — or it would
head the list for ever.

Readings are kept, newest first, three hundred at most, dated by the
screenshot and never by the read. A frame with no reader keeps every line the
engine returned, because that text is what the next reader gets written from
— every reader here was written from a dump of exactly that kind.

### The second night: 22 more frames

Taken on 8 September, and every reader below was written from their dumps
the same way the first ones were. What each frame is, and what it yielded:

| Screen | Frames | Yielded |
|---|---|---|
| mobiGlas Contracts, Accepted tab | 1 | the tab's own count, all 5 cards, the selected contract with its reward, issuer and 4 objectives |
| mobiGlas Rep | 2 | the organisation and its standing; 6 organisations listed; the rank, which does not read |
| mobiGlas Maps, with contracts | 1 | the footer in five pieces, reassembled: `PYRO > TERMINUS > RUIN STATION` |
| Fleet Manager terminal | 2 | 5 ships with where each is stored, its state, role and cargo; 2 of 5 names read |
| Loadout Estimate popup | 1 | all 11 rows of the Hermes' manifest, with quantities |
| Vehicle Loadout Manager, Hermes | 7 | 21 ports across the tabs, two of them printed `Empty` |
| Looting view | 4 | the Arlington again, and an attachment tooltip half covered by the cursor |
| mobiGlas Home, Assets, Wallet | 3 | nothing readable, and filed as such |

**The wallet read.** On three of the 22 frames the balance came back -
`2,108.600` on the Rep app, the same on the Contracts app and the Assets
map - and on the other nineteen it did not, from the same bar in the same
face. So the earlier finding was too strong: the face is marginal rather
than unreadable, and the check built for the day it reads had that day the
first night it was tried. Two readings a minute apart reconciled against a
ledger that had not moved.

### The wallet is found by the bar, not by the name

**And at least one of those nineteen failures was not the face at all.** On
12 Sep 2026 a mobiGlas Maps frame reported that the balance was "printed in a
face this engine does not read - the handle beside it read fine". The engine
had in fact returned it, exactly: line 15 of that frame is `Ä 3,265,516`,
which the wallet's own figure pattern parses to 3265516 without complaint.

The reader was looking in the wrong place. It found the balance by taking the
first line that folded to the pilot's handle and reading the figure printed
above it — and the map draws the pilot's own marker as their name, over the
word `YOU`, in the opposite corner from the bar. `Fold` keeps only letters and
digits, so the marker's `NE-KRON` and the bar's `NEKRON` are one string by the
time they are compared. It anchored on the marker, found nothing above it, and
blamed the font.

The same anchor failed a second way for anyone whose handle does not survive
the engine. One wrong character was enough to lose a balance that had read
perfectly, and this engine misreads freely: the warehouse frame photographed
the same afternoon gave `SELECTED: O` for `SELECTED: 0` and `NVENTORY` for
`INVENTORY`. A handle carrying digits or punctuation is exactly the fragile
case, and `NEKRON` — six capitals, no digits — is the easy one that hid it.

**So the name is not consulted at all any more.** The figure is looked for to
the left of the bar's first app and within a few line heights of the bar's own
row, which is where the game prints it. The bar is eleven words and needs six
of them to be recognised, making it the sturdiest landmark a frame has; the
handle was only ever a position marker, and it was the least reliable text on
that row to use as one. Two failure modes went with it — "your handle is not
on this frame" and "the app does not know your handle yet" are no longer
things the wallet can say — and so did the CLI's `--handle`.

This does not make the face read. It stops a balance that **did** read from
being thrown away, which is a different and smaller claim: one frame is proven,
and how many of the other eighteen were this rather than the face is not known.

**The Contracts app is the richest screen so far.** The tab prints
`ACCEPTED (5/10)`, which is an exact count; each card prints a title, a
rounded reward and an issuer, and the reputation bracket under every hauling
contract closes a title reliably enough to pair on. The bars in a title -
`Junior | Stellar Small Haul | to Stanton Gateway` - read as `I` or `1`
in capitals, and a lone I is never a word in a title, so titles are compared
with those dropped. The check compares the count and the names both, because
a count that agrees can hide one contract the logs missed and one they never
saw end.

**The Fleet Manager says where every ship is**, which nothing in the logs
does, and says it in a CRT face the engine reads badly: `Drake Corsair` and
`Drake Clipper` clean, `Anvil CÉX "PiSCésÉxpéd!tiori` for the Pisces and
`,MJSCUStårtaFér` for the Starfarer. The fields are found under their column
headings and beside their name, so a row whose name did not read still says
where it is stored. A ship listed that the logs never saw flown is filed as
new, not as a contradiction: the logs know a ship only once it has flown.

**The Loadout Estimate is the same fact in a better shape.** A table of parts
with quantities and types, no ports, and it cuts names to fit its column:
`VariPuck S4 Gimbal`, `Civ/2/A 7MA`. A prefix is a weak claim, so it counts
only when it is long or when the size and grade beside it vouch, and it is
still subject to the tie rule. It reads as a loadout so the fleet page and
the factory comparison need no second path.

**The Rep app's rank does not read, and the reading says so.** Eight
identical cards with one highlighted; the engine returns eight labels and no
highlight. The organisation and its standing read because they are set
large. *Superseded in 0.18.22: the rank is drawn, and the drawing reads - see
"The Rep app's bars" below.*

**Two corrections to earlier rules.** The game prints `Empty` in a port with
nothing in it - the Hermes' flair ports - and that is a claim the reading now
carries rather than a part it fails to match. And the map footer is not
always one line: the second night's engine returned it as five, `p YRO`
included, so the row the figures sit on is gathered left to right before it
is read.

**The Hermes checks clean where it should.** Its missile racks agree with the
factory fit; its systems tab differs on every port - Lotus power plants,
Hemera drive, 7MA shields - which is what an upgraded ship looks like.

### The face reads after all, once stood up

Step 1 called the balance "the one thing it will not read" and blamed the
typeface. On 13 Sep 2026 a Maps frame came back with the wallet unread and
the note saying so, and this time the frame was checked rather than the note
believed. Four frames were measured, all 3440x1440, all with the bar read in
full:

| Frame | Whole-frame read | Balance |
|---|---|---|
| 12 Sep 00:47, Contracts | read | 2,780,332 |
| 12 Sep 22:32:26, Maps | **dropped** | 3,265,516 |
| 12 Sep 22:32:27, Maps | read | 3,265,516 |
| 13 Sep 01:43, Maps | **dropped** | 3,958,160 |

Two of four read. The two Maps frames are one second apart in the same scene,
their wallet panels indistinguishable side by side at 4x, and the engine read
one and not the other. So the face is not unreadable; the engine's line
detector is on a knife edge with it, and a whole-frame read falls on either
side by pixel noise. The handle beneath, set upright, read on all four.

**What moves it is the slant.** The wallet panel was cropped off the bar - 30
bar-heights to the left of the first app, four above the row to two below -
and fed back to the same engine under treatments:

- *Cropped and scaled, nothing else:* recovered one of the two misses.
- *Binarised black-on-white at x3:* recovered both, and was rejected. On the
  13 Sep frame a tighter binarised crop read `4958.160`. A treatment that can
  invent a digit has no place under a cash balance.
- *Sheared upright by 0.15-0.25, about nine to fourteen degrees, at x1.5-x2,
  no thresholding:* read all four frames. Across 112 such reads not one digit
  was wrong; the line either came back right or not at all.

Two more things about this engine, both found while trying to draw a fixture
for it, both worth knowing before the next reading is built:

- **It returns nothing for a line of digits standing alone.** Crops of the
  real panel that held only the figure, at three sizes and three treatments,
  gave nothing; the same crops with `NEKRON` beneath gave the figure. The
  panel always has the handle, so the second look is safe, but a lone number
  elsewhere on a screen - a kiosk total with no word near it - may not be.
- **It has a ceiling as well as a floor.** A drawn line of digits read at 36
  and 45 px tall and returned nothing at 54 and above, while the word beneath
  went on reading. The balance is 25 px on this frame, which is why x2 is the
  most the rungs go to and x3 lost one of the four frames.

**So the wallet now takes a second look**, and only when the bar read and the
figure did not: the panel is cropped, sheared and read again under a short
ladder of treatments, and a figure is believed when two rungs agree on its
digits. The first two rungs settled both dropped frames on their own. The
added line goes back into the frame's lines in frame coordinates - the 13 Sep
figure lands at (962, 1298), where the 22:32:27 whole-frame read had placed
its own at (959, 1295) - so one place still decides what the wallet is.

The note changed with it. "Printed in a face this engine does not read" was
a guess dressed as a diagnosis, and it was wrong on every one of the frames
it was shown on. It now says the frame missed, the bar did not, and another
screenshot usually reads - which is what the four frames say.

`QUANTUMWAKE_WALLET_FRAMES` is the instrument: name the frames, run the
`WalletFrameMeasurement` test in `Quantumwake.OcrTests`, and it prints both
looks and every rung for each.

### The commodity kiosk, and the one measurement not from this install

The kiosk is the screen this feature most wanted, because it is the only
place a shop's own price appears at all: `Game.log` records what was paid and
how much moved, and never what was asked.

**The frame is not from this install.** No kiosk on this machine has been
photographed, so the reader was written from a screenshot of somebody else's
terminal, shared publicly. Every other number in this document came from the
logs and screenshots here, and this one did not, which is why it is fenced
off in its own section. What it establishes is the shape of the screen. It
establishes nothing about this pilot's trades.

The buy side, at 3177 pixels wide, read in 407 ms:

| Row | Name | Stock | Price | State |
|---|---|---|---|---|
| 1 | Hephaestanite | 5,000 SCU | `¤2.19700002K/UNITS` | MAX INVENTORY |
| 2 | Corundum | 6,000 SCU | `¤296/SCU` | MAX INVENTORY |
| 3 | Titanium | 6,000 SCU | did not read | MAX INVENTORY |
| 4 | Carbon | its heading misread, so no row | | |

**Two commodities on one screen, priced in two different quantities.** One per
SCU and one per unit. That is the centi-SCU trap with a new face, and the
rule this reader is built on is that the unit is welded to the price and
nothing converts one into the other. What a unit is worth in SCU is not
stated on the screen, so it is not stated here either.

**`2.19700002K` is the game's own float noise** for 2,197. The suffix is
multiplied and the noise left where it is: the order of magnitude and the
unit are what the reading is good for, and the last decimal of a number the
game itself printed wrong is not worth defending.

**Titanium's price did not read and is absent**, rather than inherited from
the row above. Three of four names read, three of four stock figures, two of
four prices.

Two traps, both from this one frame:

- **A kiosk has two panels and they share their rows.** The pilot's inventory
  on the left prints the ship and its cargo grid at the very heights the shop
  prints its commodities, and reading across both named a cargo grid as a
  commodity, at a price. The name is now taken from inside the shop's panel
  only - the same lesson as the two-tooltip rule, learned again.
- **The ship rendered behind the glass leaves words on the rows.** A stray
  `Ton` seventeen pixels off the Titanium heading beat the Titanium itself,
  five pixels off, when the rule was "leftmost". It is now "nearest to the
  heading's own row".

**The balance is printed here too, and abbreviated**: `¤1,583M AUEC`. It is
read and kept verbatim and deliberately never turned into a number. What the
suffix multiplies is not established from one frame, and a rounded figure
taken as a wallet baseline would make every later drift wrong by whatever the
rounding hid. The mobiGlas bar prints the balance in full and is where that
number comes from.

**The sell side has been seen and is not read.** The only frame of it is 640
pixels wide - a photograph of a screen - and the engine refused the file
outright. It lists the hold rather than the shop and has no `SHOP QUANTITY`
to anchor on. A sell-side kiosk is filed as a kiosk and kept whole, and
claims no rows.

### The kiosk on this install, and the balance printed in full

On 10 Sep 2026 the pilot photographed a commodity terminal here -
`ScreenShot-2026-09-10_20-53-54-CF5.jpg`, with no hold selected - and two of
the paragraphs above stopped being true.

**It was the buy side, and the first reading of it was wrong.** Until 1.2.22
this section said "the sell side reads": the reader filed the frame as a
kiosk selling, with Methane at `¤3.312/SCU` and two ammunition sizes at
`384/SCU` and `641/SCU`. Each of those was a plausible number and each was
wrong. Looked at in 1.2.22, the picture shows the BUY tab under SHOP
INVENTORY, seven rows, and these prices; UEX (9 Nov 2026), which the reader
never consults, quotes every one of them to the unit at Stanton Gateway (Nyx):

| Row | Stock | On the screen | First reading | 1.2.22 reading |
|---|---|---|---|---|
| Scrap | 2,040 SCU | ¤3,265 | row lost | 3,265 |
| Methane | 18,000 SCU | ¤3,312 | 3.312 | 3,312 |
| Ship Ammunition - Size 1 | 12,000 SCU | ¤6,868 | no price | 6,868 |
| Ship Ammunition - Size 2 | 12,000 SCU | ¤7,126 | no price | 7,126 |
| Ship Ammunition - Size 3 | 12,000 SCU | ¤7,384 | 384 | 7,384 |
| Ship Ammunition - Size 4 | 12,000 SCU | ¤7,641 | 641 | 7,641 |
| Ship Ammunition - Size 5 | 12,000 SCU | below the panel's edge | row lost | no price |

What went wrong, from the engine's own lines and boxes (dumped from the
screenshot; the log keeps only text): `YOUR INVENTORIES`, which heads the
left panel on **both** sides, decided the side because `SHOP INVENTORY` read
as two words; `SHOP OUANTITV` missed the row anchor, losing two rows;
`18, ooo`, `Ä6 , 868` and `n 7. 126` failed the figure patterns; `3.312`
was taken as a decimal; and every ammunition size was named plain "Ship
Ammunition" because `SIZE 1` sits on the line below. All fixed for the
1.2.22 reader (`KioskReading.Reader` 2), and a figure opening on a separator
(`, 641`) is now refused rather than read short.

The 1.2.22 numbers in the table are from the app's own pipeline, re-read
from the screenshot on a copy of the data. The engine's first look alone,
before the second looks, still reads Scrap as `43,265` (the currency sign as
a 4) and Size 3 as `384`. Nothing on the frame gives those away, which is
why every kiosk price is now set beside UEX's - see **Prices beside UEX
(1.2.22)** below.

`NO OENAND` for *No demand* and `TO NAKE A TRANSACTION` are the engine's,
and are kept as read.

**The balance is printed in full here.** `¤2,092, 773 AUEC` - every digit, in
the regular face, with the separator padded by the engine. So the rule above
("never turned into a number") was too broad: it is a suffix that hides
digits, not a kiosk. A figure with every digit on it is a figure and goes
through the wallet check; one with a suffix is kept as printed and never
becomes one. `2,092,773 aUEC` was the first balance any screen on this
install had ever yielded, and the mobiGlas bar - the place the paragraph above
said the number would come from - has still never read at all.

**The first reading of this frame took the close button for the balance.**
Measured on the frame's own geometry: `CURRENT BALANCE:` sits at
(2391, 148), the window's `x` at (2661, 151) beside it, and the figure at
(2429, 180) underneath. The reader asked for what was *beside* the label
first and got `x`; the log kept `"BalanceRead": "x"` and no figure for a day.
The balance is now the highest line on the frame that ends in `AUEC`, with
"beside the label" only as the fallback - the unit is the tell, the position
was not. The **Read again** button on the Log exists because of this frame:
a reader learns from a frame already in the log, and the log otherwise keeps
the old reading of it for good.

What the figure was then good for: the Ledger, which had never been able to
show a balance, shows one. The five item purchases logged after the shot
net −10,974 aUEC by the ledger's amounts and by its running totals alike, so
the card says `2,092,773`, dated by the shot, and *about 2,081,799 now* -
called an estimate, because money that moved without a line in the log is
not in it, and the next screenshot says by how much.

### Prices beside UEX (1.2.22)

The commodity page lists every price read off a kiosk for that commodity,
newest first, beside UEX's for the same side (what the counter asks, or what
it pays), with both dates. The counter is found from where the logs put the
pilot when the frame was taken - across a wipe, since a wipe moves no kiosk;
this install's wipe hides everything before 8 Oct 2026, its only kiosk
frames among it.

The log's names do not always meet UEX's. This kiosk stood at what the log
calls Nyx Castra Jump Point Rest Stop (`RR_JP_NyxCastra`), and no UEX counter
is named anything like it. So a place that matches no counter is set beside
every counter trading the commodity on that side, and those quoting the
nearest figure are listed: Scrap at 3,265 is quoted at three (ARC-L4, MIC-L5,
Stanton Gateway (Nyx)), Methane at 3,312 at five, and Stanton Gateway (Nyx)
is the only one on both lists. The page lists them and does not pick one: the
place-to-counter join is a name match, and one frame is not enough to teach
it a new name.

Verdicts: within 2% **matches**; within a factor of two **differs**, with the
percentage; beyond it **probably misread**, struck through and never offered
as a price. A price per UNITS is never set beside UEX's per SCU. Readings by
the earlier reader are left out and counted, with Read again as the way to
bring them in: the log keeps text, not boxes, so they cannot be re-read from
the log. Repeats of one price at one place within half an hour are one row,
with the frames counted - the three 10 Sep shots were five seconds apart.

### The other tab: LOCAL MARKET VALUE (1.2.134)

On 6 Dec 2026, at Everus Harbor, the pilot photographed the kiosk's second
tab five times looking for Aluminum, and every frame came back as "a kiosk
buying, 0 commodities listed". The tab is what the counter **pays**: its list
is headed SELLABLE CARGO / IN DEMAND, and each row prints the shop's stock on
the name's own line at the right, the state under the name, the price under
the stock, then AVAILABLE CARGO SIZE and the sell buttons. It prints no SHOP
QUANTITY, which is what every buy-tab row was anchored on, so nothing was
read. Both tab names are on the screen whichever is open, and the shop's
heading is over both, which is why the empty readings still said buying.

`ScreenFrames.MarketRows` anchors on the stock instead, and only when no row
carries SHOP QUANTITY. A row whose stock has no name on its own line is not
taken, which keeps a buy frame that lost its labels from being filed as
selling (on the buy tab the stock sits a line under the name) and drops a
row whose top has scrolled out of the panel. The side is false - what it
pays - and the price goes beside UEX's sell figure.

Through the app's own pipeline (the bundled engine, on a copy of this
install's data), three of the frames gave 13 rows, every figure as the
picture prints it. The four set beside UEX on the commodity page each agree
with what UEX lists Everus Harbor's counters paying, to the aUEC: Aluminum
3,500 (2,564 SCU in stock, low inventory), Party Favors 5,100, Hephaestanite
4,600 and Construction Materials 12,000. The rest were checked against the
picture only.

The Windows engine on the same frames read fewer prices and one wrong.
Groups came back as `Ä4, IOO` and `Äl, 000`, where an I or an l is a 1 (now
mended, checked against the picture: 4,100 and 1,000). Out-of-stock rows came
back as `o SCU`, now 0. One price lost its leading digit and its separator
with it: Party Favors ¤5,100 read `100/SCU`. Nothing in the text tells that
from a real ¤100 - Carbon's ¤269 read as `269/scu` with no currency mark on a
live frame the same evening - so it is not caught here. It is 51 times
UEX's figure and is struck as a misread by the check above, which is what
that check is for.

`KioskReader` stays 2. Raising it would hide every buy-tab reading kept so
far, including the live ones, which cannot be read again. The empty
market-tab readings are already harmless: no rows, so no price was taken
from them. Read again on their screenshots fills them in.

### How the feature reaches the dashboard and HUD

`ScreenInsightService` is the join between the saved file, the OCR adapter,
the installed catalogue and the local reading store. It records a screenshot by
its capture time, not the moment the app got around to reading it. The server
adds the newest summary to the existing live snapshot, so the dashboard, the
regular overlay and the optional paired Cougar MFD windows see the same result
without each polling the screenshots folder.

The hosts deliberately receive different amounts of detail. The dashboard's
Log tab can show the reading, its source, what the app matched and any
comparison with the logbook. A cockpit frame only receives the short operational
answer: Status can say what the latest screenshot was, while Money can show a
kiosk balance and the ledger's logged movement since it. The frame never gets
the image, OCR word boxes or a route to the screenshots folder. This keeps the
HUD small and keeps the reader local to the desktop app.

### How the feature is driven

Worth writing down, because the first arrangement was wrong in a way that was
invisible: the readings only refreshed after the Overlay settings page had
been opened, since that page was the one thing that started them. The widget
never opens that page, so the widget never showed a reading at all.

**There is one live channel and everything rides it.** The server pushes a
snapshot every second and both the dashboard and the widget already consume
it. The newest reading is a field on that snapshot, so the card works in both
hosts, works before anyone visits the settings, and needs no polling. The
snapshot carries the reading's summary and its checks and deliberately not
the frame's own text: seventy lines of OCR pushed every second to every
client is a great deal of nothing.

**Only disagreements are announced.** The toast machinery already existed and
already fired in the widget. A toast per screenshot would be noise, because a
pilot photographing a loadout takes several frames in a row, and a
notification that fires on everything teaches people to ignore the one that
matters. A reading whose check says the screen and the logs differ raises a
toast. Everything else updates the card quietly.

Two guards against announcing history. The client sets its anchor on the first
frame and toasts nothing it arrived with, which it already did. And the server
seeds the last-seen screenshot in its constructor, so a reading taken days ago
is not news the moment the app starts.

An empty first frame is still a frame, and saying so was a fix rather than a
detail. A session with nothing in its timeline yet - the dashboard opened at
the game's menu - gave the client nothing to anchor on, so the first thing that
ever happened became the anchor and was swallowed. On a quiet session that
first thing is exactly the disagreement the toast exists for. An empty frame
now anchors on nothing, which says the opposite of a full one: there is no
backlog here, so what arrives next is news.

The server drops the note when a Game.log rotates, along with the timeline it
sits beside. The notes belong to the session that ended; left in place they
were the whole of the next session's feed, on top of a timeline correctly
reporting that nothing had happened yet. The last-seen screenshot is
deliberately kept across that rotation - the readings did not rotate, and
clearing it would announce the newest one a second time.

**The clipboard is still polled from the page**, three seconds apart, and only
while a page is open. That is the same flaw the screenshot watch had before it
moved into the server, and it is the obvious next thing to move.

Polling something that does not change is why the store compares before it
writes. A clipboard holds what was copied until something else is copied, so
every one of those three-second reads parses the same coordinates - and the
first version wrote each one down. One paste became twenty rows a minute and
filled the three-hundred-row bound with copies of itself in a quarter of an
hour, evicting every genuinely different paste to do it. Identical coordinates
on top of the list mean the same paste rather than a new one: both were parsed
from the same copied text, so they match to the bit.

### The log

Every reading and every paste, newest first, on the settings page, with what
the logs said at that moment beside it. One list for both, because to the
pilot they are the same act - a thing they showed the app - and only the app
cares that one came through an engine and the other through the clipboard.

A paste is stored with the place the logs put the pilot at the time. Without
that it is three numbers nobody can place a week later, since the reading
itself names no place and no system. That is the same pairing
[precise-poi.md](precise-poi.md) describes from the other direction.

The list is not polled, and the reason is the same one. It is redrawn when the
page is opened, after a scan or a paste the pilot asked for, and when the live
stream reports a shot the page has not seen - never on the three-second watch,
because a list that rebuilds itself while somebody is reading it cannot be
read. A shot is marked seen before the redraw rather than by it: the redraw
gives up quietly when the fetch fails, and a shot left unmarked would be asked
for again on every frame of the stream, once a second, for as long as the page
stayed open.

The two halves are two files. A paste and a screenshot have nothing in common
but the panel they end up on, and neither an unreadable file nor an absent one
should take the other with it - which is precisely what happened when they
shared a loader and an early return.

### What is still waiting on a frame

| Screen | What it would confirm |
|---|---|
| A commodity kiosk on this install, sell side | The sell-side reader at all - the 10 Sep 2026 frame thought to be the sell side was the buy side, see above |
| The Wallet app, past its start screen | Whether the balance is printed anywhere in a face that reads every time |

**The inventory screen carries no names.** Photographed with a location's
stash open beside the personal one: 24 lines read, and every one of them is
furniture - `LOCAL / LOCAL`, `CAPACITY: 5K/5G`, `MOVE ALL`, `7/20`. The
items are icons, and a stack count like `7x` is the only text on a tile.
So the Stash page cannot be confirmed from a frame of the inventory; it can
only be confirmed one item at a time, by hovering, which is the tooltip
reader that already exists. Written down so nobody photographs the inventory
again expecting a list - though a list of names is not the only thing a frame
of the inventory can give, which is the section below.

The Wallet app's start screen was photographed and holds no figure; the
screen behind **BEGIN** was not.

### Reading the inventory by picture, measured

The tiles carry no names, so the question is whether they can be recognised as
pictures instead. Measured on `ScreenShot-2026-09-12_13-51-13-B21.jpg`, a
3440x1440 frame with a location's stash open beside an empty personal
inventory - four drinks on the local side, one of them stacked `3x`.

**The panels are not flat against the screen.** Both are drawn on a tilted
plane, angled towards the pilot, and the projection is plainly visible in the
numbers rather than a matter of impression. The filter-glyph row - the same ten
icons, drawn once on each panel - steps 46.0 px between glyphs at the left of
the personal panel and 41.5 px at its right, while the local panel steps 42.5
px at its left and 44.0 px at its right. Each panel recedes towards its far
edge, and they recede in opposite directions. The local tile row's bottom edge
rises 9 px across the four tiles, over 427 px of screen: about 1.2 degrees.

So a tile is a quad, not a rectangle, and its size and skew depend on where the
pilot was standing. Nothing can assume a fixed grid.

**Matching survives that, and the number is high.** Those two filter rows are
the same source art drawn at two different places, scales and angles on one
frame, which is exactly the distortion a stored picture would have to survive.
Resampled to 24x24 grey and correlated, best match over a search of +/-5 px
horizontally, +/-14 px vertically and 0.82x to 1.24x scale:

| | Score |
|---|---|
| Same glyph, worst of the ten | **0.947** |
| Same glyph, mean | 0.970 |
| Different glyph, best | 0.860 |
| Different glyph, mean | 0.646 |
| Worst margin over the runner-up | 0.119 |

Ten of ten matched correctly. Note what the numbers say about the rule: a bare
threshold would have to sit between 0.947 and 0.860 to work, which is too fine
to trust. **The decision has to be the best match plus its margin over the
runner-up**, not a score on its own. These ten are also a hard case in one
respect and an easy one in another - all white line art on an identical button,
so nothing separates them but shape, but equally they are flat art rather than
lit 3D renders. Colour was not used at all and is there to be spent.

**The search window is not optional, and the reason is the tilt.** With the
vertical search capped at +/-5 px, five of the ten matched and every failure
pinned `dy` at the limit. Widened to +/-14 px, all ten matched, and the winning
offsets run +12.5, +10, +7, +4, +1, -2.5, -5.5, -9, -11.5, -14 px across the
row - a straight line of about -2.9 px per glyph, which is the two panels'
opposite tilt measured a second way. A fixed offset per tile would fail at the
ends of a row while looking fine in the middle.

**Two things to get right that the first attempt got wrong.** Raw grey
correlation without a search scored 0.75 on the *wrong* glyph and ranked the
row almost exactly backwards: the panels are translucent, the hangar shows
through them, and the lighting ramp across a patch dominates the dot product
when the glyph itself is a quarter of the pixels. High-pass filtering alone did
not rescue it - only the offset and scale search did, because the error was
alignment rather than brightness. Both are worth knowing before anyone reaches
for a plain template match.

**What this does not answer.** Every measurement above comes from one frame.
That the same art matches itself across a frame says the renderer is
consistent within a single shot; it does not say a bottle photographed today
matches the same bottle photographed tomorrow, from a different stance, in a
different hangar, under different light. That is the question the portfolio
lives or dies on, and it needs **two frames of the same stash**, minutes apart
and ideally from different positions. Until then nothing is stored and nothing
is taught.

A fuller stash would also be worth having. The band the tiles sit in is found
easily here - mean luminance 30 across the tile row against 8 for the empty
panel below it - but four tiles on an otherwise empty panel is a soft test for
a detector, and a grid fitted to it would be fitted to one example.

### What is built, and what it does on the frame

The matcher, the decision rule and the tile detector are in
`src/Quantumwake.Data/TilePicture.cs`, `TileVerdict.cs` and `TileGrid.cs`, with
the decoder beside the OCR reader in `src/Quantumwake.Ocr` for the reason that
one is there: an image decoder needs the Windows target and the server must not
have it. The arithmetic is tested in the parser suite on drawn fixtures and
needs no OS.

**Nothing is stored and nothing is taught yet**, which is the gate above and not
an oversight. What is built is the instrument that answers it.

**The detector, on the real frame.** It finds the band at y 364 to 483 and four
tiles in it. Against the tile edges measured by hand:

| | Found | Measured | |
|---|---|---|---|
| Tile 1 | 2358, 143 wide | 2363, 130 | |
| Tile 2 | 2502, 135 wide | 2501, 132 | |
| Tile 3 | 2645, 139 wide | 2644, 132 | |
| Tile 4 | 2763, **84 wide** | 2790, 131 | cut short |

Three land within 5 px. The fourth is a dark red can, and it is worth saying
exactly why it fails: a tile is found by standing brighter than the panel, and
this item is dark enough and tall enough to sink two dozen columns of its own
tile to 8.5 against a tile background of 25. The tile is cut in half and the
larger piece kept. **An item darker than the tile it sits on is the case this
detector gets wrong**, and fixing it on this one frame would be fitting to a
single example, which is the thing the section above warns against.

**Three thresholds were tried and the two that failed are the instructive
ones.** A fraction of the way up from a low percentile fails because the floor
lands *inside* a tile: the four tiles fill 89% of their panel and the gaps are
6 to 15 px of 603, so a floor read at the 20th percentile is tile, the floor
meets the peak, and the row is discarded as featureless. Otsu's method - the
textbook answer - fails for a better reason: it splits two clusters and a row of
tiles has three, the panel, the tile, and the item rendered on it. It duly
separated the items from the tiles they stand on, cutting at 35 against a tile
background of 25, and then found no tiles at all because what was left of each
was too narrow to be one. What works is an offset from the floor - four levels
of 255 - because the floor is the one level always measured well, a region of an
inventory being mostly panel.

**A column is read as a percentile down its own pixels, not a mean.** The mean
of a column is an average of the tile and whatever is drawn on it, so a bright
render lifts it and a dark one sinks it. A percentile returns the tile's own
background whatever it is carrying. This is what took tile 4 from a third of its
width to two thirds.

**The whole path runs on the real frame.** Matching the frame against itself,
each of the four tiles is searched for across the full 506 px of the band and
finds itself, at its own position, scoring 0.994 to 0.999. That is not the
determinism answer - it is the same pixels twice - but it says the search does
not wander, the scale search is stable, and the decoder, detector, matcher and
decision rule hold together end to end.

### The warehouse kiosk, where the tiles have no background

A second frame, `ScreenShot-2026-09-12_14-53-41-E7E.jpg`: the Freight Manager
at a station, its warehouse side holding two items - a green jar and a cluster
of white crystals, `X1` each - photographed off-angle on the physical screen
rather than on the personal inventory's holographic panel. It was taken to test
the angle. The angle turned out not to be the difficulty.

**The angle is 7 degrees and costs nothing.** Measured two ways that agree: the
two info icons on the row sit 195 px apart and 24 px down, and the two `X1`
badges 198 px apart and 25 px down - 7.1 and 7.2 degrees. The matcher's search
covers that without being asked to.

**The tiles have no background, and that breaks the detector.** On this screen
a tile is not a lighter quad on a darker panel. It is nothing at all: the panel
beside the items reads 53 to 57, the tile interior between them reads 55 to 57,
and a row straight across the boundary between the two tiles reads a flat 50 to
58 with no edge in it. What looks like a rectangle to the eye is inside the
noise of a dark, compressed image of a lit screen.

So the detector finds one box 449 px wide spanning both items, where the
furniture says the tiles repeat every 195 to 198 px. It found the art, not the
tiles - which is all there is to find here.

**The matcher, on the same frame, is untroubled.** Each item searched for along
the row finds itself, and the best it scores anywhere more than 80 px away is
0.51 for the jar and 0.45 for the crystals. That is a margin of about 0.5,
where the filter glyphs managed 0.119 - unsurprising, since a lit 3D render has
far more to distinguish it than white line art, and it is the first evidence
that real items separate more easily than the hardest case measured so far.

**What this settles.** *A tile stands brighter than the panel* is not a fact
about this game's inventories, it is a fact about the personal inventory's
holographic panel. Two screens, two constructions. A detector that looked for
the item rather than the tile would cover both, and that is the likely shape of
the answer - but it is not built, because building a second detector before
knowing whether a stored picture survives two frames is the same mistake in a
new place. The gate comes first.

**Running it on a pair.** The measurement stands down unless it is given
frames, because it needs somebody's own screenshots and a build going green must
not:

```powershell
$env:QUANTUMWAKE_TILE_FRAMES = "C:\one.jpg;C:\two.jpg"
dotnet test tests\Quantumwake.OcrTests -c Release `
  --filter FullyQualifiedName~TilePairMeasurement -l "console;verbosity=detailed"
```

It prints the tiles found in the first frame, then looks for each of them along
the whole band of the second and prints where and how well each fitted. It
searches rather than comparing tile to tile on purpose: the detector is the
weakest part of this and should not be trusted twice in one measurement, and a
stash does not keep its order between two visits. `QUANTUMWAKE_TILE_REGION`
takes `left,top,right,bottom` in fractions when the panels were somewhere else;
the default is the right-hand panel, where a location's stash sits.

---

## The Rep app's bars

The rank held is never written on the Rep app. Every card prints its name; the
only mark of which one is held is drawn - a bar above each label, teal for the
part earned, a border round the card. Fourteen frames from this install, two
from 8 September and twelve from 24 October, all 3440x1440:

| What | Measured |
|---|---|
| Card background | about (56, 74, 87) |
| Empty track | about (66, 92, 113) - twenty-odd levels bluer than the card |
| Teal fill | (144, 255, 212) at its brightest |
| Bar length | 168 to 173 px on every card of every frame |
| Bar thickness | seven rows |
| Bar position | its top about 1.3 label heights above the label's top, starting about one label height left of it |

So the bar is found from the label the engine already placed, and measured in
label heights so it holds at other resolutions. The track is found by being
bluer than the pixels a bar's thickness above and below it, never against a
fixed level: the panel is translucent, and the glow behind it lifts whole
regions by as much as the track differs from the card. One pixel is about
half a percent of a rank.

**Which card is held.** The last card with any teal. Every rank before it is
full; the first card can be an empty NOT ELIGIBLE below ranks already earned
(Red Wind, Covalex, Dead Saints, the Bounty Hunters Guild), so "the first card
not full" is wrong. A last teal card that is full is the next rank just
reached.

**The labels.** Two lines for some ranks (`JR.` / `CONTRACTOR`), and a perk
under some in a smaller face (`SPECIAL WOLF` / `BARTER CONTRACT`, 11 px against
14). Only a label-sized line starts a card: the Bounty Hunters' VETERAN GUILD
MEMBER card has `GUILD` / `STEWARD` printed over its corner by the game, in
the perk's face, and as the topmost line it took the card's name. The
mobiGlas's own app bar along the bottom is set at a label's size and is
fenced off by its names.

**What it read.** All fourteen frames gave a rank; checked by eye against the
pictures:

| Organisation | 8 Sept | 24 Oct |
|---|---|---|
| Red Wind Linehaul | Junior 60.4% | Member 54.0% |
| Headhunters | Rank I 66.9% | Rank I 67.8% |
| Bounty Hunters Guild | | Guild Member 12.1% |
| Covalex | | Member 1.1% |
| Dead Saints | | Rookie 75.9% |
| FTL Courier | | Neutral 75.3% |
| Hockrow Agency | | Neutral 25.9% |
| Intersec Defense Solutions | | Neutral 13.5% |
| Adagio Holdings | | Neutral 13.0% |
| Ling Family Hauling | | Neutral 7.1% |
| Wikelo Emporium | | New Customer 4.1% |
| Foxwell Enforcement | | Neutral 1.8% |

The Headhunters pair is the closest thing to a repeat measurement: no
Headhunters contract in the logs between them, and the two readings differ by
under two pixels. The page treats a change that small as no change.

One frame caught a card mid-animation, RANK VI sliding in over its neighbour
with no bar where one should be. A card that cannot be read after the rank
held does not matter, since every card after it is empty; one the answer
depends on leaves the rank unsaid.

**The ladder.** The word under the organisation's name - NEUTRAL on all
fourteen - is not the rank: Wikelo prints NEUTRAL there while the rank held is
NEW CUSTOMER. It is the Affinity scope every organisation carries (Hated to
Exalted). The ranks belong to a scope, `SReputationScopeParams`, whose
`standingMap` holds a `reputationCeiling` and its `standings`, each with a
`minReputation`; 39 scopes carry named ranks in 4.10.2. Ladders are shared -
Red Wind, Covalex, Ling and FTL all rank on `ReputationScope_Hauling`, Not
Eligible at -1,000 to Master at 237,750 - and an organisation's own list of
scopes in the DataCore leaves out ones the app plainly shows (the Headhunters'
Rank I to VI). So the page's ladder is found from its cards: the scope whose
rank names are the ones read, the heading and the perks breaking ties between
ladders that share every name. The Headhunters' heading is shown in game as
its own key, `@REPSCOPE_SHIPCOMBAT_HEADHUNTERS_NAME`, which has no English in
`global.ini` - and that key is exactly what names the ladder.

**The estimate.** The rank's threshold plus the bar's share of the gap to the
next: Red Wind Member at 54% is 5,250 + 0.54 x 22,500, about 17,400, give or
take 132 (one pixel). That assumes the bar fills in proportion, which nothing
has confirmed. The obvious check - the hauls the logs hold between the two Red
Wind photographs - does not close: the logs hold eleven completed Red Wind
contracts in between, the first on 7 October already titled for Members, so
Red Wind went from Junior to Member before any Red Wind contract the logs
kept. The contracts between two readings are therefore shown as a floor, and
the estimate stays an estimate.

**The check that closed (24 October, 15:00 to 16:25).** Two Red Wind frames
an hour and a half apart, the second taken through a flare that cost it its
CAREER tab (see `RepHead`). Between them the log holds exactly seven
completed contracts, all Red Wind, all `Member | Stellar Medium Haul`, and
nothing else of Red Wind's: completions at 19:44:49Z, five between 20:16:04Z
and 20:16:25Z, and 20:25:31Z, against shots at 18:59:59Z and 20:25:55Z. Their
StarStrings tag gives the ladder, 500 for Member's work. Predicted: 7 x 500 =
3,500, which is 15.6 points of Member's 22,500 - 54.0% to 69.6%. Measured:
54.0% to 69.0%, 3,375 give or take 132. One pixel. So within Member, at least,
the bar fills in proportion and the estimate is the reputation, to the pixel;
it is still called an estimate, because one rank on one ladder is what has
been checked.

**What one more delivery pays (0.18.27).** The rep run on the Flight plan
page needs a figure per delivery, and StarStrings carries one per rank on
Red Wind's titles. Two shapes are in this install's logs: seven figures on
hauls to Ruin Station (`[50/200/250/500/1000/2000/4000 Rep]`) and eight on
hauls from it (`[50/100/200/250/500/1000/2000/4000 Rep]`). Hauling has eight
ranks, Not Eligible to Master, and both tags end at Master, so a rank's figure
is counted from the top: Member, fourth from the top, is 500 in both - the
figure the 15:00 to 16:25 check above bore out. A title with one figure,
`[200 Rep]`, is used only when no ladder is in the organisation's logs, and a
title with neither leaves the box for the pilot to fill.

**A washed fill, and the second check (24 October, 16:25 to 22:46).** The
22:46 Red Wind frame was kept as Member 0%, with Trainee empty too, though
both bars plainly show fill. The fill there measured (192, 253, 245) against
(188, 252, 226) at 16:25: washed nearly cyan, so a rule asking for green
fifteen levels clear of blue turned every bar away. Green no weaker than blue
is enough - track and card never reach a green of 150 - and across all 17 Rep
frames on this install the change moved only that frame and, by one pixel,
the 21 October Red Wind one (53.4% to 54.0%). Re-measured, 22:46 reads Member
78.2%. Between the two shots the log holds four completed Red Wind contracts
(and four abandoned): 4 x 500 = 2,000 predicts 69.0% + 8.9% = 77.9%. Half a
pixel. Readings kept at exactly 0%, or with no fill on any card, are read again
when the screenshot watch is idle (`ScreenInsightService.Doubtful`).

**Readings from before.** Readings taken before 0.18.22 kept the text and not
the pixels, so every install that photographed the Rep app holds readings
with no rank. The screenshot watch reads those files again, once each, when
nothing new is waiting; a reading whose file has gone is shown without a rank
and counted as such.

## The power screen's pips (1.3.53)

Game telemetry carries whether each system has power
(`vehicle.state.power`) and nothing about the pips, and TriggerGameAction
cannot set them, so the cockpit's POWER MANAGEMENT screen is the only place
they are. Nicolas asked on 2026-12-18 for them on the MFD's POWER page, read
off the screen; see [mfd-mode.md](mfd-mode.md#pips-off-the-games-power-screen-1353).

### What the screen is, from two frames on this install

| Frame | Ship | Screen read by eye |
|---|---|---|
| 2026-10-03 16:02:48 | Prospector, top-left glass display, nearly square on | OUTPUT 3/15; weapons 1 of 4, thrusters 1 of 4, shields 2 of 3, a fourth system (atom icon) unpowered |
| 2026-11-17 21:34:19 | Drake, right-hand display, seen at a steep angle | OUTPUT 3/24; weapons 5 of 10, thrusters unpowered, shields 4 of 5 |

Both are the same layout: the OUTPUT box on the left, then a column a
system, each a stack of boxes over an icon, readouts (IR, EM, CS) across the
top and the title along the bottom. Lit pips are filled; lit pips next to
each other on the Prospector and the Drake's shields merge into one block
split by dividers, while the Drake's weapons are five separate bars. A
system with no power has no stack at all, only a grey box with a warning
triangle. A small ▸ marks the top lit pip; it is not read.

Unlike the kiosk or the scan panel this is a display in the cockpit, not the
flat HUD: where it is, its size and its angle depend on the ship, the seat
and the field of view. Hence the mark.

### How it is read

1. **The mark.** On Log → Read from the game the pilot clicks the screen's
   four corners on the last frame the live reader copied. They are kept as
   fractions of the frame, a ship each by telemetry's class name, or for
   "any ship" (`power-screens.json`). The frame is read through the mark
   before it is kept, and refused, saying why, when the power screen is not
   found - so a mark that misses is caught while the pilot is looking at it.
2. **Flat.** The quadrilateral is drawn flat to 640 x 420 by a projective
   map, so everything after is in fractions of the screen.
3. **Text.** The flat picture goes through the text engine once:
   POWER, MANAGEMENT or OUTPUT anywhere says it is the power screen (the
   engine read "POWER HANAGEMENT" on the Prospector, "POWE" on the Drake),
   and the first n/m under OUTPUT is the output - the battery's 0/0 under
   it is not. Where OUTPUT sits is kept with the mark; a later look that
   finds it more than 4% of the screen away is the pilot's head having
   moved, and is not a reading.
4. **Pips.** Pixels only. Lit is 60% of the way from the screen's median
   brightness to its 99.5th percentile; a lit pip is a filled block a
   tenth of the screen wide (7 to 30%, at most ten times wider than tall,
   60% filled, and within 0.6-1.6 of the other blocks' width - which is
   what turns away the OUTPUT box's lit badge). Blocks above one another are
   a column. In a block, a divider is a run of rows 5% of the contrast under
   the block's level with lit rows on both sides; the fade at a bar's own
   edges has lit rows on one side only, which is what kept the Drake's five
   bars from reading as fourteen. Empty pips are counted up from the lit top
   by their outlines, a pip's pitch at a time, until the outlines stop, a
   band thicker than 3% of the screen (the readouts' text) is met, or the
   mark's top edge cuts one.
5. **Names, by place.** WPN, THR, SHD left to right as on both frames, then
   OTHER. An unpowered system has no block, so its place comes from the gap:
   one more column for each 1.55 column widths between two lit ones.

### Measured

- Both frames read exactly as above, by eye.
- Corners moved at random by up to 14 px each way - more than a careful
  click on a screen 400-450 px wide - 40 reads of each frame: 80 of 80
  right, after the three fixes the first sweeps found (the badge, the bar
  fades, a cut readout).
- The Prospector's mark over 16 frames without the power page on it - the
  contracts app, kiosks, another cockpit view, the Drake - read as not the
  power screen every time. One of them, 16:01:49 the same day, is the
  Prospector's screen with the pilot's head moved: it slid a fifth of its
  width and blurred, the title did not read, and the pixels alone would have
  given weapons 3 of 4. That frame is why the OUTPUT position is kept.
- 115-130 ms for the pixels and about 400 ms with the text on the CLI's ONNX
  reader; the live loop looks at most once in 0.9 s.
- On the server with the Drake frame replayed: the wrong mark refused with
  "the power screen is not where it was marked", the right one kept with
  WPN 5/10, THR off, SHD 4/5, OUTPUT 3/24, and the loop reading it again.

`Quantumwake.Cli --power-screen <frame> --corners x0,y0,...` reads a frame
through four corners in its own pixels and writes the flat picture, for the
next ship that reads wrong.

### Not known yet

- Only two ships, both with the orange screens of MISC and Drake. A blue or
  white manufacturer's screen should read the same - nothing is tied to the
  colour - but none has been seen.
- An unpowered system at either end of the row leaves no gap to find, so it
  is not listed rather than guessed: a ship whose weapons are off would read
  its thrusters as WPN. Both frames had weapons lit.
- What the fourth column with the atom icon is.
- Live frames are BMPs and the two measured were JPEG screenshots; a BMP is
  cleaner, which should only help.

## Open questions

1. **Whole frame or a region?** Reading the whole screenshot is simple and
   returns a lot of noise — chat, HUD, ship name, everything. Reading a region
   is more accurate and asks the pilot to draw a box. A middle path: read the
   whole frame, then rank candidates by how close they sit to the centre, since
   an inspected item is what the player has centred. Cheap to try once there is
   a real frame.

2. ~~**How does a screenshot reach the app?**~~ **Answered** — see **Step 3**.
   The game's own folder, listed every two seconds, switched on by the pilot,
   named on the settings page, and reading nothing that was there before.

3. **What happens with several items on screen?** An inventory screen is dozens
   of names. Listing all of them is probably right, and probably wants the same
   grouping-by-source the global search uses.

4. **Is the panel in the overlay, the dashboard, or both?** The overlay is where
   somebody is while playing; the dashboard is where they would sit and read. If
   the reading is a server endpoint, both come nearly free.

---

## Build order

Each step is worth having on its own, which is the test of whether the order is
right.

0. **Ask whether the game will just tell us.** Star Citizen Navigation gets
   coordinates from `/showlocation` and the clipboard, with no image at all. If
   any in-game command names the item under the cursor, this feature is a
   clipboard reader and the rest of this document is moot. Ten minutes, and it
   is the only step that could make the other four unnecessary.
1. ~~**Read a file and print what OCR saw.**~~ **Done** — see **Measured**
   above. 170 ms for a full frame, names character-perfect, and one hard limit
   found in the italic display face.
2. ~~**Match lines to the catalogues**, with scores, and a CLI or endpoint
   that prints the candidates.~~ **Done** - see **Step 2** above. One tooltip
   resolves certain, the loadout frames name what they can and tie where they
   should, three places where the screen and the catalogue disagree about what
   a thing is called are written down, and the reading is done by position
   after list order turned out to name the wrong thing.
2b. **Match on fields when there is no name.** A manufacturer and a type narrow
   26,028 items to a handful, and one measured frame has exactly that and no
   readable name. Small, and it uses only what is already here.
3. ~~**The panel**, showing what was read beside what it matched.~~ **Done** —
   see **Step 3**. Each reading is shown with what the logs believed beside it
   and a verdict in words; the newest one is a card on the Now page. The entity
   drawer behind a click is still to do.
4. **Prices and stock**, from UEX and the dataset, reusing the commodity and
   part cards rather than drawing new ones.
5. ~~**Fitted loadouts for the fleet.**~~ **Done** — see **Step 3**. The Fleet
   page shows what each ship was last photographed carrying, dated, with the
   parts the factory did not fit marked as such.
6. ~~**Readers for the screens nobody has photographed yet.**~~ **Done** —
   see **The second night** and **The commodity kiosk**. Contracts, Rep, the
   Fleet Manager, its estimate and a kiosk's buy side all read. The inventory
   screen turned out to carry no names at all, and a kiosk's sell side is
   waiting on a frame big enough to read.
7. ~~**Drive it from the live stream, and notify on disagreement.**~~
   **Done** — see **How the feature is driven**.
8. **Move the clipboard watch into the server**, the way the screenshot watch
   already moved. It would then work whenever the app runs rather than only
   while a page is open, and the paste log would fill without anyone watching
   it.
9. ~~**A price is a fact with a date on it.**~~ **Done** in 1.2.22 - see
   **Prices beside UEX (1.2.22)**. Building it is what found that this
   install's own kiosk had been misread.

Step 1 was not a formality and did not go entirely the expected way: the panel
text read better than hoped and the wallet balance did not read at all. Both of
those change what step 2 should try to match, and neither would have been
guessed correctly from a design conversation.
