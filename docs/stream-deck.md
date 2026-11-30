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

**Rebuild after rebinding in game.** A profile is a snapshot: it carries the
key, not a link to the binding. The server resolves every selected action again
when the profile is built, so a profile built today never sends yesterday's key,
but one built yesterday does.

## What a profile contains

- **Two models:** 15 keys (5 × 3) and XL (32 keys, 8 × 4).
- **Folders by category.** The home page holds one folder per category; Back
  sits top left on every page, and a category with more commands than fit gets
  More at the bottom right.
- **136 preset commands in 11 categories:** Flight 12, Combat 13, Power 12,
  Shields 7, Mining 15, Salvage 15, Scan 11, Tractor Beam 10, Ground Vehicle 14,
  Ship & Utilities 14, Extended 13 (G-Safe, ESP, Speed Limiter and Proximity
  Assist joined it in 1.2.83, so they can carry lamps). The first 97 were transcribed from the
  original D:\streamdeck generator into `integrations/streamdeck/presets.json`,
  each tied to one action-map id; all 136 name an action this install's game
  defines. Extended is off by default, so a first profile offers 123 commands in
  10 folders, less any your bindings cannot reach (below). Any of the game's
  other actions can be added from "All game commands".
- **The game as its application.** The profile names `Bin64\StarCitizen.exe`
  from the selected install, so Stream Deck switches to it when the game is in
  front.

The two mining-power presets turn the mouse wheel the game uses for laser power
into separate up and down pulses, and only while that axis is still bound to the
wheel.

## Operator and master modes

Each mode key sits in the folder where it is used: NAV, SCM and Quantum in
Flight, Guns and Missiles in Combat, Scan in Mining, Salvage and its own Scan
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

- **Windows x64, Stream Deck 7.1 or later.** Its native keyboard dependency is
  x64 only.
- **Only into the game.** By default a press is dropped unless Star Citizen is
  the window in front, so a button pressed over a browser does not type into it.
- **Physical key positions.** Keys are sent as scan codes, so an AZERTY or other
  layout presses the key in the place the game expects.
- **The same privilege as the game.** Windows will not let a normal process send
  input to an elevated one; run Stream Deck and Star Citizen at the same level.

The plugin's version is held in two places, its `manifest.json` and
`StreamDeckProfiles.PluginVersion`. Stream Deck installs the bundled copy only
when it is newer than the one in place, and a test fails if the packed installer
differs from its source.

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

The assists are read from `enabled`, not `active`: over a whole evening in a
Hull B (2026-11-29, docs/telemetry.md) G-safe's and ESP's `active` changed 29
and 21 times on their own while `enabled` only came and went with the ship.
Whether `enabled` follows the pilot's own toggle has not been seen yet. The
MFD's FLIGHT and POWER pages box their legends from this same table, sent
with `/api/telemetry` as `lit`, so the deck and the frames cannot disagree.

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

**Labels never break inside a word.** The device's SVG renderer has no canvas
to measure text with, so widths come from a table of Segoe UI advances measured
in Chrome. A label shrinks before it wraps; a word too wide for the key breaks
only after `_`, `/` or `-` or where a lower-case letter meets a capital, then
drops one size, and only then is hyphenated. Over the 1,093 distinct labels in
this install's catalogue that took mid-word breaks from 313 to 0 (1.2.14); 3
all-lowercase debug ids such as `combathealtarget` are hyphenated, and 126
labels too long for three lines still end in "…", with the full label shown
when the key is selected in the preview.

## Not yet measured

- **The hardware.** Profiles have been built, unpacked and checked against the
  format, and the art rendered; a press on a physical deck going into the game
  has not been recorded here.
- **The import prompt** on each model, and Open in Stream Deck from the
  Microsoft Store build, which hands the same temporary file to the same file
  association but has not been tried.
