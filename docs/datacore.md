# Game2.dcb — what is actually in there

Explored 2026-08-28 against build 12519617 (4.10.191.2241), and since built on:
the reader described here is `Quantumwake.Core/GameData/DataCore.cs`, and it is
what lets the app name your cargo, list 26,028 items, read 1,606 crafting
recipes and describe every deposit table without downloading any of it.

It began as a survey in a separate tool. That tool has since moved in, so this
is kept as the record of how the format was worked out - the wrong turns
included, because they are the expensive part.

## Getting it out

It is one entry in `Data.p4k`, and the existing reader handles it unchanged:

| | |
|---|---|
| entry | `Data\Game2.dcb` |
| method | 100 — ZStd, same as everything else |
| compressed | 29,718,272 (28.3 MB) |
| uncompressed | **331,435,556 (316.1 MB)** |

The ZIP64 sentinel reads 4,096 MB, which is what made this look prohibitive at
first glance. It is not: 316 MB extracts in seconds and fits in memory.

## What it contains

Roughly 505,000 printable strings. The readable skeleton is a set of record
paths, `libs/foundry/records/<area>/...`, and the areas say what is modelled:

| area | records | why it matters |
|---|---|---|
| entities | 26,777 | every item, ship and prop |
| ui | 5,835 | |
| **missionbroker** | **2,584** | the missions, keyed by debug name |
| actor | 2,508 | |
| **missiondata** | **2,471** | |
| starmap | 2,073 | |
| **crafting** | **1,892** | what `is_craftable` is derived from |
| scitemmanufacturer | 1,161 | |
| harvestable | 899 | |
| **contracts** | **654** | |
| inventorycontainers | 586 | |
| **reputation** | **530** | standings and scopes |
| **lootgeneration** | **528** | the loot tables themselves |

`ShopLayout`, `ShopCatalog` and `shopinventory` appear as type names, so shops
are modelled — but whether the per-terminal stock lists are in here or served
from CIG's backend is unresolved, and it is the single most valuable open
question. If they are here, purchasability stops being a floor over UEX and
becomes a fact.

## The mission join, which is why this was opened

The API gives `reputation_amount` and `has_blueprints` for 1,786 missions but
nothing to tie them to the game's text. Matching on title gets **1 of 300**;
matching on `debug_name` gets **0 exact, 13 partial**, and those land on
description text rather than titles.

The blob has the missing side. `PU_Delivery_Local_DrugProduction_Stanton4_KlimIntro`
is present, as `MissionBrokerEntry.<debug_name>`. Its *title* is not — because
titles are localisation references, so the record points at a key and
`global.ini` holds the English. That is the chain a reputation tag needs:

```
MissionBrokerEntry.<debug_name>  ->  title reference  ->  global.ini key  ->  the text
                                 ->  reputation amount
```

This is how StarStrings can tag contracts with `[150 Rep]` and we cannot: they
work from extracted game data, we were working from an API that had the numbers
but not the join.

## What it would take

String-searching gets the skeleton. Reading a *value* — a reputation amount, a
shop's stock list — needs the whole format: header counts, struct definitions,
property definitions, enum tables, the typed value arrays, and the record
instances that index into them. The format is documented by community work
(scdatatools, DataForge); it is a known job, not a research project, but it is
a few hundred lines before anything useful comes out, and it moves with game
versions.

## The decision, 2026-08-28

Game files plus UEX, and nothing else.

Shop stock settles it. It is **not** in the game files: `SCShop_*` - the shop
names `Game.log` records - appear zero times, and `ShopLayout`, `ShopCatalog`
and `ShopInventory` exist only as type and UI names with no records behind
them. The shop hits are NPC shopkeeper actors. Stock is server-side, like
prices, which is why UEX exists at all.

So "is it sold" is permanently an outside fact, and everything else comes from
the installed game:

| | from the wiki API | from game files + UEX |
|---|---|---|
| requests per sync | 123, to a volunteer project | **1**, to `items_prices_all` |
| structural data | a derived copy | the installed patch |
| staleness | until the next release | none |
| wiki disappears | dead | unaffected |

The heavy dependency is the one that goes: 12,296 full item records, 37 fields
each, from a project with no bulk endpoint that refuses a default user-agent.
What remains is a single call to the one service built to answer it, which
Quantum Wake already makes.

Without any network it still works, on loot, craft, size, class and grade. Only
the `*` needs UEX, and a player's own receipts can stand in for it.

Extraction is a release-time job: `gloss extract` reads the local install, the
result is published as `facts.json`, and users who would rather not extract get
the published file.

## Reading it: where the strings are

Finding the text does not require trusting a guessed header layout, which is
just as well - assuming the text follows the header directly finds nothing,
because the definition arrays sit in between.

Scanning for contiguous runs of printable-or-null bytes finds exactly two
regions over 100 KB, and both contain known item classes and record paths:

| offset | bytes |
|---|---|
| `0x002C59A6A` | 14,950,072 |
| `0x0023613CA` | 9,406,110 |

Header words 28 and 29 hold 17,165,925 and 7,190,252 - the declared lengths of
two text sections, near enough to the scanned regions to be the cross-check a
real reader should use rather than scanning.

Validate against something known rather than against the format: this install
has looted `gmni_lmg_ballistic_01`, so a parser that cannot find that string has
not found the text section. The 109 looted classes and 147 bought ones are the
test set for everything built on top.

### Solved: the header, and why guessing failed

Guessing the layout gets nowhere and fails in a way that looks like success —
offsets land *inside* strings and produce plausible fragments. Requiring a name
to start at a string boundary took a search that scored 40/40 down to zero
matches, which is how the guesses were caught.

The format is published. unp4k's `unforge` carries it, and the header decodes
this file exactly:

| | |
|---|---|
| file version | **8** — so record definitions are 36 bytes, not 32 |
| struct / property / enum / record | 6,694 / 23,788 / 774 / 116,921 |
| text | 17,165,925 bytes at `0x23613CD` |
| blob | 7,190,252 bytes at `0x33C0232` |

Sections start at `0x78` and run struct, property, enum, mapping, record, then
the typed value arrays, then text, then blob. **Two traps, both silent:**

1. **There are two string tables.** Names come from the *blob*; file paths come
   from the *text*. Reading a name out of the text table lands mid-string.
2. **The header declares value counts in a different order from the one the
   sections are stored in.** Booleans are declared sixth and stored ninth. Get
   that wrong and every offset after it shifts.

### Verified

`DataCore.cs` reads it, and the check that matters is against this install
rather than against the format:

| | |
|---|---|
| records read | **116,921** |
| **looted classes resolved** | **109 of 109** |
| struct names | real type names — `ActivityBehaviorRequestCondition` |
| commodity records | 135, as `EntityClassDefinition` under `entities/commodities/` |

Record areas: 27,127 entities, 24,024 dialoguecontextbank, 18,878 tagdatabase,
2,584 missionbroker, 2,471 missiondata.

### Solved: the resource GUID, and the byte order that hid it

**All 203 commodity GUIDs the community dataset provides resolve in the blob.**
The logged `resourceGUID` is a record hash after all.

This was nearly recorded as a dead end, and the reason is worth keeping. Read as
a plain .NET GUID, Aluminum's record gives
`bbef43d2-080a-48c7-4043-ed2183691a90` — while the logs and the dataset say
`48c7080a-bbef-43d2-901a-698321ed4340`. Same nibbles, regrouped. That is
convincing enough to look like a different id space, and searching the whole
316 MB file for the little-endian and big-endian forms returns zero, which
appears to confirm it.

It is stored as the **big-endian GUID with each 8-byte half reversed** — neither
layout anybody tries. The tell was not the byte search but the clustering: every
parsed hash carried `4000` or `4100` in the same position, and real GUIDs do not
cluster.

| | |
|---|---|
| dataset commodities | 203 |
| resolved in the blob | **203 (100%)** |
| names matching exactly | 123 |

The other 80 differ only in presentation — `Ore_Agricium` against the dataset's
`Agricium (Ore)` — which is formatting the dataset applies. `global.ini` already
carries the display names under `items_commodities_*`.

**Quantum Wake's 110 MB dependency is breakable.**

### Where commodity names actually live

Joining GUID to class name and looking the class up in `global.ini` gets **116
of 203** — every commodity with an `items_commodities_<class>` key. The other 87
have no key under any family matching their class name, and trying `item_Name`
as well adds nothing.

They are `ResourceType` records, and the name is a property:

```
ResourceType:
   type=0x000D  displayName      <- 0x000D is varLocale, a localisation reference
   type=0x000D  description
   type=0x0110  densityType
   type=0x000A  defaultThumbnailPath
```

`ResourceType.Aluminum` is the record whose hash matched the logged GUID, so the
full chain is:

```
resourceGUID  ->  ResourceType record  ->  displayName (locale)  ->  global.ini  ->  the text
```

Struct properties read correctly - the parent chain has to be walked root-first,
because inherited fields are laid out before a struct's own and reading them in
declaration order misaligns everything after the first.

### Instance values, and the check that proves the whole chain

Instances are laid out one struct at a time in data-mapping order, each block
being count x that struct's own instance size, which the struct definition
carries. There is one mapping per struct, which is why the header declares the
same number of both.

That gives the reader its best self-check, and it passes exactly:

```
data offset    61,454,622
data total    269,980,934
sum           331,435,556   = the file length, to the byte
```

Every section size, value-array width and struct size has to be right for that
to land. One wrong number anywhere upstream moves the total by exactly that
amount, so this single assertion validates the entire chain.

Reading a field means walking the struct's properties in layout order and adding
each one's width — four bytes for a string, locale or enum, since those are
offsets rather than text; eight for any array, whatever it holds; twenty for a
reference. An inline class ends the walk rather than being skipped by a guessed
width, because a wrong width there reads a neighbouring field and returns
something that looks like an answer.

### Arrays, pointers, and the check that grades the whole width table

An array property stores a count and a first index, not the items; the items sit
in the value array for its type. A strong pointer is eight bytes — a struct index
and which instance of it — so following one reaches another record's fields.

The obstacle was inline classes. A property of type `0x0010` is a struct laid out
in place, and its width is that struct's size, carried in the property's own
`index` field: `defaultEditorColor` points at `RGB`, which is 12 bytes. Without
that the field walk has to stop at the first inline class, which is two fields
before `Components` on every entity in the game.

With it, a struct's fields can be summed and compared to the size it declares:

```
EntityClassDefinition declares 66
4 + 4 + 1 + 1 + 12 + 20 + 8 + 8 + 8  =  66
```

Run across the file, **5,862 structs add up and none does not**. That grades
every width at once — a single wrong one would fail on every struct using that
type — and it is worth keeping as a permanent assertion rather than a one-off.

The Gladius then yields 65 components, `VehicleComponentParams` and
`SCItemPurchasableParams` among them, which is where ship specifications live.

### Item facts, checked against the API they replace

`SItemDefinition` carries `Type`, `SubType`, `Size`, `Grade` and `Manufacturer`
— the whole of what the wiki API serves per item. It is an inline class on
`SAttachableComponentParams`, which is one of an entity's Components, so getting
there needs the pointer array and the inline-class width together.

Read for every item and compared with the API's own answers:

| | |
|---|---|
| items read from the blob | **12,296** |
| size agrees | 12,257 (100%) |
| type agrees | **12,296 (100%)** |

`AbsoluteZero` reads `size=2 grade=2 type=Cooler` where the API says
`size=2 grade=B type=Cooler` — grade is the same value as an ordinal and needs
mapping to a letter, nothing more.

Enums store a four-byte offset into the text table rather than an index, so an
enum field yields the option's own name without a lookup table.

That is the last of it. Everything `facts.json` currently costs 123 requests to
fetch is in the install.

### Commodity names, end to end

```
resourceGUID -> record -> displayName -> global.ini -> the text

ResourceType.Aluminum -> @items_commodities_aluminum -> "Aluminum"
```

| | |
|---|---|
| dataset commodities | 203 |
| with a `displayName` in the blob | **203 (100%)** |
| resolving to English text | 178 (88%) |
| **disagreeing with the dataset** | **0** |

The 25 that do not resolve have a `displayName` key absent from the English
table — `@items_commodities_iron` among them, well-formed and simply not filled
in. None resolves to a *wrong* name. Two are not commodities at all: the dataset
carries `Life Support` pointing at a UI tab key and `Power:` at a scan readout,
which is noise in the dump rather than in the game.

Falling back to the record's own class name, spaced at word boundaries, closes
it completely:

| | |
|---|---|
| named | **203 of 203 (100%)** |
| identical to the dataset | 185 (91%) |
| worded differently | 18 — `Ore Agricium` against `Agricium (Ore)` |
| wrong | **0** |

On the commodities this install has actually traded, 12 of 13 come straight from
the English table and the 13th — Iron — from the fallback.

This is also why joining on class name only reached 116: a commodity's name key
need not mention its class at all. "Ace Interceptor Helmet" is
`ResourceType.AceInterceptorHelmet` pointing at
`@item_Name_basl_combat_light_helmet_02_01_01`. Reading *which* struct a record is and where its
fields live is done; reading the fields themselves needs the typed value arrays
and the data-mapping table.

### Ships: reachable in part, and the rest is derived not stored

`VehicleComponentParams` carries `crewSize`, `vehicleName` and
`vehicleDescription`, so a ship's identity and crew come straight out. What is
*not* there is the rest of what a fleet view wants: cargo capacity, SCM and max
speed, shield HP.

Those are not fields anybody forgot to look for — they are **computed**. Cargo
capacity is the sum of a ship's cargo grids, shield HP the sum of its fitted
shield generators, and speeds come from its thrusters and IFCS. The community
dump has them because scunpacked walks the loadout and adds them up.

So ship specifications are a different order of work from naming: not a lookup
but a reimplementation of somebody else's derivations, each of which can be
subtly wrong in ways no single assertion catches. That is why the app still
carries the dump for the Fleet page, and why the Settings copy says
specifications are "not in the game files in a form this app can read yet"
rather than claiming they are absent.

What a first attempt found, so a second does not repeat it. On the Gladius
template:

- `SHealthComponentParams.Health` reads **1**, not a hull HP. It is normalised;
  `VehicleComponentParams` carries a separate
  `vehicleHullDamageNormalizationValue`.
- `SEntityComponentDefaultLoadoutParams.loadout` resolves to
  `SItemPortLoadoutXMLParams`, whose `loadoutPath` is **empty**.
- `SItemPortContainerComponentParams.Ports` has a **count of 0**.

So the template carries no fitted parts at all, and cargo, shields and speeds
cannot be summed from it. There are many Gladius entity records — AI, pirate,
unmanned, Valiant variants — and 466 records with "loadout" in their path, so
the fitting is described somewhere; finding which record binds a ship to its
loadout is the next thread, not another field on the ship.

One structural note for whoever pulls it: `Ports` is an array of *inline
classes* (`0x0010` with a conversion type), not of pointers. Those are a third
array shape beyond the pointer arrays and plain fields already handled.

`ClassArrayAt` now reads them. A class array stores only a count and a first
index, and its entries are consecutive instances of the property's own struct.
The Starlancer MAX has 12 of them from index 34,103, reading as
`hardpoint_controller_fuel` and `hardpoint_air_traffic_controller` rather than
as noise — which is how the shape was confirmed rather than assumed. They are
utility hardpoints, though, not the weapons and thrusters a loadout means.

### Cargo: found, and found to be incomplete

Cargo capacity is not a field on a ship. It is geometry, and the geometry *is*
in the blob:

```
EntityClassDefinition.MISC_Freelancer_CargoGrid_Rear
  -> SCItemInventoryContainerComponentParams.containerParams   (a reference)
  -> InventoryContainer.MISC_Freelancer_CargoGrid_Rear
  -> interiorDimensions = 2.5 x 11.25 x 3.75 m
```

Those metres are 1.25 m cargo units — 2 x 9 x 3 — so that grid is 54 SCU. Grid
records carry the ship's own prefix, so summing every `<ship>_CargoGrid_*` needs
no geometry files. Three checks land exactly:

| Ship | Summed | Published |
| --- | --- | --- |
| Drake Corsair | 72 SCU | 72 |
| Aegis Hammerhead | 40 SCU | 40 |
| Freelancer DUR | 30 SCU | 30 |

And two do not. The Spirit C1 reads 32 against a published 64, and the base
Freelancer 60 against 66. Both are short by a whole grid, not by a rounding
error: the C1 by its one grid again, the Freelancer by its 6 SCU mid grid again.
**A grid record is a type, and a ship may place it more than once.** The blob
describes each grid exactly and never says how many of each a hull carries;
that count is in the object container files, which are not in `Game2.dcb`.

### And why the missing half is not coming

The count of each grid a hull carries is in the ship's own definition file, and
the DataCore names it exactly: `VehicleComponentParams.vehicleDefinition` reads
`Scripts/Entities/Vehicles/Implementations/Xml/misc_starlancer.xml`. All 171 of
those files are in `Data.p4k`.

None of them can be read. They are stored the same way as everything else -
method 100, ZStd - but their payloads do not begin with a ZStd frame:

| Entry | Method | Payload begins |
| --- | --- | --- |
| `AEGS_Gladius.xml` | 100 | `77 16 D7 91` |
| `DRAK_Corsair.xml` | 100 | `E7 07 93 B9` |
| `Game2.dcb` | 100 | `28 B5 2F FD` |
| `global.ini` | 100 | `28 B5 2F FD` |

The two files this project already reads start with the frame magic and the
vehicle definitions do not, which is what encryption looks like from the
outside. So this is not a parser that needs finishing: ship speeds, shield
totals and grid placement are deliberately closed, and no amount of work on the
DataCore reaches them. Written here so the next person does not spend the day
on `vehicleDefinition` the way this one nearly did.

What the blob does give for a ship, in readable form: its name, description,
crew size, career and role, its manufacturer, and every cargo grid it defines.

So cargo is two thirds solved and honestly stuck. Reporting the sum as a
capacity would be right for the Corsair and wrong by half for the C1, with
nothing in the data to tell them apart — which is the sort of number this
project does not ship. Records ending `_Template` read 35 x 35 x 35 and are
placeholders; they must be excluded or every ship comes out at 21,952 SCU.

**Resolved on 2026-09-16 from the other side.** The community dump's
`ships.json` carries a `CargoGrids` block with one entry per grid the hull
places, and its sum equals the dump's own capacity on all 149 hulls that
have one - the count the blob withholds. `docs/cargo-fit.md` is what was
built on it.

**Corrected on 2026-10-31: the blob did not withhold it.** The count is in
each hull's own `SEntityComponentDefaultLoadoutParams`, which names a port
per grid - the Freelancer places `MISC_Freelancer_CargoGrid_Mid` on
`hardpoint_cargogrid_mid_left` and `_mid_right`, the C1 its one grid on a
left and a right port - and a lift or rack keeps its grid in its own
loadout (the 400i's `ORIG_400i_Lift_Cargo` places `ORIG_400i_CargoGrid`).
Read that way (`GameCargoGrids`), **145 of the 149** hulls the dump credits
with cargo sum to its figure exactly. The encrypted vehicle definitions,
once opened, turned out not to place grids at all - they declare ports
(the 890 Jump's six `hardpoint_cargogrid_hangar_*` of type `CargoGrid`),
not what sits in them. The four the install does not answer - the
Hammerhead, the Nomad, the 135c and the rest of the 890 Jump's hold - have
no grid in any loadout or vehicle file; the dump stays their source.

**Not every grid a loadout places is hold space (1.2.131).** On the 5.0
PTU a crafting bench keeps its materials in a grid of its own, placed by
the ship's loadout the same way: the Carrack carries a 1 SCU one, and from
5.0.203.55743 the Clipper and the Ironclad Assault a 2 SCU one, so they
read 457, 14 and 1,442 SCU against 456, 12 and 1,440. All 185 hold grids
on that build are under `entities/scitem/`, and the two bench grids are the
only ones under `entities/basebuilding/`, so the folder is what decides.
The MPUV's 2 → 4 SCU on the same build is real: its grid grew to 2 x 2 x 1
cells and now hangs outside the hull.

## What came of it

All of the following now comes out of this file instead of a 110 MB download,
and each was checked against that download rather than assumed:

| | From the install | Agreement with the download |
|---|---|---|
| Commodity names | 342 | 203 of 203 named, 185 word for word |
| Item ids for pricing | 115,124 | 10,843 of 10,843 |
| Item catalogue | 26,028 | 10,843 of 10,843 exact on type, sub-type, size, grade |
| Crafting recipes | 1,606 | 1,575 of 1,577 craft times; found 3 the download had wrong |
| Place descriptions | 1,344 | 1,251 of the 1,294 shared, word for word |
| Deposit tables | 1,321 rows | fewer than its 2,642, so the download still leads there |

What it costs is a reader that has to be re-checked every patch, against a
format CIG do not document. The download is somebody else carrying that burden,
which is worth something, and it is still there for the two things this file
cannot answer: live prices, and the ship specifications the game encrypts.

## Vehicles: size and silhouette (2026-09-11)

Two more things the blob holds, both read since 0.11.2 by
`GameData/GameVehicles.cs` and drawn on the Hangar page:

- **`maxBoundingBoxSize`** on every vehicle entity's `VehicleComponentParams`,
  in metres. The Fortune reads x 16.5, y 26.5, z 8 - beam, length, height as the
  wiki publishes them - and the pattern holds for every ship checked (Corsair
  30 × 53, Starlancer MAX 60 × 90, Freelancer MAX 34 × 38, Aurora 27.4 × 27.7):
  **y is length**. 1,094 vehicle entities carry a box; debris and templates
  among them, which is why the page draws only what the logs say was flown.
- **`displayIcon`** on the entity's `EntityUIDisplayParams`, a `.tif` path the
  archive holds as `.dds`: `Data\UI\Textures\EA\VehicleIcons\VehicleIcon_<model>.dds`,
  98 files, 79 referenced, one per base model (every Cutlass shares
  `VehicleIcon_DRAK_Cutlass`). 1024-square BC3 (DXT5), white silhouette on
  transparent, top-down, nose to the right, and - measured - normalised to fill
  the square regardless of the ship's size, so an icon says nothing about scale
  on its own. `GameData/VehicleIcons.cs` decodes BC3 (sixty lines, no library),
  crops to the opaque bounds and writes a PNG; the server caches the PNG under
  `vehicle-icons\` beside the other caches. 931 of the 1,094 entities name an
  icon; the Clipper, Paladin and the ATLS do not.

  **A borrowed icon is dropped** (1.4.22). A hull whose own icon is not drawn
  yet points at another hull's. On 5.0 (LIVE `Data.p4k` of 2026-12-19, 1,113
  vehicle entities, 933 naming an icon, 79 distinct icons) the RSI
  Constellation Mk V Centaurus names `VehicleIcon_DRAK_Cutlass`, and the Now
  page drew a Cutlass Black for a pilot flying the Mk V. `GameVehicles.IconNamesThisHull`
  keeps an icon only when its maker code is the class's (or it has none) and
  its model word is one of the hull's own: a word of the class or the name,
  the start of one (`ORIG_890J` for the 890 Jump), the same word with doubled
  letters dropped (`VehicleIcon_bucaneer`), or the same Origin series
  (`ORIG_300i` for the 315p). It drops 77 records (71 spaceships, 6 ground
  vehicles), 36 names, borrowing 12 icons; each then draws the outline, which
  claims nothing:

  | Icon named | Hulls that borrow it |
  |---|---|
  | `AEGS_Gladius` | Vanduul Mauler Destroyer |
  | `ANVL_Ballista` | HM6 Auxilia, Centurion, Spartan |
  | `ANVL_Carrack` | Liberator |
  | `CNOU_HoverQuad` | Mirai Pulse, Pulse LX, Pulse Wikelo |
  | `DRAK_Caterpillar` | Ironclad (4 records) |
  | `DRAK_Corsair` | RSI Apollo Medivac, Triage, Triage Wikelo; RSI Hermes |
  | `DRAK_Cutlass` | RSI Aurora Mk II, Constellation Mk V Centaurus, Skylark |
  | `DRAK_Cutter` | Drake Command Module |
  | `KRIG_Merlin` | L-21 Wolf (3), L-22 Alpha Wolf (2), P-72 Archimedes (2) |
  | `Nova` | Tumbril Storm, Storm AA |
  | `ORIG_M50` | Drake Marauder, Origin M60, M80, M80 Wikelo |
  | `RSI_Mantis` | RSI Meteor (3) |

  The rule is by name, so it will drop a hull's own icon if the game ever
  names one with no word of the hull in it; none of the 856 icons it kept
  were checked by eye, only by that rule.

  **The outline is then traced from the hull's own model** (1.4.37). The
  generic fighter was honest but looked nothing like a Constellation, and
  every one of those hulls has a model the game draws it with, which cannot
  be another hull's shape. `/api/fleet/outline/<class>` answers with the
  hull's own icon, else that trace (`HullSilhouette`, header
  `X-Outline-From: model`), else 404 and the drawn outline. The trace is the
  3D view's assembly - the packed hull mesh and the stock loadout's visible
  parts hung on their ports - flattened from above, filled at three samples
  a pixel each way, pinholes under a four-hundredth of the picture closed,
  nose to the right and cropped, as an icon is. It is made on the first
  request for that hull and kept beside the packed meshes under the
  archive's stamp: 0.4 to 2.6 s the first time on this machine, then a file.
  All 25 classes of the table above asked for, the Mk V among them, came
  back traced. Checked by eye against the 3D view's own top-down planform
  for ten of them (the Mk V, L-21 Wolf, Ironclad, Apollo Medivac,
  Liberator, M80, Aurora Mk II, Vanduul Mauler, Hermes, Marauder): the same
  shape, the same way round. Against the game's own icon for eight hulls
  that have one, scaled to the same box, the trace covers the same pixels
  for 66 to 93% of their union: the Carrack 93%, Freelancer, Gladius 87%,
  Avenger Titan, Cutlass Black, Andromeda 83 to 85%, Hornet F7C Mk II 72%
  (the icon is longer for its span), Corsair 66% (the icon draws one of
  its weapon arms swung out aft). Ground vehicles still draw the rover on
  the Now page and the instruments: their icons are side views, and those
  pages never ask. A Fleet card does ask (1.4.48), so a ground vehicle with
  no icon would show its trace from above there beside the others' side
  views; the three in the fleet it was tried on all have icons. Where else
  the outline is drawn, how many are traced at once, and why the Hangar's
  scale drawing does not use it: docs/viewer3d.md.

### Paints, and the one painted picture of a ship the files hold (2026-09-11)

The game draws ships live, so the archive has no stock-finish render of most
hulls - but every paint item (`EntityClassDefinition.Paint_<model>_<scheme>`,
`Type = Paints`) points at a manufacturer record whose `Logo` is a 256-square
three-quarter render of that hull in that paint, under
`Data\UI\SharedAssets\PaintColorLogos\`: 926 of them with a picture in the
archive, out of 1,087 paint items (the rest are templates whose logo is the
maker's mark). The hull they fit is the item's `RequiredTags`
(`Paint_Corsair`); the ship's side of that tag sits in its vehicle XML, so
`GameData/GamePaints.cs` joins by name instead - `Paint_<model>_` against the
class without its maker, longest prefix first, then each token - and every ship
in this install's fleet found its paints that way (Corsair 10, Cutter 26,
Pisces 12, UTV 5). Which paint a pilot flies is not in the logs, so the Fleet
page offers the list and the pilot picks; the pick lives in the browser like
the roster tick.

The same folder holds 26 renders that no paint item points at, and they are
the default liveries of the hulls that have one: `paint_clipper_default.dds`,
`Paint_RSI_Hermes_Default.dds`, `Paint_Paladin_Default_Icon.dds`,
`Paint_Hornet_F7CR_MK2_Base_Grey_Red_Icon.dds`. Nothing in `Game2.dcb`
references them - the Hermes has a `TintPaletteTree.rsi_hermes_default`, but
that is colours, not a picture - so `GamePaints.Stock` lifts them from the
archive listing by name (`_default` or `_base` under `PaintColorLogos`, not
already some paint's render, and not a split mip chunk such as
`Paint_Meteor_Default_Icon.dds.4`). They sort first for their hull, and a
card with no pick shows that one as the ship's default. In this fleet three
hulls have one - Clipper, Hermes, Paladin; the other sixteen have no picture
of their stock finish anywhere in the files, and for those the first paint
stands in and the card says so.

## Ship part figures in their descriptions (2026-11-05)

The game describes a ship part in a block of `Label: value` lines and then
prose. A cooler's says `Item Type`, `Manufacturer`, `Size`, `Grade` and
`Class` and nothing about how much it cools; a personal weapon's already says
magazine, fire rate and range. So the item labels (Settings → Item labels,
"Add figures to ship part descriptions") add the missing figures to that block
for shields, power plants, coolers, quantum drives, ship guns and missiles,
worded the same way. `GameShipParts` reads them; `--ship-parts` reprints the
count and the check below.

Unlike a ship's totals (above), these are not derived: each sits on the part's
own entity.

| Part | Where | Example |
|---|---|---|
| Shield | `SCItemShieldGeneratorParams`: `MaxShieldHealth`, `MaxShieldRegen`, `DamagedRegenDelay`, `DownedRegenDelay` | 7MA 'Lorica': 10,000, 2,200/s, 4.58 s, 9.17 s |
| Power plant | `ItemResourceComponentParams.states[0]`, the delta generating `Power`, `SPowerSegmentResourceUnit.units` | StarHeart: 16 |
| Cooler | the same, generating `Coolant`, `SStandardResourceUnit.standardResourceUnits` | Bracer: 34 |
| Quantum drive | `SCItemQuantumDriveParams.params`: `driveSpeed`, `spoolUpTime`, `cooldownTime` | Eos: 199,272,700 m/s, 5.1 s, 10.8 s |
| Gun | the personal-weapon reader's fire modes and projectile, off the gun's own `SAmmoContainerComponentParams` | M4A: 273.4 energy, 100 rpm, 1,196 m/s, 2,165 m |
| Missile | `SCItemMissileParams`: `explosionParams.damage`, `GCSParams.linearSpeed`, `targetingParams.lockTime`, `lockRangeMin`/`Max` | Tempest II: 1,700, 1,029 m/s, 0.1 s, 1,800-10,000 m |

**Checked against the community dataset**, which the reader never uses:
every figure agrees on every part both describe - 73 shields on all four
figures, 83 power plants, 81 coolers, 63 quantum drives on all three, 67
missiles on damage and speed, 66 on lock time, and 181 guns on projectile
speed and range. The dataset's missile "range" is speed times lifetime -
30,870 m for a Tempest that locks at 10,000 - so lock range is what is printed.

**Guns are where it is not one number, and those say less.** Most ship guns
fire through a looping sequence whose step has an RPM of its own around a
single shot that has another. Where the two agree - the M4A's 100 and 100 -
there is nothing to decide. Where they do not - the Behring ballistic
repeater steps at 900 around shots rated 500 - the files do not say which the
game obeys, and the dataset took the other side on all 34 such guns. Those
print damage, speed and range but no fire rate and no damage a second.
Charged guns (Tachyon, Mass Driver) print no shot damage, because the shot is
whatever the hold made it; nor do the 11 distortion guns, whose damage is not
on the projectile where every other gun keeps it (under a point here, 25 to
1,040 in the dataset); nor a shell that also explodes (the Nova's 18,500 on
contact is 32,000 there). With those held back, 137 guns print a rate and all
137 agree with the dataset, as do 156 of 158 shot figures - the two are the
Panther's 43.65, rounded to 43.6 and 43.7.

**Which description a part gets** is the key its own entity names
(`AttachDef.Localization.Description`), not its class: a Bengal's cannon
borrows a stock gun's text. Where several parts share one description it is
filled only when they would all print the same - except that the part the key
is named for keeps it, so the Tempest II is not lost to the `_CitCon` event
copy that borrows its text with other figures. On this install 477
descriptions gain figures; 564 parts are read, and the rest are templates,
NPC and low-detail copies, and capital-ship parts sharing a text nobody owns.

Nothing here has been seen in game yet: whether the game renders a longer
header block without clipping it is the thing to look at first.

## Insurance claims (1.3.9, 2026-11-26)

Two places hold claims, and both are read by `GameClaims`.

**Each ship's own wait.** `SEntityInsuranceProperties` sits in a ship's
`StaticEntityClassData`, not its `Components`. Its `shipInsuranceParams` holds
`baseWaitTimeMinutes`, `mandatoryWaitTimeMinutes` and `baseExpeditingFee`, the
fee as an unsigned integer (type `0x0008`, which needed `UInt32At`). Examples:
the Cutlass Black is 9.99 / 3.33 / 6,251 and the Idris-P 199 / 49.75 / 118,580.

The community dataset publishes these three numbers as `StandardClaimTime`,
`ExpeditedClaimTime` and `ExpeditedCost`. Checked against its digest on LIVE
4.10.3, **331 of its 332 ships agree on all three**; the other is not in the
install. The values are the same on the 5.0 PTU (13284307). The ship window now
takes them from the install, so they show without the community feed.

**The global rules.** `ItemRecoveryConfigurationParams.GlobalItemRecovery` has
an `economyParams` block, and 5.0 changed it in two ways the app shows:

- **Repeat claims.** In `escalatingClaimsParams`, LIVE has a chain limit of 1
  and every factor at 1, so nothing escalates. The PTU has a chain of 5, with
  each step multiplying the wait by 2.4, the cost by 1.75 and the delivery
  by 1.5.
- **The seven override groups were re-weighted.** Factors are wait / cost /
  delivery:

  | Group (examples) | LIVE 4.10.3 | 5.0 PTU |
  |---|---|---|
  | Pisces, Mustangs, Aurora Mk II, 100 series, Reliants, Cutlass Black, Arrow, Nomad (27) | 1 / 1 / 1 | 0.8 / 0.8 / 0.8 |
  | Carrack, Idris, Javelin, 890 Jump, Polaris (7) | 1 / 1 / 1 | 0.8 / 1 / 0.8 |
  | Vanduul, Banu, Xi'an and Gatac hulls (9) | 0.7 / 0.7 / 0.7 | 0.7 / 0.7 / 0.7 |
  | MPUV, SRV, Hull A-C, MOLE, Vulture, Prospector, Caterpillar (28-29) | 0.8 / 0.8 / 0.8 | 1 / 1 / 1 |
  | 600i, 890 Jump, Constellation Phoenix, 350r (6) | 0.7 / 0.7 / 0.7 | 1 / 1 / 1 |
  | Vanguard Hoplite, Valkyrie, Asgard, Terrapin, Prowler (9-10) | 0.7 / 0.7 / 0.7 | 1 / 1 / 1 |
  | Starlifters, Perseus, Carrack, Reclaimer, Tiburon (7-8) | 0.6 / 0.6 / 0.6 | 0.6 / 1 / 0.6 |

Three hulls are in two groups on the PTU: the Carrack (0.8 and 0.6), the 890
Jump (0.8 and 1) and the Syulen (0.8 and 0.7). Nothing in the record says which
one wins, so the ship window lists both. Two group entries are guids the
install no longer defines; they are dropped.

**What is not turned into minutes.** The PTU also moved the price-based fields
into `cooldownParams` and `deliveryParams`:

- `cooldownParams`: `aUECperSecond` 1,000,000, `defaultLoadoutMultiplier` 200.
- `deliveryParams`: `baseTime` 120, `scalingPriceFloor` 12,000,
  `aUECperSecond` 6,500, `defaultLoadoutMultiplier` 5,
  `expeditedTimeMultiplier` 0.05.

These suggest the wait now grows with what the ship is worth. But the formula
would come from field names alone, and nothing can check it:

- Game.log never records how long a claim took. Across LIVE's 320 backups, the
  `[Entitlement][Insurance]` lines are vehicle-list fetches plus failures: 5 ×
  `ProximityValidation`, 2 × `ClaimEntitlementRequestFailed` and 1 ×
  `ItemOnCooldown`.
- One published comparison does not fit either. An article measured a Galaxy
  claim at 78,068 aUEC, but the Galaxy's expedite fee in the files is 25,000,
  and the ship price that `claimCostMultiplier` 0.003 would need is not in the
  install.

So the factors are shown as factors, next to the ship's own wait, with a line
saying they are not combined. A screenshot of the ASOP terminal's claim time
for a known hull would settle it.

The reported subscriber discount (10% Centurion, 15% Imperator) is not in the
files. Searching the record names for subscriber, Centurion and Imperator finds
only entitlement records and ships. It is presumably applied on the server.
