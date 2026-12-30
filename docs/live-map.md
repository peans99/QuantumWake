# The live map (1.4.67)

"We need to fill our feature gap on look and feel map marker and beacon"
(Nicolas, 2026-12-29), against Spooner Systems 0.2.13, whose map follows the
ship and draws the jump as it is made. His scoping, the same day: the live map
look first, on the flat map we have rather than a 3D one; beacons and danger
reports left out, because they need a server other pilots share and Quantum
Wake has none. Markers on the map, Guide me, share codes and a last-death
marker were offered and not picked yet.

## What it shows

- **The ship on the jump line.** The map already drew a dashed line from where
  the log last put you to where a jump was going. While the Map is up it now
  reads `/api/telemetry` - the reading the MFD's QUANTUM page draws - and puts a
  ship mark on that line at the share of the distance covered, with the covered
  part solid. Lining up holds it at the start. The mark is moved, never rebuilt,
  so the dashes keep marching.
- **A card over the map** (top right): IN QUANTUM TO, the destination, the time
  to go in large figures, a bar, the distance left of the whole, and where the
  jump began; ALIGNING FOR with the calibration while the drive lines up;
  ARRIVED AT or DROPPED OUT SHORT OF for eight seconds after.
- **Between jumps, the same card is the place you are at**: its body and
  system, the service chips the map's filters use, and what the game's own star
  map lists there, with Centre and Details. It says where that comes from: the
  last place the game named, not a radar fix.
- **Corner marks on the frame**, so the map reads as an instrument.

## What it does not pretend

- **Ends are matched by name.** The stream names places; the atlas keys them by
  id. A name the atlas does not hold draws no line, and the card says *Not on
  this map* rather than pointing at the nearest spelling. A destination in
  another system says which, with a button to show that system.
- **The ship's place on the line is distance, not position.** The line joins two
  map nodes laid out for reading; the mark is the share of the jump flown, the
  same figure as the MFD's bar. The stream sends no coordinates.
- **Open space is said as such.** A jump begun where the location named only
  the system reads *From open space - Stanton*.
- **No stream, no jump.** A reading older than two seconds is not live
  (`QwMfd.feedHealth`), so the card falls back to the place you are at.

## Pace

Twice a second while a jump is on, every two seconds otherwise, and only while
the Map is the page showing and the window is visible: the same reading the MFD
asks for, from the server's own copy of the latest frame, so it costs the game
nothing.

## Checked

`MapLiveTests` (9): the ship at 75% of a 100-unit line for 10 of 40 Gm left,
moved without being rebuilt, held at the start while aligning; unknown
destination; the atlas landing after the card; a destination in another system;
the place card; a stale stream; a closed card staying closed until it has
something new. Rendered against a copy of his data with a staged Levski to
Pyro Gateway jump, and once by accident against his real jump to microTech
from open space in Stanton, which the test server read from the running game.
