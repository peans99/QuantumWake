# The 3D map (1.4.68)

"I would like an alternate 3d map version for the web version" (Nicolas,
2026-12-30). The day before, the live map was scoped to the flat map we had;
this is the other one, beside it. The Map page has a **Flat / 3D** switch next
to the system picker. Flat stays the default and the choice is remembered per
browser.

## Why it is not just the flat map tilted

The starmap of 2026-12-30 was measured before anything was drawn.

- **A system is flat.** All 11 planets and 18 moons, and Nyx's belts, have a
  height of exactly zero. Tilting that gives a disc seen from the side.
- **Some places are not in the plane.** Stanton's gateways: Nyx 20.2 Gm above
  it, Terra 4.3 Gm and Pyro 2.7 Gm below. In Pyro nothing named is more than
  0.92 Gm off. The map drops a dotted line from such a place to the plane.
- **Places on a planet have real spots.** The starmap's `Size` is the body's
  radius in metres: on 25 of the 27 bodies with places, the places' median
  distance from the centre is within half a percent of it (Hurston 1.0010). The
  other two are Ignis at 1.007 and Crusader at 1.011, whose places float.

The last is what 3D is for. The flat map fans a planet's places out in a ring,
because it has nowhere else to put them. Here Lorville and HDMS-Edmond are where
they are on Hurston.

## What it shows

- **One scale, all the way in.** The system, its belts, a planet as a globe and
  the outposts on it, at true distances and sizes. Nothing is enlarged: a planet
  too small to see is a dot of fixed size, and stands for its places until they
  come apart on the way in. `+3` after a name is three more on the same pixels.
- **The rest of the starmap.** The atlas holds what the logs and the gazetteer
  name: 116 places in Stanton. The starmap shows 311 more there, 61 in Pyro and
  3 in Nyx, the gateways and most outposts among them. Those are drawn as
  outlines and say they come from the star map alone. Places the game hides, or
  that cannot be jumped to, are left out.
- **The same map otherwise.** Search, services, focus, price shading, the plan,
  your Points, the last `/showlocation`, YOU ARE HERE and the live jump of
  [live-map.md](live-map.md) all apply, from the same code.

Drag turns, the wheel zooms to what is under the pointer, right-drag pans, a
click on a planet flies there and on a place opens its card.
The camera controls zoom around the centre of the view or return to an
overhead view of the system. The ruler shows the scale at the camera's focus.

## What it does not pretend

- **Which side faces the star.** Planets turn in the game and the starmap does
  not say when its spots were taken. Places are right for each other on their
  globe and nothing more, so the light comes from over your shoulder and no
  night side is drawn. A Point marked on the ground may sit off for the same
  reason.
- **What a planet looks like.** The surface patterns and lighting are
  illustrations. Surface markers use the starmap's positions.
- **Places with no spot.** 49 in Stanton (GrimHEX was a fiftieth until "Grim
  HEX" was read as the same name) are counted in the line above the map and
  stay on the flat one. If you are at one, the marker says *somewhere on* its
  planet. A place in open space with only a range keeps the flat map's dashed
  estimate ring.

**The two maps are mirror images.** The flat map draws the starmap's Y downward,
as a page does; the 3D one keeps the game's axes as they are, seen from above.
A mirrored globe would put every outpost on the wrong side of its neighbour, so
3D could not follow the flat one.

## How it is drawn

`web/map3d.js` on the three.js already vendored for the ship viewer, loaded the
first time 3D is chosen. `app.js` decides what is on the map (`map3dModel`,
`map3dLive`) and hands over lists.

- Positions stay in doubles and go to the GPU relative to the point looked at.
  A float has seven digits, and Hurston is 1 Mm across a 43 Gm system.
- Marks, names and lines are on a 2D canvas above the WebGL one, so they keep
  one size and use the flat map's own icons.
- It draws on change only: 0 draws in two seconds of a still map. Leaving 3D
  gives the WebGL context back.
- No WebGL: a notice, and the flat map. Not offered in the overlay, where it
  would take the game's own GPU, nor for the jump network, which has no
  coordinates.

It needs a community dataset fetched by 1.4.68 or later (Refresh in Settings).
With an older one the planets are dots and the line above the map says so.

## Checked

`Map3dTests` and `Map3dModuleTests` (19) cover the choosing and the arithmetic,
not the picture: WebGL is not in the harness. The picture was looked at in
headless Chrome with software WebGL, on a copy of his data: all three systems,
Hurston from the whole system down to the ground, a search, a staged jump, and
the switch back. Zooming keeps the ground under the pointer: an outpost pointed
at moved 3 px in three notches, against 54 before the correction was repeated.
**Not checked:** a real graphics card, a touch screen, or a real jump.
