# The 3D view — ships, vehicles, weapons and armour from the install's own models

![The F7C-M Super Hornet Mk II in the 3D view, with its loadout list](images/ship3d.png)

![Fleet in 3D: the owned ships side by side, smallest first](images/fleet3d.png)

![The size comparison with five ships](images/compare.png)

![An armour set opened from the Armoury](images/armour3d.png)

Built for 0.21.0 to 0.21.9 (2026-11-03) against 4.10.2 LIVE, build 12913470.
Everything the view draws is read out of `Data.p4k` on this machine; nothing
is downloaded. The code is `Quantumwake.Core/GameData/GameModels.cs` (what can
be drawn), `ModelMesh.cs` (how a model is packed), `ModelMaterials.cs`, the
server's `ModelEndpoints.cs`, and `web/viewer3d.js` on three.js r170, vendored
under `web/vendor/three/`.

---

## Where a ship comes from

A ship's vehicle file - `Scripts/Entities/Vehicles/Implementations/Xml/DRAK_Corsair.xml`,
which lays its parts out - is one of the archive's encrypted entries, and the
app does not open it. It does not need to:

- the entity's `SGeometryResourceParams` names the hull model;
- the hull model carries every hardpoint as a named node with its transform -
  the Corsair's has 87;
- the entity's default loadout says what fills each port, and each item's own
  record names its model;
- turrets and racks have loadouts of their own, so a manned turret holding two
  S2 gimbals holding two guns resolves the same way, one level down.

An FPS weapon is the same chain with one twist: some ports attach at a bone
whose name is not the port's (a rifle's `magazine_attach` port hangs off its
`magAttach` bone). The catalogue keeps those as `Helpers`; a port not listed
attaches at the node of its own name, as every ship's do.

Armour opens as the whole suit. A helmet, torso, arms or legs brings the rest
of its set in the same colourway where the files have it; a Full suit box
shows the piece alone.

## What the page lists

![Reference: 3D models, by maker](images/models.png)

`/api/models/list` is the hulls a pilot can fly and the personal weapons that
have a name in the game's text. The rest - NPC variants and test pieces - share
a model with a named one and are left off the list, though `/api/models/find`
will still resolve any class the log names so the Garage and the Armoury can
open their own.

## The pipeline, and what it costs

Nothing runs at start-up. The first model opened pays twice: the archive index
(about 1.4 s here) and the catalogue (2.8 s the first time, then a file under
the channel's data folder, `models\catalogue.json`). Both are kept for the
life of the server after that.

A model is packed once and kept on disk as `models\<stamp>-<version>\<sha>.qwm`,
where the stamp is the archive's write time and the version is
`ModelMesh.Version` (3 at 0.21.9), so a patch or a packer change re-packs
rather than serving a stale file. Textures are not kept: reading one out of the
archive is a ZStd inflate and a concatenation of its split mip chain, and the
browser keeps them itself.

### The packed mesh, `QWM1`

The layout `ModelMesh.cs` documents and `web/viewer3d.js` reads back:

| offset | what |
|---|---|
| 0 | `QWM1` |
| 4 | header length, 32-bit |
| 8 | the header as JSON - vertex and index counts, material files, nodes (name, parent, matrix, helper flag), subsets (node, file, sub-material, first index, count) - padded to four bytes |
| then | positions, three 32-bit floats a vertex |
| then | normals, four signed bytes a vertex (the fourth unused, so every vertex starts aligned) |
| then | texture coordinates, two floats a vertex |
| then | 32-bit indices |

What the game never draws is left out at packing time rather than on the page:
the damaged variants of every panel (the Corsair's hull carries nine `_damage`
nodes, 75,000 triangles that only show once it is shot up), physics proxies,
and sub-materials whose shader is `NoDraw`. The vertices only those used are
dropped with them. A `.cdf` is a character - a skeleton and skinned parts,
which is how the Corsair's main thrusters are built - and its parts are drawn
in their rest pose under a node named for the attachment.

### Textures

A DDS goes to the graphics card still block-compressed, read straight from its
header: legacy fourCCs `DXT1`, `DXT3`, `DXT5`, `ATI1`/`BC4U`, `ATI2`/`BC5U`, and
`DX10` headers by DXGI format (BC1 to BC7, with the sRGB variants recognised
and the signed BC4/BC5 told from the unsigned). A format the GPU does not
report support for comes back null and the material falls back to its colour,
rather than uploading something the driver would refuse. The default ceiling
is 2048 pixels across; High and Ultra in the view raise it.

## Materials, and what is approximated

The game paints a hull from a palette of three colours laid over tileable
panel textures, with a normal map and a gloss map beside each. The view draws
exactly that - panels, normals, gloss, image lighting, ambient occlusion - and
a paint is that same hull with another palette, which is why the picker lists
every livery the files hold for it (ten for the Corsair). What it does not draw
is the engine's own: wear, dirt, decal stencils and parallax. A hull looks
cleaner in the view than in game, and the page says so.

**Interior.** Each studio names the inside of a hull its own way: an `Int_`
prefix (`int_metal_c`, `Int_Decal_POM_A`), an `_INT` suffix
(`Paint_DarkGrey_INT`, `Glass_INT` on the Cutlass) or `internal_` (the frame
and piping in the Avenger, Cutlass, Constellation and Carrack hulls, and the
`Damage_Internals_` under the Avenger's panels). Matching `Int_` alone left the
Interior box with nothing to switch on most hulls; the rule now is any of
those, or `interior` anywhere. Most cockpits and cabins are not in a hull's own
files at all - the game loads them separately - so the box is greyed out, with
a note, on a model that has nothing inside to show.

## Sizes

Compare sizes stands ships in a row and measures each on the model as drawn,
guns and landing gear included, so a figure can read a little over the
brochure: the Constellation Andromeda comes out 61.6 × 26.5 × 14.3 m against
the 61 × 26 × 14 RSI gives, and the Carrack 126 m. The axes are CryEngine's -
Z up, the nose along +Y - turned to three.js's Y-up once, at the root.

## Drawing only when something changes

With effects on, a frame costs about 12 ms on this machine's RTX 5080, and
drawing one for every display refresh - as the view first did - kept up to
0.8 s of each second busy on the graphics card for a model that was not
moving. The view now draws on change only; left still, it draws nothing, which
leaves the card to the game when both are running.

## The outline traced from a model

A hull whose files carry no picture of its own (36 names on 5.0, the
Constellation Mk V Centaurus among them, docs/datacore.md) is drawn on the
Now page, the MFD's FLIGHT, SHIELDS, SHIP and Target pages, the cockpit
display (its ship and its Target card), and the Fleet, Hangar gallery and
Garage cards (1.4.48) by an outline traced from this same model: `HullSilhouette` in
`Quantumwake.Core/GameData`, served by `/api/fleet/outline/<class>`. It reads
the packed meshes above, assembles the stock loadout the way `attach` does
(a port's helper name first, then its own; an empty mount passes its parts
down; the scene endpoint's rule for which parts show) and fills the
triangles from above. It is made on the server and kept, not drawn in the
page: the outline is on tablets, phones and a window beside the game, where
a 50 MB hull and a WebGL context for a 236-pixel shape would cost more than
the shape, and the digest never opens a model. Node parents can come after
their children - the Mk V's `geo_body`, node 0, hangs from node 151 - so
transforms are resolved by following the parent, not by table order.

A target is drawn by it only when the reader gives the lock a class: a
printed name, or a guess at 60% or better, the rule the Target page already
had for icons. A guess is drawn fainter on the MFD (70%) and the cockpit
display (60%), beside words that say "Likely"; odds closer than that give no
class, and the plain mark or no picture stays. A Fleet card learns from
`X-Outline-From` whether it got a trace and says so in its title rather than
calling it the game's silhouette.

### Many at once

The Fleet page asks for every card's outline together. On a copy of a real
install's data (23 hulls flown, 12 without an icon), all twelve first traces
at once, with the model catalogue already loaded, took 2.0 s and put the
server's working set up 1.0 GB (1.46 to 2.46 GB); four at a time 3.0 s and
0.7 GB; two at a time 4.9 s and 0.5 GB (1.28 to 1.82). With the catalogue
still to load the first time, about 5 s of the wait whatever the limit, it
was 10.6 s and 3.1 GB all at once against 9.2 s and 1.8 GB two at a time.
One at a time, a first trace of those twelve took 0.25 to 1.26 s. Nothing
else waited in any run: a status request polled every 100 ms never took over
213 ms. It happens once per hull per patch, on a machine that may be running
the game, so `ModelLibrary` traces two at a time (`OnceEach`, 1.4.48): a
fleet of dozens costs seconds, not gigabytes. A hull traced before is a file
and skips the queue; the second visit answered all twelve in under 30 ms.

### Not on the Hangar's scale drawing

The Hangar's *To scale* view fits each picture into the bounding box the
game files give the hull (length by beam), as it does an icon. The trace is
the model as it is posed, with its stock loadout, so whether it agrees with
that box is the hull's luck. Measured against the trace's own extent in
metres, the twelve hulls of that fleet without an icon:

| Hull | Trace, m | Game's box, m | Fitted, drawn length |
|---|---|---|---|
| Constellation Mk V Centaurus | 82.2 × 46.7 | 82.5 × 47.5 | 82.5 |
| Intrepid | 23.1 × 20.3 | 23.1 × 20.2 | 22.9 |
| Meteor | 29.7 × 16.8 | 30 × 17 | 30 |
| Skylark | 6.8 × 6.1 | 7 × 6.5 | 7 |
| Spirit C1 | 46.7 × 45.2 | 44 × 47.5 | 44 |
| Ironclad | 119.1 × 42.8 | 117 × 50 | 117 |
| Aurora Mk II | 27.4 × 10.7 | 27.4 × 27.7 | 27.4 |
| Hermes | 67.3 × 55.1 | 58 × 73 | 58 |
| Command Module | 26.9 × 10.5 | 20 × 16 | 20 |
| Pulse | 2.5 × 0.8 | 3.5 × 1.5 | 3.5 |
| Hull B | 46.8 × 16.7 | 71 × 16.7 | **46.7** |
| Clipper | 25.1 × 49.5 | 26.5 × 18 | **9.1** |

Ten come out at the length printed under them, but the two that do not are
badly wrong, and seven of the twelve disagree with the box by 14% or more on
one side or the other. The Clipper's trace has its wings out (49.5 m) where
the box is 18 m wide, the wings folded as the files give it, so fitted it
would be drawn 9.1 m long under a label saying 26.5. The Hull B's trace is
46.8 m long against 71, so it would be drawn a third short. The page cannot tell which case it has until the
picture has loaded, so the scale drawing keeps to the game's icons and says
so in its legend; the hulls without one are listed under it, as before, with
a line saying why Fleet's outline is not used. For comparison, the game's own
icons of that fleet already miss their box by up to a fifth: the ARGO
MPUV 1T's is drawn 19% short, the Corsair's 17%; and the C.O. Nomad's box is
wider (27 m) than long (19 m) while its icon and its trace are both half
again as long as they are wide.

## What is tested

- `Quantumwake.Tests/ModelReadingTests` - the server side: catalogue, packing,
  materials.
- `Quantumwake.Tests/HullSilhouetteTests` - the traced outline: which way
  round it comes out, parts on their ports, pinholes against real openings.
- `Quantumwake.WebTests/ModelViewTests` - the dashboard's side: the makers
  page, search, the hand-off of a Garage build's changed ports and an Armoury
  fit's attachments.
- `Quantumwake.WebTests/ViewerModuleTests` - the module itself, loaded headless
  with three.js stubbed to its constants: the `QWM1` unpacking against the
  layout above, DDS headers (legacy and DX10, sRGB, signed BC5, a truncated
  chain, a format the GPU refuses), and the interior rule on each studio's
  names.

What no test covers is the picture: WebGL is not in the harness. That is still
a screenshot, taken the way CLAUDE.md describes.
