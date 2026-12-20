# Voice commands

A light copilot built into the app (1.2.0): say a command and the app presses
the game's key for it. It exists because a pilot does not want to give a button
to everything they use once a session, such as self destruct, all the doors,
power to shields or the mining modules, and still wants those actions at hand.

Since 1.4.61 it covers the Stream Deck: every command the deck can press can
be said, with the few exceptions below and their reasons. See
[Every deck command](#every-deck-command-1460).

Off until turned on, in Settings → Voice & callouts → Voice commands. Windows
only: the recogniser and the key presses are Windows APIs, and on Linux the
block says so.

## How it listens

- **The recogniser** is the desktop one Windows carries (SAPI, "Microsoft
  Speech Recognizer 8.0"), through `System.Speech`. On this PC it is
  `MS-1033-80-DESK`, en-US, found 2026-11-07. It runs on the machine with no
  network and needs no "online speech recognition" switch. It is also what
  VoiceAttack listens with.
- **A closed grammar, not dictation.** The recogniser is told what may be
  said (`VoiceCommands.Grammar()`) and nothing else. Until 1.2.4 that was 50
  fixed sentences, so "power to shields" worked and "full power to the
  shields" did not. Since 1.2.5 each command is a few patterns
  (`PhrasePattern`), `(full|max) power to [the] (shield|shields)`, handed
  to the recogniser as structure, so it costs no more than one sentence.
  Any command may open with "copilot" and end with "please". See the
  vocabulary below.
- **Measured** with the Windows voice speaking into a WAV file, recognised
  against the 1.2.5 grammar (2026-11-07):
  - Long wordings came back at 0.99: "full power to the front shields",
    "divert shields to the rear please", "shields to the right", "full shield
    back", "copilot gear down".
  - Short commands came back at 0.92–0.99, except "mining mode" at 0.75
    (0.93 with the old list). It is still over the bar, but it is the one to
    watch.
  - "What a lovely day" matched nothing.
  - The old list was worse at the long wordings, not just deaf to them. It
    heard "full power to the front shields" as "full power to shields" (0.86),
    which is the wrong action.
  - **"Nav" is not recognised at all**, with the old list or the new one: the
    recogniser has no pronunciation for the word. "Navigation mode" comes back
    at 0.98, so say that.
  - **The cost of a closed grammar:** speech close to a command is pulled
    onto it. "Shields to the side" came back as "shields to the starboard"
    (0.86). A wording that is no command at all ("what a lovely day") is
    dropped; one that is nearly a command may not be.
  - A real voice over game noise will score lower, so the confidence bar
    exists.
- **The bar** is 0.7 for a command (`VoiceCommandSettings.MinConfidence`).
  The wake and sleep phrases need 0.1 more: a wrongly heard command does one
  thing, but a wrongly heard wake leaves every command live.
- **Waking**: say "Quantum Wake copilot on" and commands are acted on until
  "Quantum Wake copilot off" or "copilot off". Waking needs the full phrase,
  so a stray "on" cannot wake it.
- **Push-to-talk** instead, or as well: a stick button (learned by pressing
  it on the page, read through `IJoystickReader`) or a keyboard key (polled
  with `GetAsyncKeyState`). A phrase still counts for 1.5 s after the button is
  let go, because the recogniser hands the result over a beat after the words
  end.
- **Confirm**: self destruct and jettison cargo are not pressed on their own
  phrase. Since 1.4.61 four more wait on "confirm" as well: exit seat, power
  (the whole ship's power toggle), emergency exit and eject. Each is hard to
  take back: being put out of the seat mid-flight, or the ship going dark. The copilot asks "Confirm self destruct?" and presses only on
  "confirm" within 6 s. "Cancel", silence, or anything said while it is not
  listening stands the command down. With push-to-talk, "confirm" itself has
  to be said with the button held (1.2.1): one said with it up, to a wingman,
  cancels rather than fires. Shields off waits on "confirm" too (1.2.5):
  "on" and "off" are a sound apart, and a misheard "on" must not drop the
  shields in a fight.
- **Abort self destruct** presses the same key again, which is how the game
  stops the countdown. With no countdown running, that key *starts* one. So
  abort presses at once only within five minutes of a self destruct this
  copilot confirmed (1.2.5); otherwise it asks "Confirm abort self
  destruct?" first. Five minutes is a generous guess at the countdown, not a
  measured figure. Saying "abort self destruct" while a self destruct waits
  on confirm is a no, not a second question.

## What it understands (1.2.5)

Each line is the main phrase, then the kinds of wording that also work. The
test `Every_wording_belongs_to_one_command_only` spells every pattern out,
more than 5,000 wordings, and fails if any belongs to two commands or is
"confirm" or "cancel".

| Command | Also heard as |
|---|---|
| power to shields | full / max / maximum / all power to (the) shield(s); shields to max; max shields |
| increase shields | increase / raise / boost (the) shields (power); more power to (the) shields; more shields; shields up |
| decrease shields | decrease / lower / reduce (the) shields (power); less power to (the) shields; shields down |
| minimum shields | min / minimum / minimize (the) shields; shields to minimum |
| front, rear, left, right, top, bottom shields | (raise / boost / full / max / more / divert / angle / shift / focus …) (power to) (the) front shields; shields (power) (to) (the) front. Front is also forward / fore / nose; rear is back / aft / stern; left is port; right is starboard; top is dorsal / upper; bottom is belly / ventral / underside |
| balance shields | reset / balance / equalize / center / level (the) shields (faces); even out the shields; shields reset |
| shields on, shields off, toggle shields | shields on / online; turn (the) shields on; enable / activate shields; and the same with off / disable / kill / drop |
| power to weapons, power to engines | the same shapes as shields, with weapons / guns and engines / thrusters; more / less power to …; balance power, reset power |
| gear down, gear up, toggle landing gear | (landing) gear down; deploy / lower / drop (the) (landing) gear; and up / retract / raise |
| gun, mining, salvage, scan, quantum, combat, navigation mode | (switch to / go to / enter / set / engage) … mode; switch to mining; S C M; weapons hot |
| ping, scan target | (radar) ping; send a ping; scan; scan the area · scan (the) target / object / contact / ship |
| mining: laser, switch laser, beam, modules, more / less power | fire / stop / start / toggle (the) (mining) laser; laser on; fracture / extraction mode; beam high; (activate / use) module one; first module; mining power up |
| doors, request landing, jettison, self destruct | open / close / shut (all) (the) doors · request landing / departure / takeoff / clearance, call the tower · jettison / dump / eject (the) cargo · (initiate / start …) self destruct (sequence), abort / stop / cancel self destruct |

"Up" and "down" are deliberately not shield-face words: "shields up" and
"lower shields" are power. "Lower" in "lower the gear" is landing gear,
because there is no "shields" in it.

Audio never reaches the app. It sees only the phrase matched and its score,
keeps the last 40 in memory for the page, and writes none of them to disk.

## Every deck command (1.4.61)

The Stream Deck's commands, all of them, against the voice list. The deck
offers 163 keys (the 144 presets in `integrations/streamdeck/presets.json`, the
13 on-foot actions in `StreamDeckSituation`, and 6 more that `sections.json`
suggests). Those are 145 distinct game actions, since some keys press the same
action under two labels. Live readings are not counted: they show something
and press nothing.

- **137 of the 145 actions can now be said.** There are 142 commands, up from
  48: 94 new ones, with the 48 from before kept word for word. Three deck
  actions are said through an action of the same meaning (`SaidAs`): the
  deck's Set Guns, Mining and Salvage Mode keys are gun, mining and salvage
  mode.
- **8 are left out on purpose** (`VoiceCommands.Unspoken`, each with its
  reason on the record):
  - Space brake, brake and boost. The game does them only while the key is
    held (hold-only in the 5.0.205.33738 catalogue), and a phrase cannot say
    for how long.
  - Free look. It lasts while held, and the mouse does the looking.
  - Tractor beam rotate and throw. The mouse turns the load, and how far it
    is thrown is how long the button is held.
  - Tractor beam Rotate Z + and Z -. Which way each turns has not been
    checked, and a phrase that names a direction must name the right one.
- **A test holds the list.** `Every_deck_key_has_a_phrase_or_a_written_reason`
  reads the three deck files. A key added to the deck later fails it until it
  has a command or a reason, and the failure message proposes the command
  from the deck label.

| Folder | Commands | New in 1.4.61 |
|---|---|---|
| Flight | 19 | 12: flight ready, master mode, quantum jump, request jump, docking, exit seat, speed limiter, acceleration limit up and down, G safe, E S P, proximity assist |
| Combat | 18 | 17: missile mode, guns or missiles, gimbals, target next / in view / hostile / attacker / friendly / component, unlock target, clear pins, hail, decoy, noise, decoupled, arm and reset missiles |
| Ship Systems | 6 | 3: power, engines, weapons toggles |
| Power | 13 | 2: power throttle up and down |
| Shields | 7 | none: the six faces and balance shields, from 1.2.5 |
| Doors | 6 | 4: toggle, lock, unlock, toggle locks |
| Scan | 11 | 8: scan angle wider and narrower, next and previous tab, page and contact |
| Tractor Beam | 6 | 6: pull in, push out, reset rotation, detach, and the ship beam in and out |
| Utilities | 15 | 13: mobiGlas, star map, VTOL, auto land, request loading, lights, night vision, configuration, speed limit up and down, wipe visor, emergency exit, eject |
| Mining | 11 | none |
| Salvage | 16 | 15: the four heads, focus on each, gimbal and its reset, beam axis, beam spacing, structural mode |
| Ground Vehicle | 4 | 4: horn, auto brake, camera, lock rotation |
| On foot | 10 | 10: flashlight, helmet, camera, primary, secondary, sidearm, gadget, holster, fire mode, request rescue |

Some rules apply across the new commands:

- **On and off are both heard.** A toggle accepts "lights on" and "lights
  off", but it presses the toggle either way. Only the gear and the shields
  look at telemetry first, as before.
- **The same words where the pilot is.** "Open mobi glass", "star map" and
  "wipe the visor" press the on-foot action when telemetry says the pilot is
  on foot. "Open mobi glass" and "flight ready" press the vehicle action in a
  ground vehicle (`VoiceCommand.MapIn`). Without telemetry they press the ship
  action, as the deck does.
- **Decoy is tapped, not held.** The game's decoy rule acts on a press and on
  a hold. Voice holds a key with a hold rule for 0.45 s, past the game's hold
  delay, so decoy is given a tap's 0.06 s instead.
- **Bare words are not commands.** "Doors", "lights", "target", "next",
  "fire", "jump", "mode", "lock", "dock" and "map" alone do nothing (a test
  holds this), because those words turn up in comms chatter. "Flares", "decoy"
  and "chaff" are the exceptions, since nobody says them without meaning them.
- **New commands start on.** Any of them can be switched off on the page, one
  at a time or a whole folder at once.

### Settings → Voice & callouts (1.4.61)

The list on the page follows the deck's folders. Each folder starts folded
and shows how many of its commands are on, and how many need a key: the game
does not run them, and there is no keyboard key to press. A switch per folder
turns the whole folder on or off, and a search box finds a command by what is
said, what it does, or its folder. While a search is on, the folder switches
stand aside, since each would reach commands the search hides. A row with no key names the free key the
spare-key box would give it.

### Measured (1.4.61)

`tools/voice-check` speaks each command's main phrase and three of its other
wordings into a WAV file with every English Windows voice on this PC, then
recognises the file against the copilot's own grammar (`WindowsSpeechListener.Compile`).
The voices are David and Zira (desktop SAPI), and David, Mark and Zira
(OneCore); the two Davids score alike. The recogniser's adaptation is
switched off for the run: left on, the same run twice gave Mark 151 and then
139 heard right. With it off, two runs match line for line. It is a
synthesised voice into a file, not a pilot, so the counts compare wordings
with each other rather than predict a session.

The grammar is 433 patterns and loads in 0.2 s. Spoken by five voices, it
produced 2,490 command wordings (2026-12-20):

- **1,784 were heard right, and 31 more under the 0.7 bar.** 631 were heard
  as nothing, and 44 as another command.
- **The 94 new commands** (322 wordings a voice) were heard right as follows:

  | Voice | Right | Under 0.7 | Nothing | Wrong |
  |---|---|---|---|---|
  | David | 270 | 7 | 42 | 3 |
  | Mark | 249 | 8 | 65 | 0 |
  | Zira (OneCore) | 177 | 4 | 139 | 2 |
  | Zira (SAPI) | 161 | 5 | 155 | 1 |

- **A wording that starts with a nasal and is the file's first sound is
  often lost.** "Next tab", "next page" and "next contact" were never heard,
  by any voice, while "copilot next target" came back at 0.93. With "copilot"
  spoken first, David heard 314 of the 322 new wordings right and Mark 315.
  So most of the "nothing" is the harness. A pilot's words rarely start a
  recording, but saying "copilot" first is the advice for these.
- **Zira's "copilot" is heard as "top shields".** That is from before: the
  1.4.59 grammar did it too, for 113 of her 176 prefixed wordings. It is
  written down here, not fixed.
- **Lowest scores heard right**, with "copilot" first:
  - "toggle decoupled mode", 0.61 (Mark);
  - "decoupled mode", 0.62 (David);
  - "focus all", 0.65;
  - "decoy" and "punch out", 0.66.

  "Decoupled" is the weakest new word. "Go decoupled" and "enter decoupled"
  were never heard.
- **Reworded or dropped** because one command was heard as another:

  | Said | Heard as | Score | What changed |
  |---|---|---|---|
  | more power to weapons / guns / engines (David) | lower power throttle | 0.60 to 0.72 | "lower" taken off the power throttle |
  | more missiles | lower shields | 0.87 | dropped |
  | last contact | less power | 0.61, 0.82 | "last" dropped from tab, page and contact; "previous" stays |
  | night vision, night vision on | lights on | 0.68 | bare "night vision" dropped, "toggle night vision" stays |
  | night vision mode | let go of load | 0.70 | dropped |
  | dock ship (Zira) | top shields | 0.72 | dropped; "undock" stays |
  | G safe on (Zira) | jettison cargo | 0.61 | "G safe on / off" dropped |
  | helmet off (Zira) | power off | 0.61 | "helmet on / off" dropped |
  | shield left (Zira) | gimbal locked | 0.70 | "gimbals locked / unlocked" dropped |
  | beam spacing up | beam spacing down | 0.84 | "up / down" dropped, "wider / narrower" stay |
  | next industrial mode (Zira) | let go of load | 0.74 | "let go of the load" dropped from detach |
  | mining power up (Zira) | right head on | 0.62 | "left / right head on / off" dropped |
  | wipe visor (Mark) | weapon off | 0.63 | "weapon on / off" became "weapons power on / off" |

  "E S P on / off" was dropped too: no voice heard it once.
- **Still heard as another command, and kept**:
  - "focus fracture tool" as "top shields" (Zira, 0.72). The other voices
    hear it at 0.94 or better.
  - "switch the camera view" as "set scan mode" (Zira SAPI, 0.64). That is
    under the bar, so it does nothing.
  - "next camera", "next component" and "next scanning contact" as "less
    power" (David, 0.63 to 0.85). Only bare: with "copilot" first, each is
    heard right.
- **Sentences that are no command.** Of 30 sentences spoken by five voices,
  14 were taken for a command over the bar, against 12 with the 1.4.59
  grammar. 13 of the 14 are the sentences taken before: "beam me up" as "beam
  low", "shields to the side", "nice shot" as "less shield", and "contact on
  the scope" as "contact tower". Zira's "contact on the scope" rose from 0.68
  to 0.71, just over the bar. One is new: "let's go mining tonight" was heard
  as "less mining power" (Mark, 0.76). It appeared
  only once "let go of the load" was dropped. That is kept, because the other
  way round Zira's "next industrial mode" detached a tractor load.

### The old commands under the new grammar (1.4.61)

The 48 commands from before, 176 wordings a voice, were spoken against the
1.4.59 grammar and the new one. Two changes are in play:

- **The new phrases.** Against the 1.4.59 phrases built the same way, 1
  wording got worse and 7 got better. The worse one is Zira SAPI's "minimize
  the shields": heard as nothing before, it is now heard as "right shields"
  at 0.74. It was already heard that way by her OneCore voice.
- **The way the grammar is built.** 1.4.61 builds it as an SRGS document
  rather than with GrammarBuilder. GrammarBuilder merges parts that read
  alike, and three scan commands as first written made it refuse the whole
  grammar with "'' rule reference not defined in this grammar". The listener
  would have heard nothing at all. The OcrTests suite now loads the whole
  grammar, and those three patterns, into the recogniser. The switch is not
  neutral, and the change is measured against what 1.4.59 shipped:
  - In all, 12 wordings were heard worse and 15 better.
  - David's "maximum power to the shields / weapons / thrusters" used to be
    heard as "less power to …" at 0.999. It is now heard right at about 0.93.
  - **The cost is "more power to weapons / engines".** Mark now hears them as
    "power to weapons / engines" (0.75 to 0.82), which sets that power to
    maximum instead of raising it a step. Zira SAPI's seven "more power to …"
    wordings went from 0.999 to nothing or wrong.

  Per voice, the counts heard right went from 150 to 153 for David, 148 to
  146 for Mark, 100 to 102 for Zira, and 109 to 103 for Zira SAPI. Two other
  ways of writing the SRGS were tried: an optional part as a choice with an
  empty option, and runs of words as one piece of text. Neither moved a single
  count.

## What it says

Every answer is in the recorded callout voice, Bella (Kokoro `af_bella`), as
one clip a sentence (1.2.2):

- The wake and sleep replies.
- Each command's reply, and the two confirm prompts.
- "Cancelled", "Can't press that" and "Game not in front".

That was 31 clips, about 0.2 MB, recorded by `tools/voice-pack/make-pack.mjs`
from the list in `VoiceCommands.Spoken()`. 1.4.61's commands brought 83 more:
a reply each where none could be shared ("Next" and "Previous" serve the scan
screen's tabs, pages and contacts), and the four new confirm prompts. The pack
grew from 4,034,042 to 4,470,902 bytes (+436,860), and the exe grows by about
as much, since AAC does not compress further. A test fails if a sentence there
has no clip, so no reply drops to the Windows voice mid-session.

Hull and rock names cannot be held by a test: the ship book is built from the
community dataset, which only an install has. 4.10.3 added 13 hulls with no
clip, found by ear (1.2.42). Since 1.2.56 the CLI's report ends with a
**Voice pack** section that checks every name `--voice-names` prints against
the pack - 231 hulls and 36 rocks on this install on 16 November 2026, none
missing - and lists any that would be said in the Windows voice. Run it after
a patch; `! not recorded` should read 0, like `! unmatched known tags`.

The recordings were checked by recognising each one back against the list of
replies. 25 of the 31 came back as written. The other six came back empty
rather than as another reply: "Copilot on", "Combat mode", "Nav mode",
"Ping", "Module one" and "More power". They are as long and as loud as the
rest. Dictation is no oracle either, since it heard "Module two", which
passed at 0.95, as "Don Schultz you". So the six are unconfirmed rather than
known bad, and each command's Hear it button is how to listen.

## How it presses

- **Which key.** `VoiceBinding.Plan` takes, in order:
  1. The pilot's own keyboard binding from the live `actionmaps.xml`.
  2. "Cleared" when the pilot took the key away.
  3. The game's default from `defaultProfile.xml`.
  4. "Not bound".

  A chord carries its device prefix once, on the first part (`kb1_rctrl+np_5`),
  so the device is read from there.
- **How long.** From the game's own activation rules, which 1.2.0 reads out
  of the `ActivationModes` block at the top of `defaultProfile.xml` (18 modes
  on this install) and from the rules some actions spell out inline:

  | Rule | Game's threshold | Held for |
  |---|---|---|
  | `press`, `tap` (release within 0.25 s) | — | 0.06 s |
  | `delayed_press_medium` (self destruct) | 0.5 s | 0.7 s |
  | inline `onHold=1 holdTriggerDelay=0.25` (shields to max) | 0.25 s | 0.45 s |
  | `double_tap` | two presses | twice, 80 ms apart |

  A command that runs while held, such as "scan target", holds for its own
  time instead. The 3 s for a scan is a first guess, not a measurement.
- **By scan code.** `SendInput` with `KEYEVENTF_SCANCODE`, not virtual keys.
  The game binds the key's place on the board, so on an AZERTY keyboard the
  game's `a` is the key printed Q, and a scan code presses the key the game
  means. The extended keys (Right Alt and Right Ctrl, the arrows, Insert,
  Delete, Home, End, Page Up and Down, Numpad / and Numpad Enter) share codes
  with numpad or left-hand keys and are sent with the E0 flag. Mouse buttons
  1 to 5 can be pressed. The mouse wheel and stick buttons cannot. Since
  1.2.90 the plan also uses an action's mouse button when it has no keyboard
  key. The pilot's own mouse binding is used first, then the game's default.
  The keyboard still wins whenever an action has both.
- **Only into the game.** The window in front is checked to be Star Citizen
  (title and the `CryENGINE` class) immediately before every key goes down.
  With the game not running the press is refused, as checked on this PC.
  Keys come up in reverse order in a `finally`, so a key is never left held.

### Through the game first (1.3.54)

In Star Citizen 5.0, with game telemetry on and streaming, a heard command is
first sent to the game's own action call, and the key below is pressed only
when the game cannot run it. Through the game a command needs no key and no
focus. The heard list says which happened: "Done in the game", "The game
said no" with its reason (pressing the key then would only do what else that
key does where you are), or the key pressed with "not through the game" and
why. A command with an explicit hold (ping 0.2 s, scan 3 s) goes to the game
only if the game can hold that action; otherwise the key holds it as before.
On the Voice page a command the game runs shows "the game", or "the game,
else" its key, and is not offered a spare key. The rules are the deck's:
[stream-deck.md](stream-deck.md#presses-through-the-game-1354).

## What it can press on this install

As it was in 1.2.0, against this install's catalogue and Nicolas's
`actionmaps.xml` on 2026-11-07, 13 of the 24 commands pressed a key:

- **Can press:**
  - The mining set: mining and salvage mode, both on M; laser, switch laser,
    beam, modules 1–3 and jettison.
  - Scan mode, ping, power to shields, request landing, and self destruct and
    its abort.
- **Only on a stick:** guns, combat and nav mode, scan target, less power,
  and the doors. Each says which button it is on.
- **No key at all:** quantum mode.
- **On the mouse wheel:** more power.

With the 1.2.5 commands, against the same files, 27 of 47 press a key.
The power set (shields, weapons and engines on F5–F8) and toggle shields (O)
are all bound by default. More power is still on the mouse wheel. The other
19 have no keyboard key:

- The eight from 1.2.0: guns, quantum, combat and nav mode, scan target,
  less power, and both door commands.
- The six shield faces, shield reset, and shields on and off. They are on
  his sticks: js4's hat and buttons 11–13, and js6 buttons 16 and 18.
- Gear down and gear up, which are on nothing. Checked again 2026-11-29 with
  the CLI's `--keys`: Deploy and Retract have no keyboard, stick or gamepad
  default, and the Toggle is on N (a tap) and on his Warthog button 26.

### Gear by telemetry (1.2.72)

With Settings → Game telemetry on and a frame from the last 2 seconds, gear
down and gear up look at `vehicle.state.flight.state.gear` before pressing
anything (docs/telemetry.md):

- **Already there, or on its way** (DEPLOYED or DEPLOYING for "gear down"):
  nothing is pressed. The reply is still "Gear down", because that is now
  true, and the Log page says "The gear is already down (telemetry): nothing
  pressed." A toggle while the gear moves would only send it back.
- **The other way, and no key of its own**: the landing gear toggle is pressed
  instead. That is N by default, which is why gear down now works on an
  install that never gave Deploy a key. The Log page adds "the toggle,
  because telemetry showed the gear was up".
- **A key of its own**: that key, as before. Deploy only ever lowers the gear,
  so a pilot's own binding stays the better key.
- **No telemetry, on foot, or a value it does not know**: exactly what it did
  before 1.2.72.

The page shows "checks the gear first" beside both while telemetry is on, and
the toggle's key in place of "no keyboard key". The rule is `VoiceStateGuards`
in Data, a pure function the service calls, so it is tested without a
microphone.

### Shields by telemetry (1.2.79)

Shields on and off follow the same rule from
`vehicle.state.power.shield_generators`: already on presses nothing, and off
with no key of its own presses Toggle Power - Shields, which is O by default.
On this install (checked with `--keys` 2026-11-29) Set Shields Power On has no
keyboard key, only his F16 MFD button 16, so voice "shields on" could not press
anything before.

The field has **not** been seen changing. It read true in a Hull B with its
shields up, and it is taken at its name. It went in before being seen because
the cost of being wrong is bounded:

- A pilot's own key for Set On or Off is still used, and it only ever sets
  the state asked for.
- If the field stayed true whatever the shields did, "shields on" would say
  "already on" and press nothing, which is what it did before 1.2.79.
- "Shields off" still waits for "confirm" before pressing the toggle.

A recording that switches the shields off and on will settle it.

### Next mode, for 4.10.3 (1.2.25)

The 4.10.3 PTU (4.10.200.38406, surveyed 2026-11-10 against LIVE 4.10.197)
takes M off `v_toggle_mining_mode` and `v_toggle_salvage_mode` and gives
it to a new action, `v_cycle_industrial_mode` - "Cycle Industrial Operator
Modes" - which steps through the operator modes. "Next mode" ("cycle
industrial mode", "next operator mode") presses it.

- **On LIVE 4.10.2** the action does not exist; the command says "This
  version of the game has no v_cycle_industrial_mode action" and presses
  nothing, and mining and salvage mode go on pressing M.
- **On 4.10.3** mining and salvage mode have no key, so they land in the
  spare-key list below like any unbound command; next mode presses M.
- Its reply, "Next mode", is one more clip in Bella's pack, recorded with
  `tools/voice-pack/make-pack.mjs` - which keeps every clip already there.

### Spare keys (1.2.5)

Since 1.2.90 the same free keys are also offered on Settings → Controls →
Keyboard & mouse, together with the MFD's and the Stream Deck's, all found
in one pass. See [joystick-mapping.md](joystick-mapping.md#built-keyboard--mouse-1289-1290).

Settings → Voice commands lists the commands with no keyboard key and offers
a free key for each (`VoiceBinding.SpareKeys`):

- **Which keys:** right Ctrl, then right Alt, with numpad 1–0 then F1–F12.
  The game leaves these chords free by default.
- **What is skipped:** any chord already used, by any of the game's 1,103
  default actions or by the pilot's profile. A key given to a voice command
  would be taken off that action, because a binding moves an exact input. A
  modifier bound on its own anywhere is not used at all, since holding it
  would fire that action as well.
- **What gets a key:** only a command with no keyboard key, whether it was
  never bound, is on a stick only, or was cleared. A key the app cannot press
  (the mouse wheel) is left as the pilot set it, and so is a stick binding: a
  keyboard key is added beside it.
- **How it is written:** through `/api/controls/bindings`, the same path as
  the Controls page. With the game closed, the profile is backed up and then
  rewritten. With it running, an import file `quantumwake-voice` is written
  for the keybinding screen or `pp_rebindkeys`.
- **On his files** it proposes 19 keys: RCtrl + Numpad 1–0 and RCtrl +
  F1–F9. Guns, quantum, combat and nav mode, scan target, less power, the
  doors, gear, the faces, shield reset and shields on/off.

**Chords written modifier-last** are pressed modifier first since 1.2.5.
The game writes Shields Decrease as `f7+lalt`, and pressing in written
order put F7 down alone first, which is Shields Increase.

## The licence

The live-screen reading in [screen-insight.md](screen-insight.md) holds that
no input is ever generated. Voice commands are a separate switch, and they are
the one part of the app that does send input. So the ToS clause on "'auto'
software programs, 'macro' software programs" applies here in a way it does
not to the screen.

What the feature does to stay on the right side of it:

- One spoken command presses one action's key once, the way the pilot's hand
  would.
- Nothing is chained, repeated or timed to gain an edge.
- Nothing is pressed into any window but the game's.

VoiceAttack is used openly with Star Citizen to do exactly this. Whether CIG
has said anything about it was not checked when this was written. That is
open, and the switch's own text says what it does.

## Not yet measured

- **Whether the game takes the keys.** Nothing has been pressed into a
  running game yet. The first test is one command.
- **The keyboard layout.** Scan codes should be right on a French layout,
  but that is unverified.
- **Elevation.** If the game runs as administrator and the app does not,
  Windows drops the keys without saying so (UIPI), and nothing in the app can
  see that.
- **Recognition with a real voice** through a headset, with the game running.
  Every 1.4.61 figure above is a Windows voice into a file. No microphone,
  no game noise, and none of the 94 new commands has been said to a running
  game.
- **Shield faces on a given ship.** The actions are in the 4.10 controls
  file and Nicolas has them on a stick, but whether a ship has faces to raise
  is the game's to say.
- **Chords on RCtrl** pressed by SendInput: the game tells LAlt+F7 from F7,
  so RCtrl + F1 should not open the mobiGlas, but this has not been tried.
