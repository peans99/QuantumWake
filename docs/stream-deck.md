# Stream Deck

Settings → Stream Deck (1.2.8, its own tab since 1.2.15) builds a Star Citizen
profile for an Elgato Stream Deck from the game's own keybindings, and ships the
small plugin that presses them. Nothing is sent anywhere: the profile is built
on this PC and handed to the Stream Deck app on this PC.

## Where the keys come from

Every button is one game action, and the key it presses is resolved the same way
the Controls page and voice commands resolve it:

1. **Your rebinding**, from the active `actionmaps.xml` profile, if you changed it.
2. **Nothing**, if you cleared it. A cleared binding stays cleared rather than
   quietly falling back to the default, because the default may now be on
   something else.
3. **The game's default**, from the control catalogue read out of the install.

Only keyboard keys, key chords and mouse buttons can be sent. An action bound
only to a stick or a gamepad is listed with the reason it is unavailable and
cannot be selected. On this install (measured 2026-11-08) that is 511 of the
1,103 actions. Giving one a keyboard key in the game's options and rebuilding
makes it available; offering free chords for them, as voice commands already
do for theirs, is not built yet.

**A rebind in game is followed without rebuilding** (1.4.79). The app looks up
the key each time a deck key is pressed, with the same resolver the MFD and
voice use (`VoiceBinding.Plan`). The key written into the profile is a picture
of it from the day it was built: the hint drawn on the button, which does go
out of date, and what a plugin before 1.2.13.0 presses. Until 1.4.79 the deck
had a resolver of its own as well. Compared over the 1,283 commands of this
install before it went, the two disagreed on two:

- Request Jump, kept in the profile as `mo1_ralt+f9`, a keyboard chord in the
  mouse's column. The deck pressed it, and voice and the MFD said it had no
  key. Now they press it too.
- `toggle_trackview`, whose default is written `]` rather than `rbracket`.

## What a profile contains

- **Two models:** 15 keys (5 × 3) and XL (32 keys, 8 × 4).
- **Folders by category, some inside others.** The home page holds Flight,
  Combat, Ship Systems, Utilities, Mining, Salvage and Ground Vehicle; Power,
  Shields, Doors, Scan and Tractor Beam open from Ship Systems (below). Back
  sits top left on every page, and a category with more commands than fit gets
  More at the bottom right. Shields, Power and Doors are laid out by where
  their keys act rather than in list order (below).
- **144 preset commands in 13 categories:** Flight 11, Combat 13, Ship Systems 4,
  Power 12, Shields 7, Doors 6, Scan 11, Tractor Beam 10, Utilities 13,
  Mining 15, Salvage 15, Ground Vehicle 14, Extended 13 (G-Safe, ESP, Speed
  Limiter and Proximity Assist joined it in 1.2.83, so they can carry lamps). The first 97 were transcribed from the
  original D:\claude\streamdeck generator into `integrations/streamdeck/presets.json`,
  each tied to one action-map id; all 144 name an action this install's game
  defines. Extended is off by default, so a first profile offers 131 commands in
  12 folders, 7 of them on the first page, less any your bindings cannot reach (below). Any of the game's
  other actions can be added from "All game commands".
- **The game as its application.** The profile names `Bin64\StarCitizen.exe`
  from the selected install, so Stream Deck switches to it when the game is in
  front.

The two mining-power presets turn the mouse wheel the game uses for laser power
into separate up and down pulses, and only while that axis is still bound to the
wheel.

## Operator and master modes

Each mode key sits in the folder where it is used: NAV, SCM, Quantum Mode
and Quantum Jump in Flight, Guns and Missiles in Combat, Scan in Mining, Salvage and its own Scan
folder. Mining and Salvage also carry **Next Mode**, the industrial cycle.

4.10.3 left most of these without a key. On this install's bindings only four
mode actions have one: the industrial cycle (M), Scan (V), the master-mode
cycle (B, held) and Next Operator Mode (middle mouse). Mining Mode, Salvage
Mode, NAV, SCM, Quantum, Guns and Missiles are all unbound, so the page shows
those seven greyed with the reason until they are bound in game; that is why
Next Mode is beside Mining Mode and Salvage Mode rather than instead of them.

The Tractor Beam folder holds the hand tractor beam (pull in, push out,
rotate, detach, throw) and the ship tractor's distance. Most of them are on the
mouse wheel, so Pull In and Ship Beam In send the same wheel turn: which one
it moves depends on what you are holding, as it would with the wheel itself.

## Shields

The Shields folder (1.2.68) holds the six shield faces, Front, Back, Left,
Right, Top and Bottom, and Reset: the game's "Shield raise level" actions under
Vehicles - Shields and Countermeasures. They sit beside Power rather than inside
it, because Power's keys are the engineering pips (SHD +/−/MAX), which move
power into the shield, not round it.

Neither 4.10.3 nor the 5.0 PTU gives any of the seven a default key, and this
install's own bindings leave them unbound too, so the page shows all seven
greyed with the reason until they are bound in game (Options → Keybindings →
Vehicles - Shields and Countermeasures). The key appears on the deck the next
time the profile is built. What a face press does to a given shield generator
has not been seen in a log or on screen here; the folder sends the key and
nothing more.

## Laid-out folders (1.2.115)

Every page used to fill in list order, left to right. For most folders that
is fine, but the six shield faces came out as a row with nothing to say which
side of the ship each one was, and Nicolas found the deck "not very
intuitive" for it. `integrations/streamdeck/layouts.json` now gives Shields
and Power a grid per model:

```
Shields, 15 keys                         Power, 15 keys
Back    .      Front   .      Top        Back   WPN +   ENG +   SHD +   Power +
.       Left   Reset   Right  .          Reset  WPN MAX ENG MAX SHD MAX Power All
Sh.Pwr  .      Back    .      Bottom     .      WPN −   ENG −   SHD −   Power −
```

The XL puts the same shapes in the middle of its 8 × 4 and adds a row of
Weapon Power, Engines and Shield Power under the pip columns. The blank keys
are deliberate: pulling the next key forward into a gap would break the shape.
A cell may name a preset from another folder (Shield Power lives in Ship Systems),
which then appears in both when it is picked, and in neither layout when it
is not.

The rule the builder and the preview share (`LayoutFor` / `deckLayoutCells`):
the grid is used only when every key picked for that folder has a place in
it. A key added from *All game commands* only joins a laid-out folder when it
presses one of that folder's own actions, and then the page swaps it for the
preset (below); if a stranger ever did land there, the folder falls back to a
list rather than drop it. A test holds each grid to the
device's size, Back at top left, and every preset of the folder placed once.

Each face key has its own glyph, the ship seen from above with the face it
raises drawn heavy (side on for Top and Bottom), and each pip column its own
colour: weapons `#ffa08b`, engines `#f4cd65`, shields `#7fe3d8`.

### Doors (1.2.117)

The *Doors* folder puts the toggles in the middle column (Doors over Door
Locks) with the two ways either side: Open and Unlock on the left, Close and
Lock on the right. On this install (2026-12-04) the toggle is RAlt+F1, open
RCtrl+Numpad 8, close RCtrl+Numpad 9 and the lock toggle RAlt+F8; Lock All
and Unlock All have no key, which is what the next section is for.

### Jump and docking (1.2.133)

*Request Jump* and *Dock / Undock* fill the last two keys of Flight, beside
Request Landing, so on a 15-key deck the folder is still one page. Each is
one game action: `v_toggle_jump_request` (Jump Drive - Request Jump) is the
key that opens a jump point once you are at it, and
`v_toggle_docking_request` is the docking key, whose own labels in the
5.0 PTU strings are *Docking (Initiate)*, *(Cancel)* and *(Undock)*. There is
no separate undock action in 4.10.3 or on the 5.0 PTU, so undocking a
command module or a snub is that same key. Both actions are `tap` in
`defaultProfile.xml`, so both keys tap. On 4.10.3 Request Jump has no default
key (it was `mouse1` in 4.10.193); on this install it is RAlt+F9, and where
it has none the page offers one as below. The 5.0 strings also carry
*Jump Drive - Engage Jump*, which no installed build here defines as an
action yet, so it is not offered.

### Commands with no key (1.2.117)

A deck key presses a keyboard key, so a command with none is a dead button.
The page lists the ones in the folders the pilot picked, asks
`/api/mfd/free-keys?source=deck` for a free chord each (the same finder MFD
setup uses, in the same pass as the Cougars' so two offers never share one),
and binds them on a second, confirming click through `/api/controls/bindings`,
named `quantumwake-deck`. A command outside the picked folders gets a *Give it
a key* button, which adds it to the same list. Once bound, the command is
ticked, since it was asked for to be on the deck.

**A folder with no key at all can be ticked (1.3.70).** The 1.3.64 match let the
door keys be found, but they still could not be mapped. The folder tick
counted only keys with a binding, so Doors (0 of 6) was greyed out, and the
offer covers only ticked folders. The doors were never offered keys. The
import file the game loaded at 21:49 on 18 Dec held 190 actions and no door,
so the pilot's reload in the game changed nothing. Such a folder now reads
"no keys", and ticking it asks for free keys for all of its keys. They join
the deck once bound.

**How to load them, on the page (1.3.70).** With the game running, keys are
written to `layout_quantumwake-deck_exported.xml`, and only the console loads
it. Until a refresh, the page keeps four steps under the offer:
- open the console with `~`;
- type `pp_rebindkeys layout_quantumwake-deck_exported.xml`, with a button to
  copy it;
- wait for "… loaded. Enjoy!";
- *Refresh bindings*, then install the profile again.

The same command used to be one line in the note after the click.

## Arranging folders by hand (1.2.127)

Every other folder used to fill in the order its keys came, which put
*Toggle Mining Operator Mode* and *Set Mining Operator Mode* five keys apart
in a row of look-alikes. Two things changed:

- **Families stand in a column.** Keys whose labels differ only by their verb
  (Toggle/Set, Increase/Decrease, Next/Previous, Open/Close, Lock/Unlock and
  the like) are stacked, the first verb above the second. A folder with no
  such pair still fills row by row, as before. The laid-out folders above keep
  their own shape.
- **Drag to move.** In Settings → Stream Deck → Profile preview, a key or a
  folder can be dragged onto another cell: onto a key they swap, onto a gap it
  moves, onto *More* it goes to the next page's first free cell, and onto a
  later page's *Back* to the previous page. Back and More stay where the app
  puts them. *Arrange for me* puts the folder back.

The arrangement is kept per model with the rest of the choice, and the export
sends the pages the preview shows, so the deck matches it key for key. The
server checks them first: pages that would lose a picked key, or put one on
Back or More, are ignored and the folder is laid out as before rather than
coming out short.

Since 1.2.129 a command can also be dragged from the list straight onto a
cell: it is ticked and placed there, and a key already in that cell moves to
the first free one. The preview turns to the command's folder as the drag
starts, because a key can only go in its own folder. On the deck's first
page, or on Ship Systems for one of its folders, a command whose folder is new
places the folder. A key dragged from the preview back onto the list comes
off the deck. A key unticked later leaves its gap; one ticked later takes
the first free cell.

## Folders inside folders (1.2.144)

Twelve categories side by side made the first page of a 15-key deck a wall of
folders, and several held little: Doors 6, Shields 7. Picks from *All game
commands* made it worse, one folder per game category, so Nicolas's deck had
14 folders on its first page, two of them with two keys each: "Cockpit" (Lock
and Unlock All Doors) and "Seats and Operator Modes" (Set Guns and Set Missile
Mode), all four already presets in Doors and Combat.

- **Ship Systems** holds Power All, Engines, Shield Power and Weapon Power,
  which left Flight, and opens Power, Shields, Doors, Scan and Tractor Beam.
  `integrations/streamdeck/folders.json` names each child's parent. Flight
  took Quantum Jump from what was *Ship & Utilities*, now *Utilities*, so
  Quantum Mode and Quantum Jump share a page. Preset ids did not change, so a
  remembered choice keeps every key.
- **A parent steps aside when it would hold one folder.** It is on the deck
  when it has keys of its own or two of its children are picked; otherwise
  the one child stands on the first page. `StreamDeckProfiles.Tree` and
  `deckTree` follow the same rule, so the preview is the deck.
- **Catalogue picks join a preset folder** (`FolderFor`): the preset that
  presses the same action; else, in the same action map, the folder whose
  action name shares the longest start (Transform Deploy goes beside Wings /
  Config in Utilities), more presets from the map breaking a tie; else, from
  a map no preset uses, a preset with the same action name. Laid-out folders
  and Extended take only their own actions. A pick nothing resembles keeps a
  folder named for its category, as before. On this install 497 of 1,104
  catalogue commands find a preset folder; all 11 of Nicolas's picks did.
- **A pick a preset already presses becomes the preset** when the choice is
  read: the same key under the shorter label, and not twice.
- Presets come ahead of catalogue picks in every folder and on the first page,
  so Flight still leads and a borrowed key goes after the folder's own.

Against Nicolas's own choice and bindings the 15-key deck went from 14 folders
on the first page to 8 (the seven above and Extended, which he picked).

## Holds and taps

A button behaves like the key it stands for: it goes down when the button goes
down and up when the button comes up. **Touches are never stretched to the
hold threshold.** Self destruct's half-second hold is its safety catch, and 11
actions (Decoy among them) do one thing on a tap and another on a hold, so a
button that held every press for the threshold would turn every tap into the
hold action.

What the page does instead is say so. Each command reads the game's own
activation rule — the same rules voice commands use — and shows "Hold 0.5 s
before it fires", "Tap, or hold 0.25 s for its hold action" or "Hold the
button". On this install 92 actions need a hold and 12 fire on a double or
triple tap.

## The plugin

Profiles use the **Star Citizen Commands** plugin
(`com.nlebel.starcitizen`), bundled with the app and offered as a download on
the page. Open in Stream Deck installs it the first time; click it again after
installing to import the profile.

- **Windows, Stream Deck 7.1 or later.**
- **Quantum Wake presses the keys** (1.2.13.0), so it has to be running. With
  it closed a key shows ✕ APP CLOSED and presses nothing. Before, the plugin
  had a keyboard sender of its own and pressed on without the app, with the key
  from the day the profile was built.
- **Only into the game.** A key goes down only while Star Citizen is the window
  in front. The plugin's *Only send when focused* switch went with its sender:
  the app has never pressed a key into any other window.
- **Physical key positions.** Keys are sent as scan codes, so an AZERTY or other
  layout presses the key in the place the game expects. *Typed letter on my
  layout*, in any key's settings, still turns that round.
- **The same privilege as the game.** Windows will not let a normal process send
  input to an elevated one; run Quantum Wake and Star Citizen at the same level.

The plugin's version is held in two places, its `manifest.json` and
`StreamDeckProfiles.PluginVersion`. Stream Deck installs the bundled copy only
when it is newer than the one in place, and a test fails if the packed installer
differs from its source.

### How a key is held (1.4.79)

One pipeline, `GamePress`, takes every press: where the pilot is, what the game
is already doing, the game's own action, then the key. The surfaces differ only
in what they ask of it (`PressAs`):

| | Follows on foot / driving | Skips what is already so | The hold | The key |
|---|---|---|---|---|
| Voice | yes | yes | the action's own | pressed whole |
| MFD, Actions page | no | no | the action's own | pressed whole |
| Stream Deck | no (Follow Me picks its own) | no | the finger's | down and up with the finger |

Only voice looks first. "Gear down" names a result; a button names a switch, and
a pilot who presses a switch twice means it twice.

A deck key held under a finger is two requests to `/api/streamdeck/press`: one
as the finger goes down, one (`phase: "up"`) as it lifts. In between the plugin
says `held` every 400 ms. **A key nobody speaks for is let go after 1.5 s**
(`HeldKeys`), so a plugin that dies or a request that is lost cannot leave a
throttle stuck open; there is no limit on how long a finger may stay. Closing
the app lets every key go. What nothing covers is the app being killed with a
key down.

Touches are still never stretched: a key comes up when the finger does, after
60 ms at the least, or after the fixed hold the key was given. Measured on
loopback on this PC, 2026-12-31, 100 presses against the bench: a round trip is
0.65 ms (median; 2.1 ms at the 95th percentile), and down and up, with the
bench's own hop inside them, 1.5 and 2.0 ms. The key goes down no later than it
did, since the plugin already asked the app before each press. A chord's
modifier now leads its key by 30 ms, as everywhere else in the app; the plugin's
own figure was 25.

**Old and new together**, each run with the real plugin code against a real
server on the bench:

| Plugin | App | A key the game runs | Any other key |
|---|---|---|---|
| 1.2.13.0 | 1.4.79 | game | the app presses it, as bound now |
| older | 1.4.79 | game | the plugin presses the one in the profile, as before |
| 1.2.13.0 | older | game | ✕ UPDATE APP; nothing is pressed |

The profile makes no difference to any of it. One built before keys carried
their action (1.3.54), and a key placed by hand from the plugin's own list, send
the key that is written on them. A key typed into a button's own settings is
sent as typed (`ownKey`); one typed there under an older plugin looks like any
built key, and is now looked up instead. `keyOverride` and the answer `key` stay
for the older plugin, and can go once none is left.

### One list of commands (1.4.80)

Every action the app presses is an entry in
`src/Quantumwake.Core/Controls/commands.json`: its id where the game keeps it
now, the action maps it was in before, and its button on the MFD when it has one.
All 173 were checked against build 5.0.205's own list of 1,096 on this install.

| List | How it follows |
|---|---|
| The MFD's 58 game buttons, `web/mfd-core.js` | written there by `node tools/sync-commands.mjs`; the page carries them, so a tablet's soft keys are never blank while it waits for the app |
| What the MFD's pages need a key for, `AppKeys.MfdActions` | read from the entries that name a page |
| `presets.json`, `sections.json`, the Follow Me situations, voice, the plugin's `data/commands.js` | name an entry; `CommandCatalogueTests` fails on one that does not exist or has moved |

The six door actions moved from `spaceship_general` to `seat_general` in 5.0.
The deck and the lamps had been told; voice, the MFD and Keyboard & mouse had
not, and offered to bind their keys under the map the game no longer reads. A
deck or an MFD button saved with the old name is still lit and still pressed.

A key placed by hand from the plugin's list now carries its action too, so it
runs through the game and follows a rebind. On this build's defaults M is the
industrial cycle, so that list's Mining Mode and Salvage Mode are that action.

Which telemetry value shows what an action did is one table as well,
`ActionStates`: lamps read it, voice asks it whether the gear is already down, and
the test bench reads it backwards to move its ship.

## Presses through the game (1.3.54)

Star Citizen 5.0 runs some actions for an application through its own call
(`TriggerGameAction`, docs/telemetry.md), whatever the pilot's bindings and
with the game in the background. Since 1.3.54 every press - a deck key, a
voice command, an MFD button - asks the game first, through one route
(`GameRoute`), and presses the key exactly as before only when the game
cannot run the action.

**When the game is asked.** All of these, else the key:

- game telemetry is on in Settings and the stream is live. A closed game is
  never dialled: Windows takes about two seconds to refuse a connect to a
  closed loopback port, and the key would wait behind it;
- the game's list of actions has been read for the installed build. A press
  that finds it missing or from before a patch reads it again in the
  background (at most once a minute), so that press goes by key and the next
  by the game;
- the action is on that list, in its own action map, or by name alone when
  only one entry has that name;
- the hold works out. A press that needs a hold (self destruct's half
  second, shields to max) goes to the game with `hold_ms` only when the game
  says the action is holdable. Otherwise the key keeps it: the hold is what
  the action means, and for self destruct it is the safety catch.

**What each answer does.**

| The game says | The press |
|---|---|
| OK | done; no key |
| MAP_INACTIVE, FILTERED, RATE_LIMITED | stops, with the game's reason: the key would only do what else it does where the pilot is, a menu is open, or it is too soon |
| a second press within 150 ms | stops: the first went |
| UNKNOWN_ACTION | the key, and the list is read again |
| FAILED, HOLD_NOT_ALLOWED, no answer within a second, nothing listening | the key |

**The deck.** A key built by 1.3.54 carries its action and `pressUrl`, the
app's `/api/streamdeck/press` on the port the deck page came in on. The
plugin (1.2.5.0) posts the action with the key's fixed hold and tap setting;
the app answers `game` (done, or the game's no, shown on the key) or, from
1.4.79, `app`: it pressed the pilot's key, or says why not. A plugin older than
1.2.13.0 is answered `key` and presses its own. The game's route needs no
focus. Three deck rules on top of the shared ones:

- a tap key asks for no hold, and a key with a fixed hold asks for that hold
  (or the action's own, if longer);
- a key with no fixed hold on an action that waits for a held key stays on
  the keyboard. The plugin mirrors the finger there (1.2.9), so a brushed
  key does not fire self destruct; the game's call takes one hold, fixed
  when it is sent, and cannot;
- a command with no key at all, that the game runs, is no longer greyed: the
  page shows it as GAME, and the free-key finder leaves it out. Pressed when
  the game cannot run it, its key alerts and presses nothing. Before that
  rule a blank key fell back to the placeholder command's key, which is
  Flight Ready's.

The page shows the route beside each command: GAME, the key, or both. With the
app closed the plugin finds out within 250 ms and says so on the key.

Keys from older profiles carry no action, so they cannot go through the game;
build the profile again to route them. *Open in Stream Deck* offers
the plugin update first, since a key with no key of its own needs 1.2.5.0.

**Checked** against the stand-in game (LogSim `--telemetry-mock`) and a
scratch server, by loading the real `plugin.js` in Node with the Stream Deck
SDK and the key sender stubbed:

- gear ran in the game with Star Citizen not in front, and no key was typed;
- ping with a 300 ms fixed hold reached the game as `hold_ms` 300;
- self destruct, not on the list, alerted with the game not in front and
  pressed Backspace with it in front, as before;
- a game-only key the game could not run alerted and pressed nothing;
- with the app closed the key was pressed after 62 ms;
- the first press before any list went by key and read the list; the next
  went to the game;
- a press posted with another site's Origin was refused (403).

The real list, and what the game answers with Game Telemetry Actions off,
are still to be seen in a 5.0 session.

### Keys the game no longer needs (1.4.3)

Pressing through the game made the keyboard a fallback, but the deck page went
on handing out chords as if it were not, and nothing took back the ones handed
out before. One install held 44 bindings on the app's chord pool on 19 Dec,
every first-round chord, among them gear, scan, quantum, the power and shield
faces and the tractor beam. A command the game runs needs none of them, and a
command it cannot run is short of them. So the keyboard is now for what the
game cannot do:

- **The list is read without a press.** `GameListWatch` looks every five
  seconds; while the stream is live and the kept list is missing or from
  another build, it asks once a minute at most. Before, only a press read it.
  That install had never pressed anything with the stream up, so it held no
  list at all, and every command looked as if it needed a key. Checked against
  the stand-in game: the list landed about ten seconds after the stream came up.
- **The page holds the offer back** while telemetry is on and the list is
  unknown. "Star Citizen may run some of these itself" goes before the free-key
  offer. The offer stays, for a game with actions off.
- **Pressed by the game**, a card at the top of the page, counts the deck's
  commands the game runs and the ones still on a key. It offers to take off
  the app's own chords on actions the game runs, and keeps each one taken off
  (`controls/game-runs-keys.json`) to give back. Writes go the way every
  binding change does: into the profile with a backup while the game is
  closed, as `layout_quantumwake-game-runs_exported.xml` while it runs. Giving
  back uses `Alongside`, so a key the pilot set since stays.

Which keys qualify (`GameRunsKeys.Find`):

- **on the app's pool only** (RCtrl or RAlt with the numpad, F-keys and the
  navigation block, RShift with F-keys). The game's defaults never use those
  chords, so a key there was handed out by the app or, rarely, typed by the
  pilot. The card lists each one before the confirming click;
- **tapped actions only.** One that waits for a held key keeps its key: a
  deck key with no fixed hold mirrors the finger on the keyboard, which is
  self destruct's safety catch. Against the real catalogue, Engage Quantum
  Drive (Hold) kept RAlt + F5 when the list said it was not holdable;
- **on the game's list for this build**, in its own action map.

**The list is not the switch** (1.4.21). The first real 5.0 list, read on
2026-12-19 from build 5.0.205.33738, holds 191 actions, 5 of them holdable,
and every door action (`v_open_all_doors`, `v_close_all_doors`,
`v_toggle_all_doors`, `v_lock_all_doors`, `v_unlock_all_doors`,
`v_toggle_all_doorlocks` and the port locks). The game sent it with no actions
line in user.cfg and before it had run a single press. Until 1.4.21 the pages
took the list at its word: the free-key finder offered the doors no key, the
deck marked them GAME, and a door button was left with neither a key nor a
game that would run it. Nicolas: "still can't map the door".

Now a listed command counts as run by the game only once the game has run a
press for the app on the installed build (`GameRoute.Runs`). Until then it is
"the game can run this once Game Telemetry Actions is on": a press still asks
the game first, but the free-key finder offers it a key, voice and the MFD
count it as needing one, and on the deck page a door with no key says both
ways out and has *Give it a key* beside *Or let the game run it*, which leads
to this card's *Add the line*. A key given in the meantime is one of the app's
chords on an action the game runs, so once the proof lands this card finds it
and offers to take it off.

Of his 44 keyboard bindings on the app's chord pool, the real list covers 26.
The 18 it does not are the six shield-raise actions and the shield reset,
missile mode, toggle guns mode, toggle quantum mode, the mining fire and
throttle, and the six hand-tractor actions: those keep their keys whatever the
game's switch says.

Nothing is offered until the game has run an action for the app on the
installed build (`TelemetryActionService.Proof`). The list alone does not show
that Game Telemetry Actions is on. The game's Options can switch it on without
touching user.cfg, so the user.cfg line cannot show it either. Until then the
card names the next step: telemetry on, the actions line, start the game,
press any key once.

Since 1.4.33 the option is read as well as the line
(`TelemetryUserCfg.ActionsAllowedBy`). The game saves it in the profile,
`user\client\0\Profiles\default\attributes.xml`, as
`GameTelemetryTriggerActions`. On 2026-12-20 the pilot's user.cfg had only the
two telemetry lines, that attribute was 1, and the game had run 8 presses, yet
the card and Settings offered the line to add. Checked against that install
after the change: the card reports the switch on and offers 25 keys to take
off, and Settings says "allowed in the game's own options". A line in user.cfg
is believed either way; which the game keeps when the two disagree has not
been tested, so an explicit `= 0` there reads as off.

Checked against the stand-in game and the real install's profile and
catalogue, read only:
- no list → read unasked;
- "has not run a press… user.cfg does not let it";
- one trigger answered OK → ready;
- with three of the 44 actions added to a scratch copy of the list, Landing
  System (Deploy) on RCtrl + Numpad 0 and Activate Scanning on
  RCtrl + Numpad . were offered, and quantum was not.

Which of the 44 the real game runs waits for a session with actions on.

## Live keys (1.3.55)

A live key shows a reading from the game's telemetry instead of a command:
speed, fuel, shields, the quantum drive's ETA, the tracked mission. It is
the plugin's second action, **SC Live**, and there are 29 readings
(`StreamDeckLive.Items`; the plugin's `data/live.js` is held to that list by a
test). The app works out what each shows from the latest frame and sends it
ready to draw in `/api/streamdeck/state` under `live`. The plugin only
draws, so a reading means the same on the deck, the MFD and the dashboard.

**Where they come from.** Ticking the *Live* folder on the Stream Deck page.
It starts unticked, and stays unticked for a saved choice from before 1.3.55,
like *Extended*: 29 keys of readings should not appear on someone's deck
uninvited. The preview draws each with the same code as the key, on a
made-up ship (`GET /api/streamdeck/live`). A key dragged in by hand from the
Stream Deck app's list picks its reading in the key's settings.

**Tape (1.3.73).** The fifth style for a numeric reading, after number, bar,
ring and graph. The reading is drawn large, with a scale under it that
slides beneath a fixed caret, like an aircraft's speed or heading tape.
- **Scale:** majors fall on a 1-2-5 step near half the value, with five
  minors to each.
- **Degrees:** a reading ending in a degree sign is a compass. Its majors
  are 30 degrees apart, and it wraps through north (330, 0, 30), never
  showing 360.
- **Defaults:** Heading is built as a tape. A ring around a compass heading
  said little, since north and south both looked half full. Any other gauge
  can be set to tape in the key's settings.
- **Without a number:** a reading with no number falls back to the number
  style.

**Six folders under Live (1.3.65).** One folder of 33 keys was three pages
of More on a 15-key deck, "a mess of button" (Nicolas, 2026-12-18). Each key
now has a folder (`StreamDeckLive.Folders`; a test holds every key to having
one): Live Flight 8, Live Fuel & Hull 6, Live Power 4, Live Combat 3, Live Pilot
6, Live Session 6. Each fits one page beside Back. They open from Live through
`folders.json`, the same as Power and Doors from Ship Systems, so one folder
picked alone stands on the first page. All six are opt-in, as Live was.

| Kind | Readings | Styles |
|---|---|---|
| Flight | speed, altitude, radar altitude, vertical speed, heading, g-force | number, bar, ring, graph |
| Ship | hydrogen, quantum fuel, boost, shields, hull, decoys, noise | as above |
| Status | shields, hull, hydrogen and quantum fuel as four bars | bars |
| Warnings | the ten annunciator lamps, in the game's order | lamps |
| Text | master mode, quantum drive, tracked mission, location, pilot, game | text |
| Pilot | health, oxygen, food, water, heart rate, balance | number, bar, ring, graph |
| Game | fps, ping | number, graph |

Low and critical are the MFD's: amber below the watch level, red below half
of it (hull and shields .5, fuel .2 since 1.4.74, boost .2 since 1.4.76, health .75,
oxygen .5, food and water .3). A share the game sends above 1 is shown as sent rather than
as a percentage, as on the MFD. A reading the frame does not carry shows a
dash, never a zero. The mission is kept per contract `revision`, so a frame
that leaves the details out does not blank the key.

Location says "Open space" with the system under it when the game names only
the system (1.4.76), as Now does. Plugin **1.2.12.0** changed the boost key's
description and nothing else.

**States.**

| State | When | The key |
|---|---|---|
| live | a frame up to 2 s old (5 s until 1.4.74), as on every other surface | the reading |
| stale | older, while the game is still connected (a menu, a load, a stall), for up to a minute | the last reading greyed, with STALE |
| offline | telemetry off, no frame yet, the game gone, the reading over a minute old, or the app not answering | OFFLINE |

Plus a red wash on every live key while the pilot is dead or downed: health
at nothing (only with the max beside it, so a message with neither figure is
not read as a zero), or a downed event not yet followed by a revive.

Reconnecting is offline, not stale: with the game closed the link goes
through *connecting* every few seconds, and counting it made the keys flicker
between the two. Measured against the telemetry mock: 24 readings live
in flight, the same 24 STALE once frames stopped, and OFFLINE on every key
within four seconds of the mock being killed.

**Pressing one.** A live key built from the deck page with an action presses
it as a command key would: through the game first, then its key (radar
altitude toggles the landing system, shields toggles shield power, decoys and
noise launch them, mode cycles the master mode, quantum engages the drive).
Without an action a press does nothing. It never falls back to another
command's key, as a blank command key would to Flight Ready's. Telemetry
only ever redraws a key; a press is always the pilot's.

**The plugin (1.2.6.0)** polls the same `stateUrl` as lit keys, every 450
ms while a live or lit key is on screen (every 5 s while the app does not
answer, with the keys OFFLINE), and keeps the last 40 readings of each key
itself for the graph style - about 18 seconds.

### Power pips (1.3.56)

The game's telemetry says whether each system has power, never how many
pips it has. Since 1.3.56 the deck shows the count anyway, read off the
ship's own POWER MANAGEMENT screen through the corners the pilot marked in
Log → Read from the game - the reading the MFD's POWER page has shown since
1.3.53 ([mfd-mode.md](mfd-mode.md#pips-off-the-games-power-screen-1353)),
and the same one exception to "telemetry only", asked for by Nicolas.

**One reader.** The screen is read in one place, `LiveScreenService`, at most
every 0.9 s while the game is in front. The deck is handed its last answer
in `/api/streamdeck/state` and never reads the screen itself; nor does the
plugin. A test holds `StreamDeckPips` to taking nothing but that answer, so
adding pip keys cannot start a second capture.

- **The pip keys already on a deck** - Weapons, Engines and Shields Increase,
  Decrease and Max - show the system's count, "3/6", while the reading is
  under five seconds old. Telemetry's OFF on a system with no power wins
  over the count. A plugin from before 1.2.7.0 shows the count only while
  telemetry is live too.
- **Four more live keys** in the Live folder, 33 in all: Weapon, Thruster
  and Shield pips, and Power. They are drawn the way the game's screen
  draws them, so the deck reads like the cockpit, as the Shields folder
  was laid out for the same reason. A pip key is a column, a box for each
  pip it has room for, lit from the bottom up. It wears its system's colour
  from the Power folder (weapons `#ffa08b`, engines `#f4cd65`, shields
  `#7fe3d8`, held to `appearance.json` by a test), so it matches that
  column's + and − keys, and pressing it adds a pip. Power stands every
  column side by side in the same colours, with OUTPUT in the title.
- **The Power folder's layout is unchanged**: it was already the screen's
  order, WPN, ENG, SHD left to right with + over MAX over −. With the count
  on each of those keys, each column of the deck reads as the game's column.

They go live, stale and offline on the screen reading's own age (five
seconds, a minute), not telemetry's, so they work with telemetry off. An
offline one says what to do: MARK SCREEN when this ship has no mark, NOT
READ when it has one and nothing was read in the last minute - the game
not in front, the power page not up, or the head moved off the mark.
Everything the MFD page cannot tell (docs/mfd-mode.md), the keys cannot
either: an unpowered system at either end of the screen is not placed, so a
ship with weapons off reads its thrusters as WPN.

## Follow Me (1.3.71)

A folder whose keys change with what the pilot is doing. It is StarDeck's
self-switching pages, built the only way a generated profile allows.

**Why keys and not pages.** The Stream Deck SDK's `switchToProfile` reaches
only profiles shipped inside the plugin. Its own note: "cannot access
user-defined profiles". StarDeck ships fixed profiles, so it can switch.
Ours is built per pilot, and to the Stream Deck that is a user profile. A
second way was weighed and dropped: repacking the plugin with each pilot's
profiles inside it. Every deck change would mean reinstalling the plugin.
So Follow Me is a folder of *SC Situation* keys (plugin 1.2.9.0), one per
cell but Back: 14 on a 15-key deck, 31 on an XL. It leads the first page.
The pilot opens it once and leaves it open.

**The situation**, read from the frame in this order
(`StreamDeckSituation.Of`):

| Reading | Situation | Tag |
|---|---|---|
| `actor.state.locomotion` ON_FOOT or EVA | On foot | FOOT |
| `operator_mode` MINING / SALVAGE / SCANNING | Mining / Salvage / Scanning | MINE / SALV / SCAN |
| `operator_mode` COMBAT, MISSILE or TURRET, or `crew_role` GUNNER | Guns, missiles or turret | WPN |
| `vehicle.state.type` GROUND, GRAVLEV or BOAT | Driving | DRIVE |
| seated, or a spaceship | Flying | FLY |

On foot comes first because the stream can keep describing the last ship
after the pilot has left it. No fresh frame, or one that describes none of
these, gives no situation, and the keys show Flying. None of these fields
has been seen in a 5.0 frame yet (see *Not yet measured*).

**The keys.** Each situation starts from its preset folders, in their own
order: Flight (plus Doors toggle), Combat, Mining, Salvage, Scan and Ground
Vehicle. On foot has no preset folder, so it names thirteen `player`
actions: mobiGlas, map, flashlight, helmet, visor wipe, third person, the
four weapon slots, holster, fire mode and rescue request. All thirteen are
in this install's catalogue. Defaults close up over a key with no binding.
A pilot's change keeps its place, since a key that moved would press the
wrong thing from habit. Only the situations the pilot changed are stored,
so defaults follow the presets as they change. The page sets the keys under
*Follow Me folder*: a situation picker and one list per key. The preview
opens the folder on the situation being edited.

**Telemetry, and only telemetry, changes the face.**
- **Reading the situation:** the plugin reads it from `/api/streamdeck/state`
  (`situation`) at the lit keys' pace.
- **Switching:** a key moves once two readings in a row agree, about a
  second, so a frame caught between seats does not flick the keys over and
  back. The first reading after a key appears applies at once. A key never
  switches while held, so the key let go is the key that was pressed.
- **Pressing:** a press is the command shown, through the game's route or
  the key, like any command key. An empty slot is drawn dim with "Nothing
  here" and presses nothing.
- **The tag:** each key carries its situation's tag top left. A figure such
  as decoys left takes that corner when there is one.
- **Needs lit keys:** Follow Me needs *Light keys from the game's telemetry*.
  A deck that never asks would stay on Flying and not say why, so the
  server builds no folder without it.

**Packing.** Elgato's manifest schema, fetched when packing, now accepts
only `Nodejs.Version` 24 or 26. Schemas 0.6.0 allowed 20, 24 and 26; 0.7.0
dropped 20. 1.2.9.0 still ran on 20 and was packed with
`--ignore-validation`, which was its only error. Plugin 1.2.10.0 (1.3.73)
moves to Node 24 and packs with validation on. The SDK's own note reads:
"requires Node.js 24 or higher, and Stream Deck 7.1 or higher". 7.1 was
already the manifest's minimum. On this PC Stream Deck 8.0.0 had already
downloaded Node 24.22.1 next to 20.20.2. Under that exact `node.exe`, the
plugin's keyboard sender (Koffi, native) loads and parses a chord, and
`plugin.js` passes `--check`. A press on the deck itself is still to be
seen. 1.2.13.0 has no native part: the sender and Koffi went, and the installer
from 2.1 MB to 1.2. It was made from the 1.2.11.0 package with those two
folders left out and the plugin's own files put in, not by `streamdeck pack`.

## Lit keys (1.2.73)

With Settings → Game telemetry on, keys for switches the game reports show a
lamp in the top-right corner. It is green when the thing is on, dim when it is
off, and amber while gear or VTOL is moving:

| Keys | Lit from |
| --- | --- |
| Landing Gear, and Deploy / Retract if added | `vehicle.state.flight.state.gear` |
| VTOL | `vehicle.state.flight.state.vtol` |
| Decouple (lit means decoupled) | `vehicle.state.flight.settings.ifcs_coupled.active`, inverted |
| Lights, Headlights | `vehicle.state.lights_enabled` |
| Gimbal | `weapons.settings.gimbals_locked` |
| Power All, Engines, Shield Power, Weapon Power | `vehicle.state.power.*` |
| Night Vision | `vehicle.state.flight.settings.flight_light_amplification` |
| G-Safe, ESP, Speed Limiter, Proximity Assist (1.2.83) | `vehicle.state.flight.settings.<assist>.enabled` |
| Doors, Open Doors, Close Doors (1.2.117; lit means open) | `vehicle.state.doors.open_state` |
| Door Locks, Lock Doors, Unlock Doors (1.2.117; lit means locked) | `vehicle.state.doors.lock_state` |

**The doors moved map (1.3.64).** On the install read on 2026-12-18 the six door
actions are in `seat_general`, not `spaceship_general` where the presets named
them. An exact match found nothing, so all six Doors keys read "could not be
matched" and the page offered them no free key. A preset now looks for its
action by name when its map no longer has it, provided exactly one map has that
name; a name two maps share stays unmatched rather than guessed. Checked
against a copy of that install's data: all six match, and the page offers
each a free key. The lamps are keyed under both maps.

The door states are enums with UNSPECIFIED as the zero value, which proto3
leaves out of a message, so a door section that arrives with no state lights
nothing rather than reading as closed. The schema has one state for the whole
ship, not one per door. **Seen in a real stream** (2026-12-20): `open_state`
went CLOSED to OPENED and back twice, two open stretches of about 163 s, so
the open lamp follows the doors. `lock_state` read UNLOCKED in all 31,799
in-ship frames, so a lock has still not been seen: the lock lamp is taken
from the field names, and the bench is what has been pressed.

The assists are read from `enabled`, not `active`: over a whole evening in a
Hull B (2026-11-29, docs/telemetry.md) G-safe's and ESP's `active` changed 29
and 21 times on their own while `enabled` only came and went with the ship.
Whether `enabled` follows the pilot's own toggle has not been seen yet. The
MFD's FLIGHT and POWER pages box their legends from this same table, sent
with `/api/telemetry` as `lit`, so the deck and the frames cannot disagree.

**Preset keys were built dark until 1.2.115.** A preset's own id is
`preset/Flight/gear`, and the builder looked lights up by that id rather than
by the game action the preset presses, so only keys added from *All game
commands* ever got a lamp. Every check above ran on catalogue ids, which is
why it went unseen. `DeckCommand.GameAction` is now what the builder asks
about, and a test builds a preset key and reads its settings back.

How it works: a profile built by 1.2.73 or later gives those keys two more
settings, their action id and this app's address
(`http://127.0.0.1:<port>/api/streamdeck/state`). While one of them is on
screen, plugin 1.2.0.0 asks that address every 450 ms, and only a key whose
answer changed is redrawn. **A lamp never changes what a press does.** No
answer, a stale frame (over 2 s), telemetry off, the app closed, or no ship
all draw the key as before, with no lamp. A failed ask waits 5 s before the
next one. Profiles built before 1.2.73 carry neither setting and never light,
so rebuild the profile to get lamps.

What has been checked:

- The plugin's real `plugin.js` was run in Node with the Stream Deck SDK
  stubbed and a fake state endpoint. It lit the gear key on, then moving,
  dropped the lamp on a stale answer and when the endpoint went away, redrew
  nothing while the answer held, never touched keys without the settings, and
  stopped asking once the key left the screen.
- The rendered lamps were looked at.
- **Not yet checked:** a real Stream Deck. Of the values, only the gear and
  the VTOL were seen changing in a real stream. The others read "on" in a Hull
  B and are taken at their field names, so a lamp that turns out inverted
  would be a wrong colour, never a wrong press.

**Figures on keys (1.2.82).** Keys whose action has a number in the stream
show it in the top-left corner: the Decoy and Noise launch keys show how many
are left, in amber at 3 or fewer, and the ground vehicle's Boost key shows
its reserve, in amber below 20%. A launcher whose count reaches zero still
reads 0, because its entry in the countermeasure list still arrives even
though proto3 leaves the zero out. The figure goes with the lamp: none when
there is no fresh frame. The real `plugin.js` was run again with the SDK
stubbed: 48, nothing redrawn while it held, 3 in amber, gone with the app.
Plugin **1.2.1.0**.

**The pilot's choice (1.2.116).** The Stream Deck page has *Light keys from
the game's telemetry*. Unticked, the export sends `lamps: false` and the
builder gives no key an action or address, so the plugin never polls. Ticked
without telemetry set up, the page offers one *Set it up* button: the app's
switch and the `user.cfg` lines (docs/telemetry.md).

**OFF on pip and face keys (1.2.115).** WPN/ENG/SHD +, − and MAX, the six
shield faces and Shield Reset show OFF in amber while the system they act on
reads unpowered (`vehicle.state.power.weapons`, `.engines`,
`.shield_generators`). Only from a power message that arrived: a frame with
no power section says nothing. That is all these keys can carry. The stream
has no pip allocation and no per-face shield strength: not in the LIVE table
(`TelemetrySchema.cs`), and the 5.0 PTU's extra messages are switched off
along with the whole service. `shield_generators` has never been seen
changing in a real stream (docs/telemetry.md), so OFF on the shield keys is
taken at the field's name. Plugin **1.2.2.0**, for the face glyphs.

The plugin went from 1.1.4.0 to **1.2.0.0**, so Open in Stream Deck installs
it over the old one. The installer was rebuilt by swapping the three changed
files into the previous `.streamDeckPlugin`: plugin.js, key-art.js and
manifest.json. Its `node_modules` are byte for byte what `streamdeck pack`
made before, and the packed-source test holds the rest.

## Key art

Each command key is drawn by `bin/key-art.js`, the same file the dashboard's
preview loads (served at `/api/streamdeck/art.js`), so the preview is the key
rather than an approximation of it. The icon and colour come from
`data/appearance.json`: a category gives the default, and words in the action
id or label pick a function icon (gear, shield, missile, quantum, and so on).
The match uses only the last part of a preset id, because the category inside
it would otherwise give every Flight key a lamp ("light" in "flight").

Folder, Back and More keys are PNGs with no words on them, rendered from the
same art by `tools/render-streamdeck-art.mjs`. Stream Deck draws the folder's
own title under the emblem; the first folder picture had "Ship & Utilities"
drawn into it, and every folder showed two names on top of each other (fixed in
1.2.10).

**Folder names fit the key (1.3.69).** Stream Deck clips a title at the key's
edges rather than wrapping it, and the names used to break every 12
characters, which says nothing about width. Of the 67 folders on this install,
17 ran off both sides. Two examples, in bold at 14 on a 72 px key: "Tractor
Beam" measured 87 px and `RemoteRigidEntityController` 190 px.
`FolderLabel` now measures each line in Arial Bold and takes the largest size
that fits 60 px: one line at 14, two at 12, three at 10, then 9.
- The profile names Arial (`FontFamily`), so the device draws in the face that
  was measured.
- Game ids with no name are spaced into words: `IFCS_controls` becomes "IFCS
  Controls".
- "Countermeasures" breaks at "Counter-".
- A name still too long for three lines ends in "…" instead of being cut off
  without notice.

All 67 now fit. Check: headless Chrome rendered every key the plugin draws (all
1,273 commands, each Live reading in every style, and every folder). None ran
past the frame, in Segoe UI or with Arial Bold standing in. So far, the clipping
was only ever in the titles the Stream Deck app draws itself.

**Labels never break inside a word.** The device's SVG renderer has no canvas
to measure text with, so widths come from a table of Segoe UI advances measured
in Chrome. A label shrinks before it wraps; a word too wide for the key breaks
only after `_`, `/` or `-` or where a lower-case letter meets a capital, then
drops one size, and only then is hyphenated. Over the 1,093 distinct labels in
this install's catalogue that took mid-word breaks from 313 to 0 (1.2.14); 3
all-lowercase debug ids such as `combathealtarget` are hyphenated, and 126
labels too long for three lines still end in "…", with the full label shown
when the key is selected in the preview.

### Look, movement and answers (1.3.58)

Every key is lit from above in its own colour: a gradient from a tint of it
down to the dark ground, a soft wash behind the icon, a bright strip along the
top and a hairline border. Pressed, it darkens, the border goes to full weight
and the face sinks 2 px. Folder keys carry two stacked tabs in the corner, so
a folder and a command no longer look alike. All of it is gradients and plain
shapes: the Stream Deck draws keys with a small SVG renderer that has no
filters, blur or SMIL, and a WebTest fails if any of those appear.

**Movement is the plugin drawing a key again**, because the device shows each
image as a still. One clock flips a beat every 500 ms, and it runs only while
a key on screen needs it:

| Blinks | Why |
|---|---|
| Gear or VTOL lamp while *moving* | the game's own lamp travels |
| A warning light the game sends as `*_FLASHING` | the game flashes it |
| A live reading at *critical* | the border beats red |
| The pilot downed | the red wash beats |

Everything else is drawn once per change, as before. Against a fake app over
3 s, a steady key was drawn 2 times (its first image and the first answer) and
a blinking one 7. A stale reading never blinks: it is the last one seen, not
an alarm.

**A press says what it did** for 1.2 s, in a band in place of the key hint:

| Band | When |
|---|---|
| ✓ GAME, green | the game ran the action (1.3.54) |
| NOT HERE / BLOCKED / TOO SOON, amber | the game answered `MAP_INACTIVE` / `FILTERED` / `RATE_LIMITED`, or a second press bounced |
| GAME NOT IN FRONT, amber | the press fell to its key, and Star Citizen is not in front |
| ✕ NO KEY / ✕ FAILED, red | a key with no binding the game would not run, or the press failed |
| ✕ APP CLOSED / ✕ NO ANSWER, red | Quantum Wake is not running, or took over 1.5 s (1.2.13.0) |
| ✕ UPDATE APP, red | the app is older than the plugin and left the key to it |
| ✕ APP CAN'T PRESS, red | the bare server, which has no keyboard |

These replace the Stream Deck's yellow triangle, which looked the same for
every reason. A press that goes by key shows no band: the key itself sinking
is the answer, and nothing more is known about it. The word comes from the app
(`word` in the answer to `/api/streamdeck/press`), so a plugin cannot drift
from what the game said.

**A hold fills a bar** along the foot for a long-press bind of 250 ms or more,
green when it has been held long enough. The plugin holds the bind for its full
time even when the finger lifts early, so the bar keeps filling through that.

The keys need plugin 1.2.8.0. Folder, Back and More pictures are in the
profile, so they change when the profile is installed again.

## Suggested groupings (1.4.39)

The page lays the commands out one way: a folder per category. Nicolas, on
20 Dec: "a few different suggested profile ... that would create a certain
grouping". So the *Saved* list now starts with **Suggested by Quantum Wake**,
above the pilot's own saves under **Yours**. Picking one fills the choice the
way a saved choice does: its folders, every key in them the deck can press,
and any of the app's folders it keeps whole. The model, the bindings, the
lamps and Follow Me stay as set, and arranging starts over. A line under the
list says why one would pick it. Change anything, and *Save choice* keeps it
under the pilot's own name.

| Suggestion | Folders | For |
|---|---|---|
| Cargo run | Take-off & landing · Quantum · Cargo & doors · Trouble · On foot | the order a trip goes |
| Dogfight | Fight · Survive · Fly, plus Power and Shields kept whole | targets, weapons, countermeasures, pips |
| Essentials | Essentials (14 keys) · On foot (14 keys) | a 15-key deck or a phone, one page each |
| Mining run (1.4.44) | Prospect · Laser · Fly & sell | finding a rock, cracking it, taking the load to sell |
| Salvage run (1.4.44) | Find a wreck · Scrape · Fracture & tractor · Haul & sell | finding a wreck, stripping it, taking the load to sell |

**Why these three, from this install** (a copy of the data, 20 Dec):
- *Cargo run.* Hauling is most of the history. Of 359 game logs, the 15
  contracts taken most often are all cargo recovery or hauling. The three
  ships flown most are a Hermes (216 sessions), a Hornet F7C-M Mk II (144)
  and a Starlancer Max (126). The most common quantum destination is a rest
  stop, 589 times.
- *Dogfight.* The Hornet is the second ship. On the first 5.0 evening
  (logbook, about 3 h 15) the operator mode read COMBAT for about 41 minutes
  of seated time, and a missile warning was seen.
- *Essentials.* The saved deck had 179 commands ticked on a 15-key model:
  every folder, Extended and all the Live keys, nine folders on the first
  page. On the same evening about 67 minutes were on foot against about
  38 seated as pilot. The default deck has no on-foot folder at all; only
  Follow Me holds those keys.
- *Left out at first:* a miner's and a salvager's set, since nothing in this
  install's history shows either job. No MINING or SALVAGE operator mode was
  seen that evening, and none of the 15 commonest contracts is either. A
  pure *phase of flight* set was dropped because Cargo run already is one.

**Mining run and Salvage run (1.4.44) do not come from his history.** He is
not the only pilot the app has, and the game has a mode, commands and a
scanner for each job, as the app has a Mining and a Salvage folder, Follow
Me situations and the MFD's Mining page. So these two are built from the
game's command set and the app's own folders, and the line under the picker
says so ("not from your own trips"). Each runs from arriving to selling:

| Folder | Keys | Follows |
|---|---|---|
| Prospect | Scan Mode, Ping, Scan, scan angle − / +, previous / next contact and tab, Lights; speed and radar altitude | scanning |
| Laser | Mining Mode, Set Mining Operator Mode (the game runs it), Next Mode, laser on/off and type, laser power − / +, the three module slots and the permanent one; Modes and Warning lights | mining |
| Fly & sell | Flight Ready, Power All, gear, Request Landing, Quantum Mode and Jump, Star Map, Exit Seat, Jettison Cargo; quantum fuel, hydrogen, hull and aUEC | flying |
| Find a wreck | the Salvage folder's Scan Mode and Ping, Scan, angle, contacts, Lights; speed | scanning |
| Scrape | Salvage Mode, Set Salvage Operator Mode, Next Mode, fire and focus left, right and all heads, gimbal and its reset, beam axis, beam spacing + / − (the game runs both); Modes | salvage |
| Fracture & tractor | fire and focus fracture, fire and focus disintegrate, cycle structural modes, ship tractor in / out, hand tractor in / out, rotate, detach; hull | |
| Haul & sell | Doors, Flight Ready, Power All, gear, Request Landing, Quantum Mode and Jump, Star Map, Exit Seat; quantum fuel, hydrogen, ship status and aUEC | flying |

- **The readings are what the deck has.** No live key reads a laser,
  a rock or a salvage head: the 5.0 stream carries none of it, and the
  MFD's fracture charge is read off the game's screen, not the telemetry
  (`StreamDeckLive`). So the job's own reading is *Modes*, which shows the
  operator mode (MINING, SALVAGE) the stream does send, with Warning lights
  beside the laser for heat and power.
- **Both kinds of mode key.** The toggle presses the pilot's key; *Set
  Mining Operator Mode* has no default key, and the game runs it (1.3.54).
  On this install the toggles have no binding, so each set has one key off
  the deck and greyed on the Actions page, and the Set key stands in for it.
- **Against this install's bindings** (a copy of the data, 2026-12-20):
  Mining run resolves to 3 folders and 38 keys, 8 of them readings, and
  37 can be pressed; Salvage run to 4 folders and 48 keys, 7 readings, 47
  pressable. The game runs 18 and 25 of them. Every folder fits a 15-key
  page beside Back (14 at most).

**What a suggestion is** (`integrations/streamdeck/sections.json`): rules,
not today's list. A key is a preset id, a game action (`actionmap/name`,
found again by name if the game moves it), a live reading (`live/...`), or
`folder:Doors` for every preset of that folder, so a door preset added later
joins. The server reads it against the install's commands
(`StreamDeckSections.Resolve`) and sends the result with `/api/streamdeck`,
which the Actions page reads too. A key the game no longer has is left out.
A folder left empty goes. A key with no binding stays: off the deck until it
has a key or the game runs it, greyed on the Actions page. On this install
all 131 keys of the three (80 different ones, 15 of them live readings)
resolve and every one can be pressed; the game runs 37 of the 80 itself.

**A folder that is not the app's own** (`DeckSection`: name, picture, parent,
keys) is built as any folder is. Its keys leave their own folder for it. It
stands first, in its written order, wearing the picture it was given (one of
the 14 folder icons the profile already carries; since 1.4.46 any key icon,
in its category's colour, see *Categories and pictures*). Its keys stand in the order
written, not stacked by verb, since that order is the point. Live readings
stand beside command keys in it. The Cargo run's *Take-off & landing* page
has ten keys and radar altitude, vertical speed and speed. Shields and Power
are never renamed, so they keep the shape of the game's own screens. A
folder of the pilot's cannot take a name the app already uses (a folder of
that name would merge with it), and it stands at most three levels deep
(since 1.4.51; one level before, see *How deep a folder goes*), as `Tree`
and the preview build.
A key dragged from the list onto such a folder's page moves into it. Dragged
off, it goes back to its own folder.

## Your own folders (1.4.40)

The Stream Deck page has a *Your folders* card under the preview. *New
folder* asks for a name (24 letters at most, so it fits a key), where it
opens from (the first page, or a folder on it other than Follow Me) and
a picture. The pictures are the same 14 folder icons the
suggestions use, from `sections.json`, grouped as Flying (5), Fighting (1),
Work (4), Ground (1) and Other (3): nothing new is drawn and the deck shows
what the picker showed. A new folder opens on its empty page in the
preview, where commands and live readings are dragged from the list; each
leaves its own folder for it. A flight panel can hold landing gear, request
landing, radar altitude and vertical speed on one page (rendered on a copy
of this install's data, 2026-12-20).

Renaming carries the folder's keys, its arranged pages and the folders that
open from it. Removing it gives its keys back to their own folders, still
ticked. The name rules are one function on both pages (`sectionNameProblem`):
the app's own folder names, Follow Me, Live, Back, More and Star Citizen are
refused, as is a second folder of the same name in any case. How deep it
can go is *How deep a folder goes*, below. What is saved is the `DeckSection` list a suggestion uses, in the
saved choice beside the selection.

## How deep a folder goes (1.4.51)

"Allow also user to create sub section of button on stream deck and action":
until 1.4.51 a folder of his opened from the first page or a top-level
folder, and no deeper. The question was whether the Stream Deck itself
allows more, on a profile as the app writes it. It does.

**What the Stream Deck software does with folders in folders**, read from the
profiles on this machine (`%APPDATA%\Elgato\StreamDeck\ProfilesV3`, read
only, nothing written, 2026-12-20). A folder key is the
`com.elgato.streamdeck.profile.openchild` action naming a page; the page it
opens has `com.elgato.streamdeck.profile.backtoparent` where Back is. The
app writes exactly those two actions, so a folder key of ours is a folder key
of the software's.

| Profile | Device | Pages | Deepest | Pages by depth 0, 1, 2, ... |
|---|---|---|---|---|
| `SCK3_MK1-2_15-5x3` (a Star Citizen profile from elsewhere) | 15-key, `20GAA9902` | 87 | 7 | 10, 24, 23, 14, 8, 4, 2, 1 |
| `DCS` | 15-key, `20GAA9902` | 95 | 4 | 1, 14, 60, 18, 1 |
| Quantum Wake, four imported copies | 15-key, `20GAA9902` | 17 to 23 | 2 (*Ship Systems › Power*, *Ground Vehicle › More*) | 1, 8-9, 7-12 |

Every page below the first had a Back key and no folder key named a page
that was not there, in all six. The deep chains are the software's own
*Create Folder* keys, the action the app writes. So the software opens folders seven deep
and walks back out the same way; the limit is not the deck's.

**What the app builds now.** Three levels of his: a folder on the first page,
one inside it (or inside one of the app's top-level folders), one inside
that (`DeckSections.MaxLevel`, `SECTION_LEVELS` on the page). The limit is
ours, and two of his own levels is the sub section asked for; each level is
another Back press mid-fight. Deeper than that is brought up to the first
page when a choice is read (`Tidy`), as is a ring of folders opening from
each other, where it comes round. The app's children (Power, Shields,
Doors, Scan, Tractor Beam, the Live folders) and Follow Me still take no
folder of his: the app lays those out.

**The forms offer only what fits.** *Opens from* on the Stream Deck page
and *Where* on the Actions page list a level-2 folder by the way to it
(*Laser › Cracking*), never a level-3 one, never the folder itself or one
inside it, and for a folder that already holds folders only where all of
them still fit.

**Checked** (2026-12-20, on a copy of this install's data, nothing sent to
his Stream Deck): Mining run with *Cracking* inside *Laser* and
*Overcharge* inside *Cracking* exported for the 15-key (`20GAA9902`) and
the XL (`20GAT9901`); walked folder key by folder key from the first page,
each came out 3 deep (*Laser › Cracking › Overcharge*), pages by depth 1,
4, 1, 1, every page below the first with Back, no key naming a missing
page. A unit test walks a built profile the same way on both models. Not
checked: pressing through it on a real deck, and an XL in the hand - there
is no XL profile on this machine.

## Categories and pictures (1.4.46)

The second half of "a set list of icon and categories". Until 1.4.46 the only
category was the heading over the 14 folder icons in the picture picker. Now a
folder of the pilot's belongs to one category from a fixed list, and the
category is used, not only shown:

| Category | Colour, from the app's folder | Pictures offered under it |
|---|---|---|
| Flying | Flight `#77d8f0` | flight, engines, star map, quantum, landing gear, speed, brake, docking, radio |
| Fighting | Combat `#ffa08b` | combat, target, weapons, missiles, countermeasures, warning |
| Power & shields | Power `#e6bcff` | power, shields, shield faces |
| Scanning | Scan `#8cb8ff` | scan |
| Mining | Mining `#f4cd65` | mining |
| Salvage | Salvage `#71d5b5` | salvage |
| Cargo & doors | Doors `#e8c38a` | doors, locks, tractor beam, cargo box |
| Ground vehicles | Ground Vehicle `#c4d98b` | ground vehicle |
| On foot | `#f2a7d6` | seat, camera |
| Other | Utilities `#b2c5e5` | utilities, lights, extended, plain |

- **Why this list.** It is how the code already divides things: the deck's
  folders (Flight, Combat, Ship Systems with Power and Shields, Scan,
  Mining, Salvage, Doors and Tractor Beam, Ground Vehicle, Utilities,
  Extended) and Follow Me's situations (flying, guns, mining, salvage,
  scanning, driving, on foot). There is no *Comms*: the app has no comms
  folder, preset or situation, and `appearance.json` files the game's VOIP
  and social actions under Utilities. On foot has no folder of the app's to
  take a colour from (the app draws its own On foot as Ground), so it takes
  Tractor Beam's pink, which no category uses once Tractor Beam is cargo.
- **The colour is the category's.** The folder key wears its picture in
  its category's colour on the deck, in the preview, in the *Your folders*
  list, as a folder key on the Actions page and as a bar on its Actions
  chip. A folder called *Scanning* in Mining wears the scanner in Mining's
  yellow.
- **Folders of one category stand together** (`DeckSections.InOrder`, and
  `sectionsInOrder` on both pages): each category's folders in a run, the
  categories in the order their first folder comes, the pilot's order inside
  each. Only where they stand changes; they are stored as he made them. The
  five suggestions are written in runs already, so none moves.
- **The pictures are every icon the deck's keys are drawn with**: 32, the 14
  folder icons and 18 more from `key-art.js` (the seven directional shield
  faces left out: they only mean something laid out round Balance). The
  picker groups them by category and draws them all in the colour the
  folder will wear. Picking a picture first brings its category; picking a
  category first brings its first picture; once either is picked by hand,
  the other no longer moves it.
- **Drawn by the page for the deck.** A profile carries pictures, not
  drawings, and only the 14 folder icons exist as PNGs. So the page draws
  each folder's face from the same art as the preview (`sectionFaces`: the
  SVG onto a 144 px canvas over black, as `tools/render-streamdeck-art.mjs`
  draws the folder icons) and sends it with the export as `pictures`. The
  server keeps only a square PNG of 72 to 288 px under 96 KB for a folder
  of the deck (`SectionPictures`), and writes it as `Images/own<n>.png`
  beside the pages that show that folder key, not into every page. Nothing
  is drawn on the server and nothing is downloaded. A folder without a face
  (an older page, no canvas, a bad one) wears its picture's folder icon if
  it has one, else its category's (`StreamDeckSections.Appearance`). Checked
  headless on a copy of this install's data (2026-12-20): Mining run plus a
  folder *Scanning* in Mining exported four faces of 20 to 21 KB, each
  written once, on the first page, and the first page read *Prospect,
  Laser, Scanning, Fly & sell*.
- **Saved before 1.4.46.** A folder with no category belongs to the one its
  picture is offered under (`DeckSections.CategoryOf`), wherever it is read,
  and nothing is written into the save for it. So a 1.4.39 or 1.4.40 save
  loads as it was, with three colours moved: the engine picture is now
  Flying's blue, shields Power & shields' purple, the tractor beam Cargo &
  doors' tan. A category outside the list, *comms* say, is read the same
  way.

## What the pre-release review found (1.4.56)

Read by a second pair of eyes before 1.4 went out; none of it had been met
on a real deck, because none of 1.4.39 to 1.4.51 had been.

- **A suggestion wiped a deck that was never saved.** Picking a suggestion
  or a saved choice replaces the whole choice, "Last used" follows it 800 ms
  later, and "Last used" is not offered back: a deck arranged by hand was
  gone for looking at Dogfight. The choice being replaced, when no saved one
  holds it, is now kept first as a saved choice called *Before <name>*: one
  slot, which the next replaced choice takes over. The line under the picker
  says where it went, or that it could not be kept. A list already at
  `SetupStore.MaxPerKind` (24) is not added to, since the store makes room
  by dropping its oldest, which would be one of the pilot's own.
- **The folder form moved a folder without being asked.** *Opens from*
  offered only folders in the current tree, so a folder whose parent had no
  ticked key lost its parent on any save, and a deliberate *The first page*
  was read as unset and reverted by the next picture click. The form now
  keeps the folder's own parent offered and the pick in its state.
- **Limits were the server's alone.** `DeckSections.Tidy` drops folders past
  24 and keys past 64 in one; the page let the pilot make the 25th and saw
  it vanish on save. `/api/streamdeck` now sends `sectionLimits` and both
  pages refuse with the reason.

Left as found: a key added from the full command list onto an ordinary deck
while it is already inside one of the pilot's folders can stand in both, and
*Save choice* still asks its name with the browser's own prompt.

## Points: marking where you are (1.4.63)

A folder of ten keys that press nothing the game binds. Each carries the action
`quantumwake/<id>` and the press address; `/api/streamdeck/press` sees the
`quantumwake` map, starts `LocationMarker` and answers `route: "game"` at once,
so the plugin presses no key of its own and needs no change. The key flashes
"marking", "measuring" or "busy"; the outcome comes later, out loud and on the
Points page, because the game copies after the 1.5 s the plugin waits.

| Key | Voice | Does |
|---|---|---|
| Mark Here | "mark here" | keeps the spot, named from the logs' belief |
| Mark Mother / Base / Meet | "mark mothership" … | keeps it by that name; marked again, the old one goes and its note comes along |
| Mark Mining / Wreck | "mark mining spot" … | adds another each time |
| To Mother / Base / Meet, Last Mark | "how far to the mothership" … | says the distance from a fresh reading |

A mark presses Chat Window Focus (`focus_on_chat_textinput`, Enter by default on
5.0 and unbound-by-the-pilot on this install, read 2026-12-29 with `--keys`),
types `/showlocation` from the game window's own keyboard layout, presses
Enter, and waits four seconds for a copy. A copy is told from the old one by the
clipboard's change count, so marking a spot twice without moving still counts.
Where it cannot type it waits thirty seconds for the pilot to.

Typing a chat command reverses a line [precise-poi.md](precise-poi.md) drew.
Nicolas's call, 2026-12-29: information only, no combat or mechanic advantage.
Not yet tried against the real game: the 250 ms between opening chat and
typing is a guess, not a measurement.

## Not yet measured

- **A key held through the app, in the game** (1.4.79). The two halves of a
  hold were run against the bench, and the plugin's code in Node
  (`StreamDeckPluginRunTests`). `WindowsGameKeyboard.Down` and `Up` are the
  halves of the press voice has used since 1.2, but nothing has held one in
  Star Citizen under a finger.

- Follow Me (1.3.71): whether a 5.0 frame fills `locomotion`,
  `operator_mode`, `crew_role` and `vehicle.state.type` as the table above
  reads them. Checked against frames built by the encoder, not the game.

- **The hardware.** Profiles have been built, unpacked and checked against the
  format, and the art rendered; a press on a physical deck going into the game
  has not been recorded here.
- **The import prompt** on each model, and Open in Stream Deck from the
  Microsoft Store build, which hands the same temporary file to the same file
  association but has not been tried.
