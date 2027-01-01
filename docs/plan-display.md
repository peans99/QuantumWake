# The cockpit display

Plan and build log for the second-screen display, from 1.4.17. Built in stages
on `dev140`; each stage below says what was built, how it was checked and what
is still unverified.

## Why a second thing, rather than a better overlay

Nicolas, on the overlay: hard to make "efficient but also nice on a large
screen and relevant versus the web page for someone without MFD or Stream
Deck"; he wanted "great graphics" in the spirit of a dashboard screen such as
Corsair's Xeneon Edge, and a "second screen, more visual, compact display. It
doesn't need to be all." And: "keep a version of the site in an overlay but I
would split the two functionality."

So there are two things now, and they are not the same thing at two sizes:

| | Overlay | Cockpit display |
|---|---|---|
| What it is | The Now page's cards in a small window over the game | One picture of the ship and what it can still take |
| Made of | `app.js` cards, chosen per preset | `display.html`, `display.js`, `display.css`, `display-core.js` |
| Reads | Everything the Now page reads | Telemetry first; the Now state for the headline and the contract |
| Layout | A column of cards | By the window's shape: wide, strip, square, tall |
| For | Glancing at the site while playing | A second monitor, a long strip screen, a tablet or a phone |
| Presses anything | The cards' own buttons | Nothing |

The display loads `mfd-core.js` and `mfd-draw.js` and never `app.js`, as the
MFD page does: it shares the MFD's models (`flightStep`, the packed flight
model, `bodyModel`, the shield faces and the hull outline) and so cannot drift
from them, and it does not carry the 45,000 lines of the dashboard to draw one
screen.

## What it shows

Only what the stream sends. A reading not sent is not drawn: no altitude or
climb in open space, no shield faces on a ship that sends one level, "Not
sent" under a protection heading rather than a zero. Protobuf never sends a
false or a zero, so an absent field is treated as unknown, never as off.

1. **The ship from above**, large: the game's own outline of the hull (the
   MFD's mask image), else the drawn fighter. Round it, one arc per shield
   face in the face's own tone, thicker in a fight; outside that a compass
   rose turned by the heading, only when a heading is sent. Behind it, the
   Now panel's motion: streaks by where the speed sits on its gauge, an
   engine glow, a boost flare, climb chevrons. No pitch or roll: the stream
   does not send them.
2. **Flight**, left: speed (with landed, modes and the gear under it), radar
   altitude and climb when a height is sent (a radar altitude past 250 km is no
   height: docs/mfd-mode.md, "No ground on 5.0").
3. **Protection**, right: shield level and each face by its initial, hull,
   decoys and noise.
4. **Fuel**, under: boost, hydrogen, quantum fuel (guns ready in its place in
   a fight) and the G dial with its peak.
5. **Headline**, top left, in the Now page's words (a test holds them to the
   same sentence), with the maker, the game's own place and law, and the
   session clock.
6. **Tracked contract**, top right, only while the game says one is tracked.
7. **Warnings**, at the foot: lit lamps only, most serious first, popping in
   as they light. A warning is a filled red block, a caution an amber outline,
   and a flashing lamp gets a double frame as well as the blink, so the three
   differ in shape and not only in colour. More than fit becomes "+n more".
8. **On foot**, the ship becomes a figure inside a health ring; health, heart
   rate (a beating heart, at the rate) and body temperature left; oxygen, the
   air outside and the suit's verdict right; food and water under. The crime
   stat is left to the headline rather than shown as a lamp.
9. **Fight or cruise**: the MFD's `flightStep` decides, with the lock read off
   the screen when screen reading is on. A fight puts a red FIGHT tab with the
   reason over the compass, thickens the shield arcs and swaps quantum fuel
   for guns ready. It holds for `FIGHT_QUIET` (20 s) after the last sign, as
   the MFD does.

Left out on purpose: ledgers, reference, settings pages, the feed, tabs and
buttons.

## Layout by window shape

`QwDisplay.shape(width, height)` picks it, never a setting, so the page works
wherever it is put:

- **wide** (1.3:1 to 2.6:1): ship in the middle, flight left, protection
  right, fuel rings under, headline and contract on top, lamps at the foot.
- **strip** (2.6:1 and wider): one row. Under 4.5:1 (2560x720 and the like)
  the headline and the contract get a row of their own above it.
- **square** (under 1.3:1, or anything under 640 px wide): the MFD's packed
  FLIGHT page, without soft keys.
- **tall** (under 0.75:1, a phone or a tablet stood up): the wide modules
  stacked, ship on top. *Not in the brief*, which asked for the packed page
  on square or tall windows: on a 390x844 phone the packed page filled the
  top third and left the rest dark, so portrait got its own shape.

Every size is drawn in one unit, `--u`, taken from the viewport, so a figure
grows with the screen and nothing is placed in pixels.

## Graphics budget

SVG and CSS only. No render loop: each module keeps a key of what it last
drew and redraws only when its part of the model changes, and the moving
parts (streaks, glow, compass, heartbeat, lamp blink) are CSS animations on
nodes that are kept between redraws, so a new speed rewrites one figure and
the streaks never restart. Hidden, the page asks for nothing and the
animations pause. `prefers-reduced-motion` and the page's own **Still**
setting stop all of it; the heading still turns the rose, because the
heading is a reading. No blur filters: Nicolas has asked before for MFD
figures without the haze.

The 3D model from the game files is a setting, not the default: it puts a
WebGL view beside the game, where the outline costs nothing. The 3D look
also had to be laid out before it loaded: the viewer sizes its canvas from
its host, and a host left `display:none` drew at 1x1.

From 1.4.17 to 1.4.31 the 3D look drew the ship at about a third of the disc
and above its centre. That was blamed on `viewer3d.js`'s top-down framing,
and it was not the framing: the view sizes its canvas from its stage, and the
display's stylesheet left the stage a plain block as tall as the canvas,
which starts at 300 by 150. On a wide window (a 298-pixel host) the canvas
came out 298 by 158, the Hornet was framed into that band and drawn in the
top half of the ring. Since 1.4.32 the stage fills its host whatever the
page's stylesheet says (`MOUNT_STAGE` in `viewer3d.js`), and the display
measures and frames the view again whenever the window changes size. Checked
headless on the Hornet F7C Mk II in the wide, strip and tall layouts, and
after dragging one window wide, small, strip and tall: the canvas is the
host's square each time (298, 169 and 313 pixels), and the Hornet spans 265
pixels nose to tail where its outline spans 280. The square and small
windows draw the MFD's packed page, which has no 3D look. The MFD's LOADOUT
page mounts the same view and had the same fault: its station lines pointed
at wings drawn half size near the top of the page.

## Where it runs

`/display.html` on the app's own server: any browser on the PC, or a tablet
or phone on the LAN (the LAN guard already lets GETs through, and the page
sends nothing else). Since 1.4.18 also a window of the app's own, beside or
instead of the overlay: overlay, display, both or neither.

## Stage 1 and 2 (1.4.17)

Built together, against the plan's order, because the four layouts, the
fight emphasis and the motion are one renderer keyed by shape and view, and
splitting them would have meant writing the wide layout twice.

Checked:

- WebTests (`CockpitDisplayTests`, 19): shape choice at ten window sizes; the
  headline the same sentence as the Now page's, flying and on foot; the
  motion the Now panel's own model; a live frame outweighing a log that says
  the game is closed, and closed meaning closed with nothing streaming;
  "connecting" before the first answer; the contract only while tracked;
  lamps most serious first; on foot with the crime stat left out of the
  lamps; no climb when no height is sent; the whole page rendered once in the
  stub with every module filled, and no request in it that could press
  anything.
- Headless Chrome against the server and the LogSim telemetry mock (cruise
  in space, near a planet, a fight with uneven faces and five lamps, on foot,
  no telemetry) at 1920x1080, 2560x1440, 3440x1440, 1920x320, 2560x720,
  480x480 and 390x844. A script measured every module for overflow at each;
  none.

Decided without Nicolas:

- A frame streaming now outweighs the server's "game closed". The server's
  word comes from the game's process and its log, and the telemetry-first
  rule says to trust the stream; the case that showed it was a mock stream
  with the game closed, but a build whose log the app is not watching would
  look the same.
- The headline is a compact copy of the Now page's rather than a call into
  `app.js`, held to it by a test.
- Settings (Still, the ship picture) are per browser, in `localStorage`, and
  can be given in the URL (`?still=1`, `?look=3d`) so the desktop window can
  ask without a click.

Unverified:

- Against a real 5.0 stream, in part. The first real recording
  (2026-12-20) sent four faces, the heading, the G meter and the
  jurisdiction (MicroTech, ArcCorp, UEE), and showed radar altitude's second
  "no ground" marker (1.4.20). The tracked contract never came, so that part
  is still drawn from the mock only.
- On a real tablet. The LAN path is the same GET the browser makes, but no
  tablet has loaded it.

## Stage 3 (1.4.18): the window, the tray, Settings

- **Window** (`src/Quantumwake.Overlay/DisplayWindow.cs`): `/display.html` in
  WebView2, with the MFD frames' WebView2 profile. An ordinary window while
  it is being placed (title bar, resizable, in the taskbar) because the page
  takes its layout from the window's shape and that shape has to be dragged.
  Pinned, it goes borderless and click-through, as the overlay does when
  pinned. On top always, as the overlay and the MFD frames are. Where it was
  left is kept in `display-window.json` beside `overlay.json`, and is not
  used when that monitor is gone. Hidden is closed rather than hidden, so a
  display nobody is looking at is not polling the telemetry.
- **Tray**: *Show cockpit display*, *Pin cockpit display (clicks reach the
  game)*, and *Cockpit display opacity when pinned* (100 to 45 %), in a group
  of their own between the overlay's items and MFD setup. "Overlay" and
  "cockpit display" are never used for each other anywhere.
- **Settings → Overlay** gains a *Cockpit display* block under the overlay's:
  what it is and how it differs from the overlay, the window's switch and a
  pin button when the app has a window to offer, and always the page's
  address, in this browser and on a tablet when the PC is listening on the
  network (otherwise where to turn that on). The pin there is a second way
  back to a pinned window besides the tray. `GET/POST /api/display` and
  `POST /api/display/pin` are the bridge; off the PC they are refused like
  every other write.
- `settings.json` gains `ShowDisplay` (off by default, for the overlay's
  reason) and `DisplayOpacity` (100).

Checked: the desktop app built and run sandboxed (`--data` in the scratch
folder, `--Port=31396`, LogSim's telemetry mock), the window drawing the
live page, opened, pinned, unpinned, closed and reopened through the
endpoints, and each state read back from the window's own styles.
`settings.json` and `display-window.json` written as expected. WebTests for
the Settings block: the switch and the tablet address when there is a
window and a network, the page still offered under the bare server.

Found, and not fixed here:

- **The window's opacity does not apply, and neither does the overlay's.**
  Both use `NativeWindowStyles.SetWindowAlpha`, which needs `WS_EX_LAYERED`.
  On these WPF windows hosting WebView2 the bit does not stay set: read back
  after `SetWindowLong` from inside the app, after a `WM_STYLECHANGING` hook
  that put it back, and after `SetWindowLong` from another process, it was
  off every time, and `GetLayeredWindowAttributes` failed. The overlay,
  shown in the same sandboxed copy, read `0x188`: on top and a tool window,
  not layered, so its 215 pinned alpha has not been applying either. A plain
  WinForms window on the same desktop took the bit at once, so it is these
  windows, not the machine. Unverified on Nicolas's own desktop session; one
  look at a pinned overlay over something bright settles it. The opacity
  item is kept because it is the overlay's own mechanism and the overlay
  ships it; if the look confirms it does nothing, it should go from both.
- **On top could not be asked for later.** `Topmost = true` at the pin left
  `WS_EX_TOPMOST` off, as did `SetWindowPos(HWND_TOPMOST)` from another
  process; set before the window exists it holds (`0x40108`). So the window
  is on top from the start rather than only while pinned.

Unverified: the tray menu itself (built and wired, not clicked: the
endpoints drove the same calls); behaviour with the game running full
screen rather than borderless; DPI scaling across monitors of different
scale.

## Stage 4 (1.4.19): the overlay realigned with the Now page

Part A of the split: the overlay stays the site's cards over the game, and
catches up with the Now page's redesign (1.4.11 to 1.4.14), which it had
only partly followed.

- **Cards offered** (`OverlayLayout.SelectableCards`): the tracked contract
  and the gauges are cards of their own instead of riding with the console,
  and Tonight so far, Money tonight and Performance are offered for the first
  time. On upgrade the contract and gauges arrive on exactly where the
  console was on (so nobody loses what they saw) and the three evening cards
  arrive off, in saved layouts and a fresh one alike (so nobody's overlay
  grows three cards overnight). The warning lights stay the console's.
- **The ship panel is not offered.** The widget is about 330 px wide and the
  overlay's CSS has hidden the panel since 1.3.75 for want of room; a tick
  for it would do nothing. The cockpit display is that panel, for a screen of
  its own.
- **Nothing twice.** With the gauges on, the Instruments card is left out of
  the overlay: its FLIGHT page is the same speed, altitude, shields, fuel
  and G drawn again (seen in `before-overlay-full.png`, where both stood one
  above the other). Since then the card is gone altogether: a layout that had
  it without the gauges has the gauges.
- **Presets**: flight and combat gain the contract and the gauges; mining
  and trading gain the contract and Money tonight; minimal is still the
  console alone; full is everything offered.
- **Glance** (`?overlay=1&glance=1`) still makes sense as a two-line strip,
  but line one said "Location unknown · ANVL Hornet F7C Mk2" while the Now
  page said "Flying the F7C Hornet Mk II" at Lorville: the strip read the
  log's last location and the ship's class name. When the game has said
  where, it now speaks the Now headline and the game's place; from the log
  alone it keeps the old line, which says more than "In the game" would.
- In the widget, the three evening cards take the full width in the
  widget's own type sizes, and Tonight shows its last five lines (its
  last two legs since 1.4.45, when the widget began loading the logbook).

Not done: the layout editor stays out of the overlay, as asked.

Checked: before and after shots of every preset and of glance, against the
LogSim mock flying near Lorville with a tracked contract (the shots needed
the page told the game was running, since the scratch server reads the real,
closed install; and the pilot's handle replaced with "Citizen"). Tests:
the upgrade rules in `OverlayLayoutTests`, the instruments-or-gauges rule,
the contract as its own card and every preset naming only offered cards in
`OverlayGlanceTests`, and the strip's headline in `OverlayStripTests`.

## Stage 5 (1.4.35): see-through, as an option

The question was whether the display can be per-pixel transparent - the
game showing between the readings, as a dedicated screen cannot do - with
WebView2 SDK 1.0.4370.26 in a WPF window. It can, in one build of the
window, and it is offered as a tray option, opaque by default.

**The probe** (a throwaway WPF app, 2026-12-19): a lime window of its own
behind, the probe window on top showing a page with a transparent body and
a red disc, pixels read back from the screen inside the probe's own area
and the window under each point asked of `WindowFromPoint`.

| Build | Clear pixel | Disc | Opacity 0.6 on the disc | Click on clear | Click on disc | App CPU, 2 s of rAF |
| --- | --- | --- | --- | --- | --- | --- |
| `WebView2`, opaque window | black | red | - | window | window | 16 ms |
| `WebView2`, `AllowsTransparency` | lime | red | 255,0,0 (none) | through | **through** | 0 ms |
| `WebView2CompositionControl`, `AllowsTransparency` | lime | red | 153,102,0 (0.6) | through | window | 203 ms |

So the ordinary control does show through, but no click reaches the page
anywhere and the window's opacity does nothing to it: unusable unpinned.
The composition control does everything - clear pixels pass clicks through,
drawn ones take them, `Opacity` applies - for CPU in the app's own process.
The composition control needs a `windows10.0.17763` target or later; the
shell's is `10.0.19041.0`. No capture border showed at the window's edges.

**In the app** (sandboxed copy on 31396, the mock streaming): the window
came up layered (`0xC0108`), the page loaded `display.html?clear=1` with a
transparent body, and `WindowFromPoint` gave the window on the drag handle
and on the ship disc and the window beneath on a clear corner. Pinned it
read `0x80C0028` (click-through, no-activate) and the disc passed clicks
through; unpinned it took them again. The app process used 1,578 ms of CPU
in 10 s see-through against 250 ms opaque, the same page and stream: about
an eighth of a core more. The browser and GPU processes were not measured.

**What it looks like.** The page drops its void and keeps a faint shade
behind the middle, every letter gets a dark halo, and the warning chips
keep their fills. Checked on white (the page's own screenshot with a
transparent background, the worst case for a bright sky): legible. Not
checked over the running game.

**Decisions not specified:**
- An option, not the default: the CPU above, and a pilot who has never
  asked for it should not get a window that clicks through in places.
- Tray only, not the Settings page: it is a property of the desktop
  window, which the tray already owns; Settings shows and pins it.
- Switching it closes and reopens an open window (WPF fixes
  `AllowsTransparency` before a window is shown), where it was left.
- No title bar is allowed with `AllowsTransparency`, so unpinned it has a
  24 px handle across the top and a resize grip, both gone when pinned.
- Only the URL (`?clear=1`) makes the page clear, never a saved setting: in
  a browser or on a tablet there is nothing behind it.

**Unverified:** the opacity setting in the app (the probe verified the
mechanism; reading the app's own pixels would have meant capturing whatever
else was on the screen); the tray item clicked by hand; the look over the
running game; behaviour with HDR or with the game in exclusive fullscreen,
where no window shows over it at all.

The stage 3 finding stood for the opaque window until the widget windows
(below, *The solid window's pin*) and still stands for the overlay: their
layered alpha does not apply, because `WS_EX_LAYERED` will not stay set
when added after the window exists. `AllowsTransparency` sets it at
creation, which is why the see-through build is layered and they are not.
That suggests the overlay's pinned translucency could be had the same way;
not tried.

## Stage 6 (1.4.41): modules per situation

Nicolas, 2026-12-20: "it would be nice to be able to select different cockpit
modules, some adapting depending on what the user is doing, like on foot, in
ship". Built as: the pilot ticks which modules show, a separate set for each
situation, saved by name in the app. The design itself stays one design;
choosing between whole alternative displays was the other reading and is not
built (docs/interface.md).

- **Modules** (`QwDisplay.MODULES`): headline, tracked contract, flight,
  quantum, the picture, protection, gauges, warning lights; on foot vitals and
  suit; and in a ship three new cards: target, guns, power. Each card reads
  only what the app already has. The target is `/api/live`'s
  `status.combat.target`, already held back until two reads agree
  (`CombatWatch`, 1.4.24); its closure is the MFD's (`QwMfd.closure` over a
  12 s trail of the range). Guns are `QwMfd.instrument('weapons')` with the
  names `/api/mfd/weapons` gives. Power is `vehicle.state.power.*`, which the
  first real 5.0 recording sent for all seven systems (shield generators 43
  changes, sensors 17, the others 13 to 15), plus the pips when the power
  screen is read. A frame with no power key says *Not sent*, rather than
  drawing every system off.
- **Left out**: the nav route and the cargo pages (built from logs and the
  briefing in `app.js`, which this page does not load), the cargo transfer
  timer (an OCR estimate), missiles (the stream sends the fit, not the count
  left), pitch and roll (not sent), the landing tape (possible later), and
  callouts (they are spoken, and the lamps are already here).
- **Situations** are the MFD's FLIGHT views plus footing
  (`QwDisplay.situationOf`): fight and landing when `flightStep` says so, on
  foot when the display is in foot mode, otherwise *in a ship*.
- **Quantum Wake's set is 1.4.36.** Rendered before and after at ten
  windows (1920x1080 in a ship, a fight, landing and on foot, the closed
  page, a 2560x720 deep strip, 1920x320 thin strip, 1080x1920 tall,
  1000x1000 square, 600x400 small), every module's box is the same to the
  pixel, but for one: in the deep strip the ship was 478x487, not square,
  and is now 478x478.
- **The grid is computed** (`QwDisplay.grid`), not written in the
  stylesheet: a module switched off takes its row or column with it. A test
  walks every subset of regions in every shape (7 regions, so 128 per shape,
  in five shapes) and checks that each present region has a track, no absent
  one does, the rows are even and something takes the spare room. In a fight
  with only the ship, protection and target ticked, the ship is 950 px
  instead of 576 px.
- **Too much for the window**: the cards are dropped one at a time, power,
  then guns, then the target (`QwDisplay.SQUEEZE`), measured after drawing,
  and the settings name the ones left out. The strip's gauges shrink rather
  than overlap. 63 renders (nine selections across three situations, in
  seven windows) show no region spilling over.
- **Settings**: a side panel behind the gear, only when the window is
  unpinned. While it is open the display is drawn at a reduced scale beside
  it, laid out exactly as at full size. A situation the game is not in is
  drawn from example readings (`QwDisplay.example`), marked EXAMPLE.
- **Saved** in `display-layouts.json` through `GET`/`POST
  /api/display/layouts` (`DisplayLayoutStore`: up to 24 layouts, ids checked,
  unknown situations dropped). Only the situations changed from Quantum
  Wake's are stored. A tablet's save is refused by LanGuard, and it keeps the
  set in its own browser as *This screen's own*. That POST is the only write
  the page makes, and it still presses nothing (WebTest).

### Two rough edges of stage 6, fixed (1.4.43)

- **A phone.** The display was drawn beside the open panel only when that
  left it at 0.45 of its size or more; on a 390 px screen the 380 px panel
  covered it whole. There the panel is now a sheet over the lower 60% and
  the display is drawn in the 40% above it (`SHEET_ABOVE` in `display.js`),
  still laid out for the whole window, so a tick shows as it is made.
  Rendered at 390x844 in a fight and on foot.
- **A sparse strip.** One column of a strip always took the leftover width.
  With no headline, gauges or cards in the set that column was a reading's,
  and stretching it only moved the next region away: on foot in a 1920x320
  strip the lamp line sat at the right edge, about 1,100 px from the vitals
  (read off the 1.4.41 render, not measured). Such a set is now centred with
  nothing stretched (`grid` returns `justify: 'center'`): measured on the
  same strip, the figure runs from 552 px, the vitals from 847 to 1,124 and
  the lamp line from 1,146 to 1,368. A strip with gauges, cards or the
  headline takes the same path through `grid` as before.

### Pre-release review, fixed (1.4.55)

- **Lamps in a small window.** The square shape left the lamp row to the
  packed page, which draws the lamps in a ship, but there is no packed page
  when none of its modules is ticked: a 560x420 window wearing the headline
  and the lamps showed an empty row where MISSILE and PULL UP should be. The
  row now stands down only while a packed page is drawn in a ship; on foot
  the packed page has no lamps and the row draws them. Rendered at 560x420
  both ways; the packed page's own band names PULL UP and MISSILE but not
  GEAR UP, which it shows by the altitude marker turning amber, as on the
  MFD.
- **PULL UP first.** GEAR UP near the ground was put in front of the list,
  ahead of the PULL UP that `flightAlerts` puts first on purpose. It now
  follows it.
- **Cards dropped for room** came back only on a change of shape; the room
  is now measured at every window size, as the settings' "A wider window
  shows them" promised, and a card that no longer fits a smaller window
  goes.
- **Power, all off.** proto3 sends no value for a switch that is off, so a
  ship with every system off sent no power value at all and the card said
  "This ship sends no power switches". The empty power message still
  arrives, and the power-plant lamp in `/api/telemetry`'s `lit` is there
  exactly when it does (`StreamDeckState.Read`); the card goes by that and
  says "Everything is switched off."
- **The link to the app.** The headline, contract and clock come over
  `/api/stream`, which had no error handler: a stream the server refused,
  or a tablet's socket gone quiet in sleep, left them on the last state with
  nothing saying so. A failure, or five seconds without the server's
  one-second beat, now closes the stream and opens a fresh one after 1, 2,
  4, 8 then 15 s, never two at once, and the display says *No link to
  Quantum Wake · reconnecting* with the headline dimmed until a state
  arrives.
- **The window** opens without taking the focus (`ShowActivated = false`),
  since it opens with the app and again when see-through is switched, both
  moments the game may be in front. A missing WebView2 runtime no longer
  ends the app: the window closes, which turns the display off and saves
  it, and the tray says what is missing and links to it, once a run for
  every window. A renderer that dies is reloaded once; one that dies again
  within a minute closes the window.

## Stage 7 (1.4.84): one module, one small window

Nicolas, 2026-12-31: "the cockpit need improvement I think we should think of
adding 3d map quantum travel I also wish it could be transparent I would want
them to be small widget one can have on a second screen either transparent or
not but we should be able to spawn multiple small windows". So the display
becomes a set of widgets. This section is the page; the windows that hold them
are the desktop app's.

- **Address**: `/display.html?widget=<id>` draws one module filling its window
  and nothing else: no settings, no stream, no other module. No `widget`, or
  `widget=full`, is the display of the sections above. `widget=index`, and any
  name nobody knows, is a list of them with links. `&clear=1` is see-through as
  before, `&still=1` stops the motion, `&key=<window>` keeps the map's view per
  window.
- **Widgets** are the modules of stage 6 plus `full` and `map`, in
  `QwDisplay.WIDGETS` with their opening and least sizes. The desktop app
  copies that table, so a number changed in one is changed in the other.
- **Where the code is**: `display-widget.js`, beside `display.js`. A module is
  drawn by the function the whole display draws it with. Only the quantum
  widget and the map have drawings of their own: the whole display's quantum
  module is three lines under the speed.

**Fitting.** `QwDisplay.widgetFit` holds what each needs in the display's unit
for at most two arrangements, side by side and stacked, and wears the one that
comes out larger. The warning lights are slots of one size, so a second lamp
does not resize the first. Anything that spills all the same makes the unit
smaller until the window changes.

**Anything to say?** The window may be hidden while a widget has nothing on
it. `QwDisplay.widgetSays` answers for each, `widgetStep` turns the answers
into up or not, and the page posts `{type:'qw-widget', widget, active}` to
WebView2 when it changes.

| Widget | Up while |
| --- | --- |
| full | always, as it was |
| head | the game is not closed |
| contract | the game says one is tracked |
| flight, protection, gauges, picture | in a ship (gauges and picture on foot too) |
| quantum | lining up, travelling, 8 s after a jump, cooling down; not a drive that is ready or off |
| body | on foot |
| suit | on foot with a verdict on the air outside |
| alerts | a lamp is lit |
| target | a lock is read |
| guns, power | in a ship that sends them |
| map | a system is known, from the game or the logs |

A closed game takes all but `full` down at once. Telemetry that is off or not
coming, a screen reader that is off, the menu and a lost link are *said* first,
in one line, for 20 s (`EXPLAIN_MS`), and then the window may go. Only a widget
that was up says it, or a page just opened: otherwise every loading screen
would bring all of them up to say the same thing. The page does not know
whether it is pinned, so keeping an unpinned window up is the app's part.

A window the app has hidden must go on listening or it could never come back.
Its own timers slow to one a minute, so while hidden, and only with an app to
tell, the beat comes from a worker once a second, and nothing is drawn. Hidden
in a browser it asks for nothing.

**No event stream.** A browser keeps six connections to one address for all
its windows together, so six open streams would leave a seventh window waiting
for ever, and the other six windows' requests with it. A widget asks
`/api/now`, `/api/telemetry` and `/api/live` at the rates in
`QwDisplay.FEEDS`, and only those it draws. The whole display, the MFD frames
and the overlay still hold a stream each.

**See-through.** The ground is gone and what is drawn carries its own: a flat
plate (76%) behind the group, a hard outline on the letters, no blur, and the
dim colours lifted, since they were picked against black. The ship stands on a
disc. The map's plate is its whole window, being hairlines from edge to edge.

**The map** is the Map page's 3D one (`map3d.js`), with the system, where you
are and the jump as it happens. In open space the marker is LAST KNOWN PLACE;
in a jump the ship on the line is you and the marker goes. A place with no
name, or not on the map, draws no line and the words say so. What to draw comes
from `web/map-scene.js`, lifted out of `app.js`, which still has its own copy:
`CockpitWidgetTests` holds the two equal until `app.js` calls it. It looks a
name up in the star map as well as the atlas, so a jump to a gateway has a line
here that the Map page does not draw. The pilot's own turn or zoom is kept per
window; a jump frames itself and then gives that view back. It draws on change
only, at 30 frames a second while a view moves, with no turning by itself.

**Cost**, headless Chrome on this machine's graphics card, the mock streaming,
30 s, CPU of all of Chrome's processes together:

| Page | CPU, 30 s | Share of a core |
| --- | --- | --- |
| Full cockpit, 1280x720, flying | 7.7 s | 26% |
| Picture, flying | 7.4 s | 25% |
| Picture, flying, `still=1` | 0.3 s | 1% |
| Flight, flying | 0.5 s | 2% |
| Flight, nothing changing | 0.3 s | 1% |
| Quantum, in a jump | 0.4 s | 1.5% |
| Map, at a station | 0.3 s | 1% |
| Map, in a jump | 0.7 s | 2% |
| Six widgets (flight, protection, gauges, lights, headline, guns), flying | 1.9 s | 6% |

The picture's motion is nearly the whole cost, of the display as of the
widget. It is the same CSS motion as before, and was not measured until now.
The map loads three.js (about 700 kB); no other widget does, nor the ship
viewer, unless the picture is set to 3D.

Checked:

- `CockpitWidgetTests`: each widget with only its module, the unknown name, up
  or not across a ship, a fight, on foot, a jump, no telemetry and a closed
  game, the 20 s, the fit at five shapes, the quantum card, and the map's
  marker and line.
- Rendered against the bench: every widget at its opening size, at half, as a
  900x90 strip and a 160x480 sliver, and see-through over a striped bright
  picture and over black; the map at a station, in open space, lining up, in a
  jump, with no destination named and arrived. The lock was a stubbed answer:
  the bench has no screen to read.
- The whole display before and after at five sizes in a ship, a fight and on
  foot: the same picture, but for one size whose rasterising varied from load
  to load in the old page as well, with every box in the same place.
- Hidden and shown again with a stand-in for WebView2: a jump beginning while
  hidden was reported, and drawn once shown.

Unverified: everything against the running game; inside a real WebView2 window,
hidden by the app for longer than a few seconds; the look over the game itself;
the map on a system other than Stanton; the pips and a gun list longer than
four.

## Widgets in windows of their own

Nicolas, 2026-12-31: "I would want them to be small widget once can have on a
second screen either transparent or not but we should be able to spawn
multiple small windows rethink that". The display stops being one page in one
window: each widget fills a small window, as many as the pilot wants, each
solid or see-through, on any screen, and the set is saved as a named layout.
The whole display is one of the widgets, *One big cockpit* (*Full cockpit* in
1.4.85). This section is
the shell's half, the windows; the page's half is what `?widget=` draws.

### What was built

- **`DisplayController`** owns the windows, as `MfdController` owns the MFD
  frames. The tray, the dashboard and a window's own handle all ask it, and
  each change goes to the saved layout first and to the windows second, so
  the screen and what a restart brings back cannot differ.
- **A window** shows `/display.html?widget=<id>&key=<window id>`, with
  `&clear=1` when it is see-through (stage 5's mechanism, unchanged). The two
  builds of the window are stage 5's too. Switching between them closes the
  window and makes it again at the same rectangle.
- **The widgets** are one table, `DisplayWidgets.cs`: id, name, default and
  smallest size, as literals so a test can hold it to the page's `WIDGETS`.
  Names and sizes, the smallest included, are the page's own; a test fails
  when the two tables differ.
- **No title bar on a widget**, solid or see-through, pinned or not. On a
  window 90 px high the bar and borders are a third of it, and stacked widgets
  would hide each other's readings behind their bars. *One big cockpit*, solid,
  stays the ordinary window it was: title bar, taskbar, maximise.
- **The handle** (`WidgetHandle`) is a strip with the name, solid/see-through,
  pin and close, and a grip at the lower right corner. It is there while the
  mouse is on an unpinned widget, and for five seconds after one is added or
  unpinned. The strip stands on the widget's top edge, outside it, so no
  reading is covered, except against the top of a monitor, where it comes
  inside. It is a window of its own because an ordinary WebView2 draws over
  anything WPF puts on it. Taking hold of it does not take the game's focus.
- **Snapping**, within 10 px at 100%: to touching neighbours' edges, and to
  the work area of the monitor, while moving or sizing. Alt held turns it off.
  *One big cockpit* snaps the same under its own title bar.
- **Places** are pixels from the monitor's corner, with the monitor's name,
  size and scale. The monitor is found again by the MFD frames' rule
  (`MfdLayout.Locate`: the name while the size still fits, else the one
  monitor of that size). When it is gone the widget is moved whole onto one
  that is there, and its saved place is kept, so it goes back when the monitor
  does. The MFD frames stay off in that case; a widget that is on but nowhere
  to be seen would only read as broken.
- **Only when it has something to show.** The page posts
  `{ type: 'qw-widget', widget, active }`; a window with the option on goes at
  `false` and is back at `true`, in place and without the focus. No message
  counts as active. It is hidden behind WPF's back (`ShowWindow`), because
  WPF's own hiding makes the page `document.hidden`, a hidden page stops
  reading, and then nothing would ever say `true`. Two exceptions: not in the
  middle of a drag, and **unpinning one keeps it in view until the page next
  goes quiet**, or a quantum widget could only be placed during a jump.
- **On top, always**, as the display was. No option: the ordinary second
  screen for this is a spare one, the MFD frames do the same, and Ctrl+Alt+W
  is quicker than a setting.
- **One WebView2 environment** (`SharedWebView`) for these, the overlay and
  the MFD windows. They already shared one browser process, which goes by the
  profile folder; this makes sure none can ask for it with other options and
  be refused. Each window still has a renderer process of its own.
- **A page that will not start or stay up** closes its window but keeps its
  place in the layout, and is tried again when the display is next turned on.
  Said once, however many go together. With none left, the display is off.

### Layouts and settings

`widget-layouts.json`, beside `settings.json` and not in it: it is rewritten
whenever a window is moved, and an older version never opens it. A change is
saved to the layout being worn as it is made; *Save as* copies the windows
under a new name and wears the copy. Up to 24 layouts of 16 windows.

```json
{
  "current": "Second screen",
  "layouts": [
    {
      "name": "Second screen",
      "windows": [
        {
          "id": "w3",
          "widget": "quantum",
          "monitor": "\\\\.\\DISPLAY2",
          "monitorWidth": 1920,
          "monitorHeight": 1080,
          "scale": 1,
          "x": 1000,
          "y": 120,
          "width": 420,
          "height": 180,
          "seeThrough": false,
          "opacity": 90,
          "pinned": true,
          "onlyWhenActive": true
        }
      ]
    }
  ]
}
```

**From 1.4.84:** with no such file, `DisplayOpacity`, `DisplaySeeThrough` and
`display-window.json` become one window, *One big cockpit*, where it was, in a
layout of that name (1.4.85 called it *Cockpit display*, and that name is
brought up to date). This is for a pilot who had the display on, left it
somewhere or set how it looks; anyone else is asked, see *The Cockpit page*. `ShowDisplay` still
says whether anything
shows. Those settings and that file are left as they were for an older
version to find. What does change for that pilot: the pin is remembered over
a restart, and a see-through display has the handle in place of the 24 px bar.

**The last window of a layout is not removed.** Closing it turns the display
off and keeps it, as closing the one window always did, so *Show the
Cockpit* has something to bring back. A widget picked after that opens without
it.

### The tray

```
Show the Cockpit
Cockpit >
   Open the Cockpit page
   One big cockpit / Separate widgets
   Add widget >            the fourteen
   Open now (4) >
      Quantum travel · screen 2, top left, waiting >
         Solid / See-through / Opacity when pinned >
         Pinned / Only when it has something to show / Still
         Close
   Layouts >               the names, Save as…, Delete >
   Pin all / Unpin all, to move them
   Hide all for now        Ctrl+Alt+W
   Close all
```

Built again at each opening from the state the dashboard is given
(`WidgetMenu`), so no tick can go stale. Screens are counted from the left,
since Windows' own numbers move about.

**Ctrl+Alt+W** puts every widget away and brings them back, from anywhere. Put
away, the pages are told they are hidden and stop asking; they are kept, so
they are back at once. Not saved. With the display off it turns it on. If
another app has the keys nothing is said, and the tray shows no shortcut.

### The control API

For the *Cockpit* page in the dashboard. The channel is the one Settings
already uses for the display: the server's endpoints, answered by
the shell in the same process (`DisplayBridge.Widgets`, an `IDisplayWidgets`).
Off this PC every write is refused, as all are (LanGuard). Bodies are JSON.

| Route | Body | Does |
| --- | --- | --- |
| `GET /api/display/widgets` | | The state, below. Under the bare server `available: false` and empty lists |
| `POST /api/display/widgets` | `{ widget, …change }` | Adds one, in a free spot unless placed; turns the display on |
| `POST /api/display/widgets/{id}` | `{ …change }` | Changes one |
| `DELETE /api/display/widgets/{id}` | | Closes one; the last turns the display off and stays |
| `POST /api/display/hide?hidden=true\|false` | | Puts all away for now, or back |
| `POST /api/display/window-layouts/switch` | `{ name }` | Wears a layout; turns the display on |
| `POST /api/display/window-layouts/save` | `{ name }` | Saves the windows under a name and wears it; a name in use is replaced |
| `POST /api/display/window-layouts/delete` | `{ name }` | Deletes one; the worn one hands over to the first left |
| `POST /api/display/window-layouts/starter` | `{ id, monitor?, replace? }` | Lays a ready-made layout on a screen, saves it under its name and wears it; no `monitor` is the one it is meant for |
| `POST /api/display/shape` | `{ shape: "one"\|"separate" }` | One big cockpit, or separate widgets: the arrangement last worn of that kind, else made of the other. Turns the display on |
| `POST /api/display?visible=true\|false` | | As before: all of it on or off. Never on before, it opens separate widgets |
| `POST /api/display/pin?pinned=true\|false` | | As before, and now every window |

Since 1.4.88 a **change** may also carry `cells`, the whole arrangement of a
panel (*Panels*, below); to the first route by itself it opens one.

A **change** is any of `seeThrough`, `opacity` (20 to 100), `pinned`,
`onlyWhenActive`, `still`, `monitor` (a screen's `id`), `x`, `y`, `width`,
`height`. One side given for a widget with an `aspect` brings the other.
What is left out stays as it is. Places are the monitor's own pixels from its
top left corner, and are kept whole on that monitor and no smaller than the
widget's smallest.

Every write answers `200` with the whole state; `400 { message }` for a widget
or monitor that is none, a name that is empty, a layout that is full, or the
only layout there is; `404 { message }` for a window or layout that is not
there; `409 { message }` under the bare server, and `409 { message, taken: true }`
for a starter whose name the pilot has a layout under, without `replace`.
Adding `full` while the widgets are separate is asking for `shape: "one"`.

```json
{
  "available": true, "visible": true, "hidden": false,
  "hotkey": "Ctrl+Alt+W",
  "layout": "Second screen",
  "widgets": [{ "id": "quantum", "name": "Quantum travel", "width": 420, "height": 180, "minWidth": 200, "minHeight": 86, "aspect": null }],
  "windows": [{
    "id": "w3", "widget": "quantum", "name": "Quantum travel",
    "place": "screen 2, top left", "monitor": "\\\\.\\DISPLAY2",
    "x": 1000, "y": 120, "width": 420, "height": 180,
    "seeThrough": false, "opacity": 90, "pinned": true, "onlyWhenActive": true,
    "open": true, "showing": false, "active": false, "displaced": false,
    "still": false, "status": "waiting"
  }],
  "layouts": [{ "name": "Second screen", "current": true, "windows": 4 }],
  "screens": [{ "id": "\\\\.\\DISPLAY2", "number": 2, "x": 3440, "y": 374, "width": 1920, "height": 1080, "primary": false, "scale": 1 }],
  "shape": "separate", "fresh": false,
  "starters": [{
    "id": "deck", "name": "Flight deck", "about": "Speed, the ship…", "screen": "\\\\.\\DISPLAY2", "taken": false,
    "seeThrough": false, "pinned": false, "onlyWhenActive": false,
    "pieces": [{ "widget": "flight", "x": 480, "y": 512, "width": 300, "height": 360 }]
  }]
}
```

`widgets` sizes are CSS pixels; times a screen's `scale` for its own. `hotkey`
is null when another app holds the keys. `status` is the one word the tray and
the page both use: `showing`, `waiting` (for something to show), `put away`,
`closed`. `fresh` is a cockpit that has never been on, with `shape` null and no
layouts; `GET /api/display` carries it too. A starter's `pieces` are where it
would stand on a 1920x1080 monitor, for drawing it small. A window that is `open` and not
`showing` has been put away or is waiting for something to show; `displaced`
is standing in on another monitor. Nothing is pushed: a page asks again.
`/api/display/layouts` is something else, the modules inside the page (stage
6), which is why these are `window-layouts`.

### The solid window's pin

Found while checking this, and fixed. **A pinned solid display never let a
click through**, and its opacity never applied. Windows passes the mouse
through a window only when it is both transparent to it and layered, and the
layered bit would not stay (stage 3). With eight pinned solid windows open,
`WindowFromPoint` gave the page in every one. The cause: WPF answers
`WM_STYLECHANGING` itself and takes the bit out of every style change of a
window it does not draw with per-pixel alpha. A subclass that answers after
WPF puts it back while the window is pinned
(`DisplayNative.LayeredWhilePinned`). Read back after: `0x80800A8`, alpha 229
at 90%, the same five points gave the window beneath, and the gauges at 45%
showed the map behind them with both still drawing.

**The overlay and the MFD frames set the same bits the same way**, and had
the same fault: a pinned overlay on 1.4.83 read `0x80001A8`, an MFD frame
`0x80000A8`, and `WindowFromPoint` gave each of them rather than the window
beneath. Both take the same subclass now. The order matters with it: a window
that has just become layered is not drawn until it has an alpha, so the alpha
is set after the click-through.

### What it costs

The desktop app on a Ryzen 7 9800X3D with three monitors at 100%, pinned
windows on the second, LogSim's flight streaming at 408 m/s, the page's
widgets as they stood on 2026-12-31. Processor time over 12 to 15 s as a share of
**one** core, private memory of the app and all its browser processes, and the
graphics card's 3D engine (Windows' own counter, four one-second samples).
The app alone with the display off: 1.8%, 235 MB.

| Windows | Solid | See-through |
| --- | --- | --- |
| 1 (flight) | 4.5%, 496 MB | 5.1%, 547 MB |
| 4 (flight, gauges, protection, ship) | 35%, 653 MB | 40%, 771 MB |
| 8 (and quantum, headline, guns, power) | 39%, 773 MB, GPU 2.1% | 47%, 1,012 MB, GPU 3.8% |
| 7, the eight without the ship | 13%, 653 MB, GPU 0.1% | 13%, 903 MB, GPU 0.2% |
| Full cockpit, 1280x720 | 26%, 628 MB, GPU 2.3% | 37%, 662 MB, GPU 6.2% |
| 8, put away with Ctrl+Alt+W | | 9%, 1,014 MB, GPU 0.0% |

- **It is the moving ship that costs, not the number of windows.** Its
  streaks and engine glow redraw all the time; that one widget is some 26% of
  a core in the row of eight, solid. Seven others together are 13%.
- **See-through adds to what moves**: 8% of a core over eight small windows,
  against 11 to 15% for the one 1280x720 display over two runs (stage 5
  measured 13%). Seven that
  only change with a reading cost the same either way.
- **Memory is what each window does add**: about 40 MB solid and 65 MB
  see-through.
- So several widgets in one window (*Panels*, 1.4.88) are for the pilot's
  arranging and for the memory, not for the processor. A pilot short of processor time should close *Ship and shields*, or set the
  page to **Still**.
- A window hidden for having nothing to show goes on reading, since it has to
  notice when there is something. Only Ctrl+Alt+W and closing stop that.

Not measured: with the game running, and the 3D map during a jump. At rest it
was 1% of a core.

### Checked

- Tests: `WidgetPlaceTests` (a monitor renumbered, gone, two of one size, one
  at another scale, a window across two; free spots; places in words;
  snapping), `WidgetLayoutsTests` (the file there and back, 1.4.84's settings
  carried over, a damaged file, the settings an older version reads, what
  switching opens, closes, moves and rebuilds, the table),
  `DisplayWidgetEndpointTests` (every route, its refusals, the bare server).
- The app itself, sandboxed (`--data`, port 31391, a fake install, LogSim's
  mock) from 1.4.84's `settings.json` and `display-window.json`: the display
  opened at its 900x506 with the styles it had (`0x40108`). Then eight
  windows with eight widgets; two of them switched from solid to see-through
  at the same rectangles; a hard kill and a restart by the app, every window back; a
  layout switch that moved the window both had and opened the other; a
  window saved on a monitor that is not there opened whole on the main one
  with its saved place kept; the hotkey pressed; the whole display closed
  from its title bar.
- Hiding and coming back, with a stand-in page posting the message every four
  seconds and refusing to post `true` when `document.hidden`: solid and
  see-through both went and came back, one without the option stayed, and the
  foreground window was the same throughout.
- The handle, with a real drag: seven pixels short of a neighbour it met it
  (4040,674 beside 4340), and pulled in past its smallest a 300x260 widget
  stopped at 150x130. The first try lost the end of the drag, because WPF
  raises no move event when the thing under the mouse moves with it; it now
  looks where the mouse is.
- The tray menu's items, built with ten windows in a throwaway program and
  each clicked in code. Not opened by hand from the tray.

### Unverified

- Over the running game, borderless or in exclusive fullscreen (where no
  window shows over it).
- Monitors at different scales. Places are kept in real pixels and sizes
  follow the scale, by tests only: all three here are at 100%. The app is
  system-DPI aware, so a widget on a monitor of another scale should come out
  the right size but softer.
- A monitor really unplugged while widgets are on it.
- By hand: Alt held while dragging, dragging *One big cockpit* by its title bar,
  the three buttons on the handle, and the tray's *Save as* box.

## The Cockpit page

"I cant find the widget I thought that was gonna be the cockpit" (Nicolas,
2026-12-31, with 1.4.85 installed). The widgets could only be reached from the
tray, the dashboard said nothing of them, and turning the display on opened
the one big window as before. Then, the same day: "I think I want the two type
the cockpit and the overlay the cockpit should be the widget and should be
breakable in different one or just one big one".

So there are two things beside or over the game. **The Cockpit** is the ship's
own readings in windows, one big one or a widget each. **The Overlay** is the
dashboard's cards and pages in a panel. No text calls one by the other's name.

### What was built

- **Where**: *Cockpit* in the navigation, between Now and Actions, `#cockpit`.
  Not in a menu: it was looked for and not found once already. Settings keeps
  the switch and a button to the page.
- **Since 1.4.88 the bench leads the page** (*Panels*, below), and the switch
  described next is a ready-made card and two buttons on the big window.
- **One big, or separate** was the first thing on it, two pictures and one
  click. The first time, the one is made of the other where it stands; after
  that each is a layout of its own and the switch goes between them, so
  neither is made over (`lastOne` and `lastSeparate` in `widget-layouts.json`).
- **Breaking apart** (`WidgetSets.Break`): headline on top, contract at its
  right, speed with the jump under it at the left, the ship in the middle,
  protection right, gauges under, lights at the foot. Three drawings, for a
  wide window, a tall one and a strip; the one that covers most of the window
  is fitted into it. It is larger than the window only where a widget would be
  under its smallest size, and always inside the work area. Solid or
  see-through, opacity and pin are the big window's. A widget that stood
  beside the big one stays there. **Gathering** is one window over what the
  widgets cover on the monitor that holds most of them.
- **On your screens**: the monitors as they stand on the desk with the windows
  on them. The list of windows and the controls of the one picked are the
  bench's since 1.4.88. With anything pinned, *Unpin all, to move them* is
  the button that stands out.
- **The gallery** (since 1.4.88 without the desktop app only; with it, the
  widgets stand beside the canvas): the fourteen widgets, name and words from
  `QwDisplay.WIDGETS`, which the dashboard now loads (`display-core.js`), so
  there is no third copy. A click opens one, or finds it when it is out;
  *Open another* is a button of its own.
- **The pictures** are the widgets' own pages with `&example=1`: drawn once
  from example readings, asking for nothing but the map's places. Live ones
  would mostly have said that the game is closed or that there is no jump.
  They load as they come into view and go when the page is left. With the game
  running and the mouse on a card, its live page replaces the picture once it
  has something to show.
- **Layouts**: the pilot's, and four ready-made ones.
- **Without the desktop app, or from a tablet**, the gallery is all there is
  and a card opens a tab. The page says which of the two it is.
- **One timer**, 1.5 s, while the page is up and the tab is visible, since the
  tray, the hotkey and a widget's handle change the windows too.

### Ready-made layouts

`WidgetSets.Starters`, in one drawing each and fitted whole, so what touches in
the drawing touches on the screen. The drawn size is CSS pixels, made smaller
only where the monitor is too small for it.

| Name | Widgets, as drawn | Set | Where |
| --- | --- | --- | --- |
| Flight deck | flight 300x360, ship 360x360 still, protection 300x360, gauges 600x160, lights 360x160 | solid | second monitor, bottom middle |
| Navigation | map 480x480, headline 420x120, quantum 420x180, contract 420x180 | solid | second monitor, middle |
| Over the game | contract 360x120, quantum 360x155, lights 360x104, flight 240x228 | see-through, 90%, pinned, only when active | main monitor: top left, top, top right, bottom right |
| Second screen | headline 1000x136, contract 600x136, flight 380x300, protection 380x256, ship 556x556 still, map 664x556, gauges 640x208, quantum 520x208, lights 440x208 | solid | second monitor, up to twice the size to fill it |

- **The ship opens still** wherever the app puts it, broken apart included:
  about a quarter of a core against 1% (stage 7), and nobody who pressed one
  button for a set asked for that. *Still* is a switch on the window, new here,
  kept in the layout. It is not in *Over the game* at all.
- **The second monitor** is the largest that is not the main one, not the next
  one: that may be the small panel behind the MFD frames.
- **A starter is a layout like any other** once it is on. It never replaces one
  of the same name without asking.
- There is no ready-made layout of the big window: that is the switch.

### The first time

With no `widget-layouts.json`, `ShowDisplay` off, no `display-window.json` and
the look never changed, the display has never been this pilot's
(`WidgetLayouts.First`). No file is written, and turning it on asks: the page
puts *How do you want your Cockpit?* on top, *Separate widgets* suggested; the
tray and Settings open that page; Ctrl+Alt+W says so in a balloon, since a
browser coming up over the game is not what a hotkey is for. Asked over the
API with no question put, it is separate widgets. Everyone else keeps what they
had. A folder 1.4.85 has already run on has a layout in it and counts as that.

### Two things left over

- *Ship and shields* stays square while it is sized: `aspect` is in the shell's
  table too, held to the page's by the same test.
- The tray and the page say the same words, because the shell works them out.

### What the pictures cost

Headless Chrome, the page scrolled to the gallery, LogSim's flight streaming,
the page's header with its moving ships hidden, 15 s each. The game was
running on the same PC, so these are for comparing with each other only.

| Gallery | CPU, share of a core | All of Chrome |
| --- | --- | --- |
| No pictures | 5.5% | 437 MB |
| Fourteen examples | 11% | 462 MB |
| Fourteen live widgets | 18% | 444 MB |

Opening the page and its pictures took 0.7 s of processor time more than
opening it without. The header's ships, which every titled page has, cost
more than all of the pictures: with them the page stood at 30% with no
picture on it, and Points and Stream Deck were no lower.

### Checked

- `CockpitPageTests`: the question and that nothing is turned on before it is
  answered, the switch both ways, every card and what a click sends, each
  control's body, a refusal in the app's words, a starter that would replace a
  layout, the two ways of having no windows here, one timer and its end, and
  that every example has something to show.
- `WidgetSetsTests`: every ready-made layout, and the big window broken apart
  from eight places and shapes, on ten monitors (1366x768 to 3840x2160, at
  100%, 125% and 150%, one upright): inside the work area, no two overlapping,
  none under its smallest size. Gathered, one window over the same place.
- `WidgetLayoutsTests`: who is asked and who keeps their window, going back and
  forth with both arrangements changed on the way and through the file, the
  1.4.85 name. `DisplayWidgetEndpointTests`: the new routes and the 409.
- Rendered at 1700 and 900 wide, clicked through against the real server with
  a stand-in for the shell that used the real layouts and arrangements: the
  question, apart, one big, back, a starter, one that asks first, a tablet and
  the bare server. That is what found the control texts drawn as boxes, by a
  class name the stylesheet already had.

### Unverified

- **The desktop app itself has not been run with any of this**: Star Citizen
  was running on the only PC for all of the work. The controller, the tray and
  the balloon are built, and their arithmetic tested, but no window has been
  broken apart, gathered or laid out by a starter on a real screen.
- Whether *Over the game* keeps clear of the game's own HUD: it was placed by
  leaving the middle free, not against the running game.
- Sizing *Ship and shields* by hand, now that it stays square.
- What `still=1` saves inside WebView2; it was measured in Chrome.

## Panels: a window the pilot builds (1.4.88)

"I think we should use the action page to help define that cockpit overlay ...
we should be able to use that page to build an overlay we like. we keep the
site overlay separate. a bit like the action page we can drag and build. I
think we should be able to grab telemetry widget and play with transparency and
number of windows. we should make this customizable by the user" (Nicolas,
2026-12-31). Until then a window held one widget, or *One big cockpit*, which
arranges itself.

### A window of several

- **A panel** is a window with `widget: "panel"` and `cells`, each
  `{ widget, x, y, w, h }` on a grid of 24 by 24 over the whole window. A share
  of the window and not pixels, so a window sized on the desk takes its widgets
  along. At least 3 by 2, no two overlapping, 48 at most and each thing once:
  two of one would say the same twice, and the page keeps one map and one
  ship's model.
- **A cell may name what this version does not know.** `widget` is a telemetry
  widget's plain id, `key:` and a Stream Deck command's id for a key (1.4.89,
  below), or another id with a word in front, such as `section:`. One nobody
  here knows is kept in the file with its place, can be moved and taken out,
  and is drawn as a box that says it cannot be shown. A panel holding one
  counts as active. Only the id and the place are kept: what such a thing
  needs besides would be a field this version drops.
- **The rules are in two places**, `web/panel-core.js` and `PanelCells.cs`, as
  the widgets' table is, and tests hold the numbers equal and give both the
  same untidy list. What does not fit is moved inside, what cannot be used is
  left out, and a file with one bad cell keeps the rest.
- **In the file**, `cells` is written for a panel only. A file of 1.4.87 loads
  as it was. The other way, 1.4.87 drops a panel as a widget it does not know,
  and writes the file without it at its next change.
- **Cells given to a window of one widget** make it a panel. That is another
  page, so the window is made again, once. After that only the cells change.

### One page for all of them

`display.html?widget=panel&key=<window id>` (`web/display-panel.js`). One
document and one set of requests: each feed is asked for as often as the widget
that needs it most (`QwDisplay.feedsEvery`). The widgets find their parts by
id, and two of them would find each other's, so each has the display's markup
in a shadow root of its own and is drawn by the functions that draw it alone.
It is fitted to its box as it is to a window.

- **What it holds** it asks for at the start, by its key, from
  `GET /api/display/widgets`. After that the desktop app posts
  `{ type: 'qw-cells', cells }` into the page; a browser or a tablet, which
  nobody can tell, asks every 3 s. `&cells=flight.0.0.12.24_map.12.0.12.24` in
  the address fixes them, for a bookmark or a picture.
- **Changing them loads nothing.** A widget that is still there keeps its
  nodes and its place in them; one that goes gives back its WebGL context.
- **Active** while any cell is. Empty counts as active, since a window that
  went away could not be built.
- **The same sentence is said once**: by the largest widget that says it, or
  over the middle when all do. See-through, a widget with nothing to show is
  left out while another has something, so the game shows there.

### The bench

- **The strip** has the windows of the layout that is on, and *New window*.
  The one picked is on the canvas, at its own shape.
- **The canvas is the window's page** with example readings, at the window's
  real size in CSS pixels and scaled as a whole, so letters are as small
  against their boxes as they will be. See-through, something bright and
  something dark stand behind it.
- **Dragged in**, a widget has the size it opens at alone, or the room there
  is; on another it takes the half it is dropped in, which is how a second
  widget gets into a window of one. **Dragged on the canvas**, onto another the
  two change places, as on the Actions page. **By an edge**, neighbours give
  way down to their least. **Off the window**, it is out.
- **Without dragging**: click a widget, click where it goes, or *put it where
  there is room*; arrows move, Shift and arrows size, Delete takes out; buttons
  for all of it. A finger rests 0.3 s before it lifts anything, so the page can
  be scrolled past the canvas; a widget picked already, and an edge, it has at
  once.
- **Saved when let go**, in the layout that is on. *Undo* goes back 40 changes,
  for as long as the page is open. The sums are all in `panel-core.js`.
- **A widget under its own least size** is drawn, outlined, and named as hard
  to read.
- **Beside the canvas** is everything else about the window: background,
  opacity as a slider, pinned, only when it has something to show, still (when the
  ship is in it), screen, duplicate, delete. The old list of windows is gone:
  two places for one setting would be one too many.

### What became of one big or separate

The switch on top of the page is gone. *One big cockpit* does one thing a panel
cannot, changing its readings in a fight, at a landing and on foot, so it
stays, as the first of the ready-made ones. On the bench it says that it
arranges itself and offers to be made into a panel of the same eight readings
(`QwPanel.whole`) or broken into separate windows. The tray, the API and both
remembered arrangements are as they were.

### Keys in a window (1.4.89)

"Cockpit good, it just we need to bring the action button also to it ... I
want us to be able to drag widget button resize them" (Nicolas, 2027-01-01).

- **A key is a cell**, `key:<command id>`, the id being the one
  `/api/streamdeck` gives the command: a deck preset
  (`preset/Flight/gear`) or any action of the game's catalogue. Nothing else
  is stored. Its name, picture, binding and lamp are read when it is drawn, so
  a key rebound in the game is the new key without the window being touched.
- **The shelf beside the canvas** has two sides, *Readings* and *Keys*
  (`renderCockpitKeys`). Keys are shown one deck folder at a time, or by a
  word across every action the game has (`actionsFound`, the Actions page's
  own search). A key is picked up, put down, moved, sized and taken out by the
  same code as a reading; it opens at 112 by 92 pixels (`QwPanel.KEY_SIZE`).
  *All n as a new window* makes a pad of a folder (`QwPanel.pad`): rows of
  equal keys filling a window sized so each is that size.
- **In the window** (`display-panel.js`) a key is one button, not a shadow
  root: it has no parts to keep apart. Its lettering and picture are shares
  of its box (CSS container units), so a key sized on the canvas is sized
  whole, and one at least twice as wide as tall puts the picture beside the
  name. The list is asked for once and every five minutes, the lamps
  (`/api/streamdeck/state`) once a second and not while the page is hidden.
- **A press** is the Actions page's: `POST /api/game/press` with the command's
  action, and a paired tablet's secret when there is one. Only a press that
  did not go is said: two words on the key and the reason in a line at the
  foot of the window, for five seconds.
- **A window with a key in it is always active**, so *Only when it has
  something to show* never hides it, and the readings in it each say their
  own trouble instead of one sentence across the keys.
- **Pinned, such a window is not click-through** (`DisplayWindow.ApplyStyles`,
  `PanelCells.HasKeys`): it is held in place at its opacity and keeps the
  mouse. The no-activate style cannot be used to keep the focus on the game,
  because a WebView2 in a window that cannot activate is given no clicks
  (`NativeWindowStyles.SetClickThrough`).
- **The cost, said on the page:** a click or touch on a window of this PC
  takes the front from the game. A key the game runs itself (`game: true` in
  the list, 5.0's actions) goes through; one that needs the pilot's keyboard
  binding is refused by `WindowsGameKeyboard`, which only types while Star
  Citizen is in front, and the key says so. Those are marked *by your key* on
  the shelf. A tablet leaves the game in front.
- The desktop app names such a window by its count, *3 keys*, when it holds
  no reading: which command a key is, only the page knows.

### Not in it

- A panel does not change with the situation. On foot the ship's widgets say
  *Not in a ship*; vitals have to be given a place of their own, or a window.
- The Actions page is as it was, a tab of its own: its folders that open
  folders, the power pips, the live reading keys and *Your keys* are not
  things a window can hold yet, and its layouts are not Cockpit layouts.
- Handing the front back to the game after a click, so that a key bound to
  the keyboard works from a window on the PC. Not tried: it has to be seen
  with the game running.
- No opacity per widget: it is the window's.
- Building needs the desktop app, on its PC. Without it the page says so.

### Checked

- `CockpitBuilderTests` (the sums, 400 steps of everything in a fixed order
  with nothing overlapping after any, and what a drag, a tap and the keys
  send), `CockpitPanelTests` (boxes, parts, requests, active, sentences,
  changing in place), `PanelCellsTests` (the file there and back, 1.4.87's, bad
  cells, what makes a window again).
- In headless Chrome with real pointer and touch input against the real pages
  and a stand-in for the desktop app's answers: dragged in, onto another,
  swapped, sized, off the window, tapped, by keys, undone; by touch the rest
  and carry, a swipe that only scrolls, an edge.

### Unverified

- **No key in a real Cockpit window has been pressed** (1.4.89). Drawn and
  built in headless Chrome against a copy of a real install's 1,283 commands;
  the press is the Actions page's route, tested against a stand-in. That a
  pinned window with keys takes clicks, and what a click on it does to the
  game's focus, are built and not seen.
- **No window has been opened by the desktop app with any of this.** That the
  app's message reaches the page in WebView2, and that a real window follows
  the canvas without a flash, are built and not seen.
- Over the running game, and what a panel costs there. One page drawing eight
  widgets should cost less memory than eight; it has not been measured.
- The ship's 3D look in a panel: there was no model in the install used.
