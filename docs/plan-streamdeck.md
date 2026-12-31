# Stream Deck: parity with StarDeck, plus ours

Plan, S1 built (1.3.52). Written 2026-12-18 on `dev130`, the same day CIG published the
Telemetry SDK 5.0.4 and **StarDeck** (`cig-oss/sc-stardeck-plugin`), their own
Stream Deck plugin, built with Elgato and Corsair.

Nicolas's decision: keep our plugin and cover everything StarDeck does, as well
as what only Quantum Wake does. Pilots who would rather run StarDeck get a helper
that sets it up. The full deck as it stood before this work is kept on the tag
`archive/streamdeck-full-1.3.51`.

## How the two compare (measured 2026-12-18)

StarDeck v1.0.1, read from its source:

| | StarDeck | Quantum Wake 1.3.51 |
|---|---|---|
| How a press reaches the game | `TriggerGameAction` through the telemetry API: no keybind, no window focus, no elevation or keyboard-layout trouble | A keyboard or mouse press resolved from `actionmaps.xml` |
| Commands it can send | 193 actions on the game's list, 34 of them emotes. **Combat is excluded by CIG**: no targeting, countermeasures, missiles, pips, shield faces, laser or salvage fire | Any bound action: 144 presets plus "All game commands" (1,103) |
| Our 144 presets it can press | 65 by name, about 73 counting variants such as `v_set_mining_mode` | 144 |
| Holds and mouse | A typed-in keyboard shortcut as a 60 ms tap only. No hold, mouse button or wheel | Hold times, taps, mouse buttons and the wheel |
| Unbound commands | Not needed for actions on its list. Shortcuts for the rest are typed in by hand | The free-key finder binds a chord through the game's own bindings |
| Live keys | Gauge (number, bar, ring, graph, tape), Annunciator, Boost, Flight Instrument, Master Mode, Operator Mode, Quantum Drive, Ship Status, Pilot (CrimeStat, name), Mission, Navigation, Game (connection, fps) | A lamp in the corner of switch keys, plus a few figures (countermeasures, boost reserve) |
| Key states | OFFLINE (grey), STALE after 5 s (grey, last value), red tint while dead | Lamp off when telemetry is not fresh |
| Pages | Switch by themselves: pilot → PILOT, crew → SHIP, gunner → WEP, on foot → SELF, mining, salvage and scan → MINE, SALV, SCAN | Folders, opened by hand |
| Decks | MK.2, XL, +, + XL, Mini, Neo, Mobile, Galleon 100 SD, Virtual. Only + tested on hardware | 15-key and XL |
| Dials (+, + XL) | Instruments, Ship, Navigation, Mission, Pilot, Master Mode, Game. Turn for tabs, push for style | None |
| Set-up with AI | Stream Deck 8's MCP server can place and configure keys | None |
| Only ours | | Layouts by where keys act (shields, pips, doors), folders inside folders, Cougar and HOTAS awareness, voice, MFD, the app's own data |

## Rules for this work

- **Clean room.** StarDeck is source-available under the Star Citizen
  Developer Terms. Its code, key art, icons and font are not ours to copy:
  sections 3 and 4, and `TRADEMARKS.md`. Reading it to learn what it does is
  fine. Nothing is pasted from it.
- **The game's own facts are not StarDeck's.** The action list comes from our
  own `ListTriggerableActions` call against the running game, cached per build.
  It is never copied from their `actions.toml`.
- **Player control.** The Developer Terms (section 4) apply to us as a tool
  that connects to the game. A press goes to the game only because the pilot
  pressed a key or turned a dial. A key that changes by itself from telemetry
  only redraws. Automatic page switching changes what the deck *shows*, never
  what it *sends*.
- **Telemetry stays on the PC.** The plugin reads it through the app over
  loopback, as the lamps already do.
- **Opt-in stays opt-in.** Game actions
  need the pilot to turn on *Game Telemetry Actions* in the game. When it is
  off, every key falls back to its key binding, as today.

## Phases

One patch each on `dev130`, with tests, the README section renamed forward,
and an exe in Downloads.

### S1. Game actions in the client: built, 1.3.52

Done as written below. The schema check against the 2026-12-18 PTU exe reads 0
differences. Still unmeasured, for want of a 5.0 session with actions on: the
real list, the answer when actions are off, and the debounce default.


- `TelemetryClient`: the unary calls `ListTriggerableActions` and
  `TriggerGameAction` over the same hand-built h2c connection.
- Map the status codes: `OK`, `UNKNOWN_ACTION`, `MAP_INACTIVE`,
  `RATE_LIMITED`, `FAILED`, `HOLD_NOT_ALLOWED`, `FILTERED`. Also the
  auth codes `UNAUTHENTICATED`, `RESOURCE_EXHAUSTED` (lock-out up to 1 s) and
  `UNAVAILABLE` (no passphrase yet), which today only get a name.
- Schema: the frame `header` (sequence, game time) and `game`
  (`GameState`, `menu_open`, `game_mode`, debug), and the `uint64` kind.
- `TriggerableActions`: the list with category and `holdable`, cached per
  game build so the page knows it before the game runs.
- `POST /api/telemetry/trigger`, loopback only, refusing a repeat inside the
  game's debounce. Nothing ever called it; it went in 1.4.79, and the bounce
  check stays in `TelemetryActionService`.
- Settings → Game telemetry gets the *Game Telemetry Actions* line and
  `server.game.telemetry.trigger.actions.enabled = 1` for user.cfg.

### S2. Presses through the game: built, 1.3.54

Done as written below, with one change: a hold the game cannot do stays on
the key rather than becoming a tap, and a deck key that waits for the finger
stays on the key even when the action is holdable. Details in
[stream-deck.md](stream-deck.md#presses-through-the-game-1354). Still
unmeasured: what a trigger answers in a real 5.0 session with Game Telemetry
Actions off, which decides whether such a press falls back or stops.

- The SC Command key asks the app to trigger its action when the action is on
  the list and actions are on. Otherwise it presses the key as now.
- A hold becomes `hold_ms` when the action is holdable, and stays a key hold
  when it is not.
- Voice commands take the same route.
- Since 1.4.79 one pipeline (`GamePress`) does this for all of them, and the app
  presses the deck's key too, held for as long as the finger stays. See
  [stream-deck.md](stream-deck.md#how-a-key-is-held-1476).
- The deck page shows each command's route ("game" or "key F5"). Only the
  commands left without a route are greyed with "bind this in game", and the
  free-key finder is offered only for those.

### S3. Live keys: built, 1.3.55

Done as one key type, SC Live, rather than one per kind: 29 readings, each
with its own drawing, in a Live folder that a deck gets only when ticked.
STALE lasts a minute at most, and only while the game is still connected;
past that, or with the game gone, the key says OFFLINE. Details in
[stream-deck.md](stream-deck.md#live-keys-1355). Checked against the
telemetry mock, not yet against a 5.0 session: whether the game fills every
actor field the mission, location and pilot keys read is still to be seen.

1.3.56 added pip keys read off the power screen through the MFD's one
screen reader, the single exception to telemetry-only on the deck
([stream-deck.md](stream-deck.md#power-pips-1356)).

New key types in our plugin, drawn as SVG through `setImage`, fed by an
extended `/api/streamdeck/state`:

- Gauge: any numeric field, drawn as a number, bar, ring or graph.
- Ship status: shields, hull, fuel and quantum fuel, with low and critical marks.
- Annunciator.
- Flight instrument: heading, speed, altitude, radar altitude, vertical speed.
- Quantum: state, destination and ETA.
- Mission: the tracked contract, objectives done and time left. Details are cached per `revision`.
- Navigation: the location hierarchy and jurisdiction.
- Pilot: CrimeStat and handle.
- Game: connection, state and fps.

Common states: OFFLINE, STALE after 5 s (2 s since 1.4.74), and a dead tint. Every live key can
also press an action, so a shields gauge can still be the shield power key.

### S4. Pages that follow the pilot: built as Follow Me keys, 1.3.71

Built differently from the plan below. A plugin may switch only to profiles
it ships, and ours is generated per pilot. So the Follow Me folder's keys
change with the situation, and the page stays put. Details in
[stream-deck.md](stream-deck.md#follow-me-1371). Nicolas chose this over
repacking the plugin with his profiles inside it (2026-12-19). His deck is
the regular 15-key.

The plan as first written:


Profiles get situation pages: Pilot, Crew, Gunner, On foot, Mining, Salvage
and Scan. The plugin switches page from telemetry: seat, crew role, operator
mode and locomotion. Each switch has a delay. A page the pilot opened by hand
stays open until the situation changes. Every page keeps our folders, so a
situation page is a starting point rather than a cage.

### S5. Every deck

Not built. What it would take, read off the code and Elgato's own SDK on
2026-12-19 (1.4.10). Nothing here has been tried on a deck other than the
15-key.

**What the code does today, checked:**

- `StreamDeckProfiles.Build` knows two models and refuses the rest:
  `"15"` is 5 × 3 with device model `20GAA9902`, `"xl"` is 8 × 4 with
  `20GAT9901`. Anything else is an `ArgumentException`, which the export
  answers with "Choose a 15-key or XL Stream Deck." `FollowSlots` has the
  same two-way switch (14 and 31 Follow Me keys).
- The deck page has the same two: `#deck-model` offers 15 and XL, and
  `deckGrid()` in `web/app.js` treats anything that is not `xl` as 5 × 3.
- Paging is general already. `Page()` puts Back in the first slot and More
  in the last when a folder overflows, so any grid works; a page holds
  capacity − 2 keys when it overflows. On a 3 × 2 Mini that is four keys a
  page, on a 4 × 2 Neo or + six.
- `layouts.json` lays out three folders by where the keys act: Shields,
  Doors and Power, each drawn for `15` and `xl` only. `LayoutFor` returns
  null for a model it has no grid for, and the folder falls back to a paged
  list. So a new model works without new grids, it just loses the shapes.
  With Back, Shields needs nine cells and Power fourteen, so neither shape
  fits a Mini's six.
- The plugin (`integrations/streamdeck/com.nlebel.starcitizen.sdPlugin`) has
  three actions, SC Command, SC Live and SC Situation, all
  `"Controllers": ["Keypad"]`. There is no dial code: nothing in `bin/`
  handles a dial turn or draws a touch strip. Key faces are drawn as
  144 × 144 SVG (`key-art.js`) and scaled by the Stream Deck app.
- Nicolas's own profiles: all 11 in `%APPDATA%\Elgato\StreamDeck\ProfilesV2`
  carry `"Model":"20GAA9902"` (read, not written). His deck is the 15-key,
  so nothing below can be tried on his hardware.

**From Elgato's SDK** (`@elgato/schemas`, the version `@elgato/streamdeck`
3.0.4 pulls in, read from an installed copy): the `DeviceType` list gives
Mini 3 × 2, Neo 4 × 2 with an info bar and two touch points for paging,
+ 4 × 2 with a touch strip and 4 dials, + XL 9 × 4 with a strip and 6
dials, Galleon 100 SD 3 × 4 with an LCD and 2 dials, Studio 16 × 2 with 2
dials. Controllers are `Keypad`, `Encoder` and `Neo`.

**Unknown, and each one blocks something:**

- **The device model strings** a `.streamDeckProfile` manifest needs for the
  Mini, Neo, +, + XL and Galleon. The SDK carries the device *type* numbers,
  not these strings, and the only ones on this machine are the 15-key's.
  They have to come from a profile exported by the Stream Deck app with that
  deck attached (StarDeck's are not ours to copy). Without them no profile
  can be generated for those decks at all.
- Whether the Stream Deck app imports a profile built for one model onto
  another, and what it does with keys that do not fit.
- How a profile manifest places actions on dials: our builder writes one
  `Keypad` controller per page; the shape of an `Encoder` controller entry
  and its coordinates is unseen.
- Whether a 144 px face reads well on the smaller keys of a Mini or a +.

**What the work would be, once the strings are known:** one model table
(columns, rows, device string, Follow Me slots) read by `Build`,
`FollowSlots`, the export's two error answers and `deckGrid()`, in place of
the two-way switches; options on `#deck-model`; and a test per model that the
profile's manifest carries the right device and every page fits its grid.
Grids for the laid-out folders are optional per model: without one the
folder is a paged list.

### S6. Dials

Not built. Encoder actions for the + and + XL. Turning a dial changes the tab and
pushing it changes the style, for: instruments, ship, navigation, mission and
pilot. Ours on top of that: power pips on a dial (turn for +/−, push for MAX),
mining laser power, speed limiter, scan angle and the ship tractor's distance.
These run on keys, so the API's combat exclusion does not stop them.

What it would take, from the SDK above and our plugin:

- A fourth action with `"Controllers": ["Encoder"]` and an `Encoder` block
  in the manifest (icon at 72 and 144 px, `TriggerDescription` for turn,
  push and touch). The SDK's `DialAction` gives `setFeedback`,
  `setFeedbackLayout` and `setTriggerDescription`; the + strip is 200 × 100 px
  per dial.
- A turn is a press: one tick, one press of the up or down action, through
  the same route as SC Command (game action where it can, key otherwise). A
  dial turned on purpose is a deliberate press under the Developer Terms;
  the strip redrawing from telemetry is only drawing.
- The strip shows a reading from `/api/streamdeck/state`, as live keys do,
  with the same OFFLINE and STALE states.
- **Unmeasured:** how the game's debounce and `RATE_LIMITED` answer a fast
  spin. A dial gives many ticks a second; whether those arrive as presses or
  need gathering into one is the first thing to find out on a real +.

### S5 and S6: recommended order

1. **Get the device strings** (an exported empty profile per deck, from
   Nicolas or a tester). Cheap, and everything else waits on it.
2. **The model table** and the Mini, Neo and + keys as plain keypads. Paging
   already copes, so this is mostly the table, the picker and tests.
3. **+ XL and Galleon** on the same table.
4. **Dials on the +**, only with someone who owns one to turn them: the
   debounce question cannot be answered from here.
5. **The Neo info bar**, last: a nicety, and it needs its own layout.

### S7. StarDeck helper

Settings → Stream Deck gets a *Use StarDeck instead* section:

- Whether StarDeck is installed (`%APPDATA%\Elgato\StreamDeck\Plugins\com.cloudimperiumgames.stardeck.sdPlugin`).
- The Elgato Marketplace link.
- Both user.cfg lines.
- Where its passphrase comes from.
- The commands in the pilot's folders that StarDeck cannot press. For those, our SC
  Command key can be dropped onto a StarDeck page, and its picker can be
  filtered to them.

## Open

- Nicolas's hardware: the 15-key, going by his eleven installed profiles
  (2026-12-19). Nothing beyond it can be tried on a real deck here. StarDeck
  itself is tested only on the +.
- The real triggerable list for this build needs one game session with
  *Game Telemetry Actions* on. Until then S2 cannot say which of our presets
  route through the game.
