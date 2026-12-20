// The live keys the app can draw (1.3.55): the same list as StreamDeckLive.Items in the
// app, which a test holds this file to. Plain script, like commands.js, so it loads both
// in Node and as a <script> in the Property Inspector.
globalThis.SC_LIVE = [
 {
  "id": "speed",
  "title": "Speed",
  "kind": "gauge",
  "style": "bar",
  "description": "Speed in m/s; the bar's full scale is the first of 50 to 2,500 m/s it sits under."
 },
 {
  "id": "altitude",
  "title": "Altitude",
  "kind": "gauge",
  "style": "number",
  "description": "Altitude above the planet, sent only near one."
 },
 {
  "id": "radar-altitude",
  "title": "Radar altitude",
  "kind": "gauge",
  "style": "bar",
  "description": "Height above the ground, the bar to 1 km; NO GROUND out of range. Pressed, the landing gear."
 },
 {
  "id": "vertical-speed",
  "title": "Vertical speed",
  "kind": "gauge",
  "style": "number",
  "description": "Climb or sink in m/s."
 },
 {
  "id": "heading",
  "title": "Heading",
  "kind": "gauge",
  "style": "tape",
  "description": "Compass heading in degrees, on a tape that slides as you turn."
 },
 {
  "id": "g-force",
  "title": "G force",
  "kind": "gauge",
  "style": "ring",
  "description": "G now, the ring to 10 G; red past 7."
 },
 {
  "id": "hydrogen",
  "title": "Hydrogen fuel",
  "kind": "gauge",
  "style": "bar",
  "description": "Hydrogen left; amber under 25%, red under 12%."
 },
 {
  "id": "quantum-fuel",
  "title": "Quantum fuel",
  "kind": "gauge",
  "style": "bar",
  "description": "Quantum fuel left; amber under 25%, red under 12%."
 },
 {
  "id": "boost",
  "title": "Boost reserve",
  "kind": "gauge",
  "style": "ring",
  "description": "Boost reserve; amber under 40%, red under 20%."
 },
 {
  "id": "shields",
  "title": "Shields",
  "kind": "gauge",
  "style": "ring",
  "description": "Shield level; amber under half, red under a quarter. Pressed, shield power."
 },
 {
  "id": "hull",
  "title": "Hull",
  "kind": "gauge",
  "style": "ring",
  "description": "Hull health; amber under half, red under a quarter, as the Hull critical callout."
 },
 {
  "id": "decoys",
  "title": "Decoys",
  "kind": "gauge",
  "style": "number",
  "description": "Decoys left, amber at 3 or fewer. Pressed, launches one."
 },
 {
  "id": "noise",
  "title": "Noise",
  "kind": "gauge",
  "style": "number",
  "description": "Noise left, amber at 3 or fewer. Pressed, launches one."
 },
 {
  "id": "status",
  "title": "Ship status",
  "kind": "status",
  "style": "bars",
  "description": "Shields, hull, hydrogen and quantum fuel as four bars."
 },
 {
  "id": "annunciator",
  "title": "Warning lights",
  "kind": "annunciator",
  "style": "lamps",
  "description": "The ten warning lights in the game's order: green nominal, amber minor, red major, dark when not sent."
 },
 {
  "id": "modes",
  "title": "Modes",
  "kind": "text",
  "style": "text",
  "description": "Master mode and operator mode. Pressed, NAV / SCM."
 },
 {
  "id": "quantum",
  "title": "Quantum drive",
  "kind": "text",
  "style": "text",
  "description": "Quantum drive state, destination and ETA. Pressed, the quantum jump."
 },
 {
  "id": "mission",
  "title": "Mission",
  "kind": "text",
  "style": "text",
  "description": "The tracked contract: title, objectives done and time left."
 },
 {
  "id": "location",
  "title": "Location",
  "kind": "text",
  "style": "text",
  "description": "Where you are, innermost place first, with the jurisdiction."
 },
 {
  "id": "pilot",
  "title": "Pilot",
  "kind": "text",
  "style": "text",
  "description": "CrimeStat, amber above 0, and your handle."
 },
 {
  "id": "health",
  "title": "Health",
  "kind": "gauge",
  "style": "ring",
  "description": "Your health; amber under 75%, red under 37%."
 },
 {
  "id": "oxygen",
  "title": "Oxygen",
  "kind": "gauge",
  "style": "ring",
  "description": "Suit oxygen; amber under 50%, red under 25%."
 },
 {
  "id": "food",
  "title": "Food",
  "kind": "gauge",
  "style": "bar",
  "description": "The game's hunger, counting down; amber under 30%, red under 15%."
 },
 {
  "id": "water",
  "title": "Water",
  "kind": "gauge",
  "style": "bar",
  "description": "The game's thirst, counting down; amber under 30%, red under 15%."
 },
 {
  "id": "heart",
  "title": "Heart rate",
  "kind": "gauge",
  "style": "graph",
  "description": "Heart rate in beats a minute."
 },
 {
  "id": "balance",
  "title": "aUEC",
  "kind": "gauge",
  "style": "number",
  "description": "Money on hand, as the game reports it."
 },
 {
  "id": "game",
  "title": "Game",
  "kind": "text",
  "style": "text",
  "description": "In game, loading or at the menu, with frames a second when the game sends them."
 },
 {
  "id": "fps",
  "title": "Frame rate",
  "kind": "gauge",
  "style": "graph",
  "description": "Frames a second; only while Game Telemetry Debug Info is on in the game."
 },
 {
  "id": "ping",
  "title": "Ping",
  "kind": "gauge",
  "style": "graph",
  "description": "Round trip to the server in ms; only with Game Telemetry Debug Info on."
 },
 {
  "id": "pips-weapons",
  "title": "Weapon pips",
  "kind": "pips",
  "style": "pips",
  "description": "Pips lit on weapons out of the column's room, read off the ship's power screen; pressing it adds one. Needs the screen marked in Log → Read from the game."
 },
 {
  "id": "pips-thrusters",
  "title": "Thruster pips",
  "kind": "pips",
  "style": "pips",
  "description": "Pips lit on thrusters out of the column's room, read off the ship's power screen; pressing it adds one. Needs the screen marked in Log → Read from the game."
 },
 {
  "id": "pips-shields",
  "title": "Shield pips",
  "kind": "pips",
  "style": "pips",
  "description": "Pips lit on shields out of the column's room, read off the ship's power screen; pressing it adds one. Needs the screen marked in Log → Read from the game."
 },
 {
  "id": "power",
  "title": "Power",
  "kind": "status",
  "style": "columns",
  "description": "Every column of the ship's power screen, side by side as the game draws them, with OUTPUT. Needs the screen marked in Log → Read from the game."
 }
];
