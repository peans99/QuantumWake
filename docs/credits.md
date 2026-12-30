# Credits and third-party resources

Quantumwake is built by **nekron**. Everything below came from someone else,
and this page says exactly what was taken from where.

The rule this page follows: if a line of logic, a regular expression, an image
or a package came from outside this repository, it is named here — even when it
was re-typed rather than copied, because the *knowledge* was still someone
else's work.

---

## Community projects

The Star Citizen log-tooling community worked out the log format years before
this app existed. None of their source files are vendored here — this is C#,
they are Python, Java and Go — but the patterns and the classification logic
below are theirs, re-implemented.

| Project | Author | What this app took |
|---|---|---|
| [StarLogs](https://github.com/Ozy311/StarLogs) | Ozy311 | **The most is owed here.** The archived `<Actor Death>` and `<Vehicle Destruction>` line formats, the kill-classification tree (suicide → damage-type branch → NPC/player matrix), the actor-to-vehicle crew correlation, and the NPC-name marker list — all derived from `event_parser.py` and re-implemented in `Events/CombatEvents.cs` and `Parsing/LogEventParser.cs`. |
| [all-slain](https://github.com/DimmaDont/all-slain) | DimmaDont | The per-patch record of which events CIG removed and when — quantum detail in 4.0.1, death scope in 4.0.2, inter-system jumps in 4.1.0. That timeline is what turned "our logs look empty" into a documented erosion pattern, and it is why every feature here degrades to a labelled empty state. |
| [SCStats](https://github.com/Maple33-hash/SCStats) | Maple33 | The read-only, offline posture adopted wholesale (see [architecture.md](architecture.md)), the idea of correlating shop purchase requests with their responses, and time-in-seat as a ship metric — which is how we found out 4.9 no longer supports it. |
| [SCPlay](https://github.com/ckuma/scplay) | ckuma | Playtime measured as the span between first and last timestamp in a log, and the separation of in-game time from menu time. |
| [AutoTrackR2](https://github.com/BubbaGumpShrump/AutoTrackR2) | BubbaGumpShrump | Studied for its live-tail loop and overlay approach. |
| [SC-Kill-Monitor](https://github.com/greluc/SC-Kill-Monitor) | greluc | Studied as the cautionary case: one regex, no fallback, total failure when the format moved. |
| [citizenmon](https://github.com/danieldeschain/citizenmon) | danieldeschain | Studied for its tailing strategy. |
| [scunpacked-data](https://github.com/StarCitizenWiki/scunpacked-data) | StarCitizenWiki | **The optional commodity names.** A cargo sale logs the commodity as an id nothing in the local install can resolve; this repository publishes the id-to-name table, regenerated after each patch, and it resolved every id this project had ever logged. Fetched only when the user opts in — never vendored, never fetched silently. |
| [ScDataDumper](https://github.com/octfx/ScDataDumper) | octfx | The loader that generates scunpacked-data from the game files. Not run or shipped here, but the names the opt-in feature shows exist because of it. **And the signature model**: the Garage's EM, IR and power-budget figures re-implement `Services/Vehicle/EmissionAggregator.php` - the shield-pool cap, the weapon-pool scaling, the armour multipliers, the per-segment power-plant EM and the cooling-load IR - checked against its own output on 269 ships before a line of the page was written. See [garage.md](garage.md). |
| [StarStrings](https://github.com/MrKraken/StarStrings) | MrKraken | **The optional text mod, entirely their work.** Every string in it was written, tested and maintained by MrKraken; this app only offers to fetch their release and copy it into the game folder, on a click, and to take it back out again. Nothing of theirs is vendored, modified or redistributed here - the download comes from their own GitHub releases, and the mod is theirs to credit and theirs to change. |
| [UEX](https://uexcorp.space) | UEX Corp and its datarunners | **The optional live prices**, crowd-sourced by players and fetched only at the user's request - and the destination of the optional price reports, where a user with UEX credentials can contribute the sale prices their own logs recorded. Since 0.13.16 also **the optional player marketplace**: the newest advertisements on UEX's player-to-player marketplace and the item table behind them (`marketplace_listings`, `items`), fetched only when that feed is switched on, shown as asking prices with the seller's name as UEX publishes it, and linked back to the advertisement on uexcorp.space - which is where any deal is made. Only UEX's id-to-uuid pairing is kept from its item table; what an item is comes from the install. |

The comparison of the seven log tools, and what each one does on a current
install, is in [docs/README.md](README.md).

## Game data and file formats

**`Data.p4k`** — display names for places, items and shops are read from the
game's own localisation table inside `Data.p4k`. The archive is a ZIP64
container whose entries are ZStd-compressed under method `100`; that fact is
community knowledge, first published by the reverse-engineering work behind
[scdatatools](https://github.com/ventorvar/scdatatools) and the `unp4ck`
generation of tools before it. No third-party extractor is used or shipped —
`GameData/P4kArchive.cs` walks the central directory itself and decompresses a
single entry in memory — but the format was not worked out here.

**`Game2.dcb`** — since 0.9.0 the commodity names and the whole parts and gear
catalogue are read from the DataCore blob inside `Data.p4k` rather than
downloaded. The DataForge format — its struct, property and enum tables, its
typed value arrays, and the two separate string tables — is community knowledge,
published in [unp4k](https://github.com/dolkensp/unp4k)'s `unforge` and carried
on by [scdatatools](https://github.com/ventorvar/scdatatools). Reading it from a
guess produced forty confident matches that were all coincidence; the format had
to be read rather than inferred, and it is theirs. As with the archive, no
third-party extractor is used or shipped: `GameData/DataCore.cs` walks the blob
itself.

**Encrypted loadout files** — since 0.20.5 what NPCs wear is read from the
loadout files under `Data\Scripts\Loadouts`, which the archive stores
encrypted: AES-128-CBC with a zero IV over an ordinary ZStd frame. The key is
the one published in [unp4k](https://github.com/dolkensp/unp4k) and used by
[scdatatools](https://github.com/ventorvar/scdatatools); it was not found
here. `P4kArchive.TryReadDecrypting` uses it for those files only, at
Nicolas's decision on 2026-10-31; everything else the archive encrypts is
still reported as unreadable.

**Models, materials and textures** - since 0.21.0 the 3D view reads the
game's `#ivo` model files (`.cga`/`.cgam`, `.cgf`/`.cgfm`, `.skin`/`.skinm`,
`.chr`), their `.mtl` material files and their split `.dds` textures out of
`Data.p4k`. The chunk layout of `#ivo` - the node table, the mesh chunk and its
data streams, the compressed positions and packed normals - follows the
open-source [CryEngine Converter](https://github.com/Markemp/Cryengine-Converter)
by Geoff Gerber (Markemp) and contributors, read as a reference; none of its code
is used or shipped. `GameData/IvoModel.cs` is a reader of its own, checked
against this install's files, and two things were found here that the converter
did not have: the 68-byte skeleton layout FPS weapons use, and the gloss
textures (`.dds.a`) that open without the `DDS ` magic. The ships' vehicle
definition files are among the archive's encrypted entries and are not opened;
a ship is assembled from its model's own hardpoint nodes and the DataCore
loadout instead.

**Star Citizen Wiki** ([starcitizen.tools](https://starcitizen.tools)) is
where the Garage's pictures of parts come from, and the logo of the odd maker
the game files lack one for: once the community dataset is switched on, the
bench asks the wiki's item API ([api.star-citizen.wiki](https://api.star-citizen.wiki),
`/api/v2/items/{uuid}`) for the pictures it holds of a part, by the game's own
id - the uuid is the only thing sent - and, when that record lists none, the
wiki's MediaWiki API for the lead image of the part's or a manufacturer's
page by display name. The thumbnail is kept under `community/part-pictures/`
or `community/maker-marks/`. (Makers' marks themselves come from `Data.p4k`
first, like the ship silhouettes.) The item API gathers its pictures from
three places and says which: the wiki's own uploads, the German
[star-citizen.wiki](https://star-citizen.wiki), and **cstone.space**'s
Universal Item Finder ([finder.cstone.space](https://finder.cstone.space), by
Meepowski), whose 512-square renders are what most coolers and power plants
wear on the bench; the app fetches whichever the wiki names, smallest first,
and never guesses at any site's file store. Those images are the
contributors' captures, shown as their sites serve them under their own terms
(CC BY-SA for the wiki's work; what is pictured is Cloud Imperium's), and
nothing from any of them is committed to this repository.
[starcitizen-api.com](https://starcitizen-api.com) was consulted during
research as a cross-check on body and station names; it is not called at
runtime and no data from it is committed — the shipped names come from
`Data.p4k`.

## Artwork

The manufacturer marks in `web/assets/manufacturers/` and the *Made by the
Community* badge in the page footer are from the **official Star Citizen
Fankit** (<https://robertsspaceindustries.com/fankit>), used under the Fankit
Agreement and the Made by the Community licence. They are Cloud Imperium's
property, not ours, and are included unmodified.

Star Citizen®, Roberts Space Industries® and Cloud Imperium® are registered
trademarks of Cloud Imperium Rights LLC. This is an unofficial fan tool, not
affiliated with or endorsed by Cloud Imperium Games.

## Typeface

Page titles on the pages trying the 0.20.25 identity are set in **Big Shoulders
Display**, copyright 2019 the Big Shoulders Project Authors
(<https://github.com/xotypeco/big_shoulders>). It is licensed under the SIL Open
Font License 1.1, and the licence ships beside the font files in
`web/assets/fonts/OFL-BigShouldersDisplay.txt`. The files are Google Fonts' Latin
and Latin-extended subsets, unmodified and bundled, so the app still makes no
outside request to draw them.

## Packages

| Package | Author | Used for | Licence |
|---|---|---|---|
| [ZstdSharp.Port](https://github.com/oleg-st/ZstdSharp) | Oleg Stepanischev | Managed ZStd decoder — the only way to read `Data.p4k` entries without a native binary | MIT |
| [Microsoft.Data.Sqlite](https://learn.microsoft.com/dotnet/standard/data/sqlite/) | Microsoft | The session cache | MIT |
| [Microsoft.Web.WebView2](https://developer.microsoft.com/microsoft-edge/webview2/) | Microsoft | Hosts the web UI inside the overlay window | Proprietary, redistributable |
| [xUnit.net](https://xunit.net) | xUnit contributors | Test framework | Apache-2.0 |
| [coverlet](https://github.com/coverlet-coverage/coverlet) | Toni Solarin-Sodara and contributors | Coverage collection | MIT |
| [Microsoft.ML.OnnxRuntime](https://onnxruntime.ai) | Microsoft | Runs the text-recognition models where Windows OCR is not available: Linux, and a Windows machine with no English language pack | MIT |
| [SkiaSharp](https://github.com/mono/SkiaSharp) | Mono Project, .NET Foundation | Decoding, cropping and scaling screenshots for that reader; `System.Drawing` has been Windows-only since .NET 6 | MIT |
| [Jint](https://github.com/sebastienros/jint) | Sebastien Ros and contributors | Runs `web/app.js` under test | BSD-2-Clause |
| [three.js](https://threejs.org) r170 | three.js authors | Draws the 3D view and the 3D map: WebGL, orbit controls, image lighting, ambient occlusion. Vendored in `web/vendor/three/` with one local fix, described in the README there | MIT |

### Text-recognition models

| Model | Author | Used for | Licence |
|---|---|---|---|
| [PP-OCRv4 detector, PP-OCRv3 English recogniser](https://github.com/PaddlePaddle/PaddleOCR) | PaddlePaddle authors | Finding and reading the text on a screenshot, on the ONNX reader above | Apache-2.0 |
| [RapidOCR ONNX exports](https://github.com/RapidAI/RapidOCR) | RapidAI | The same models in the format ONNX Runtime loads; fetched from [their model repository](https://huggingface.co/SWHL/RapidOCR) on first use, pinned to a revision and checked against a hash | Apache-2.0 |

The models are not in this repository and not in the download; the app fetches
them (14 MB) when a pilot first asks it to read screenshots on a machine without
Windows OCR. The code around them - the box reading off the detector's map, the
CTC decoding, the grouping into lines, the second look - is this project's own,
written to the same contract as the Windows reader; no community .NET wrapper
is used, so the only third-party code on the reading path is Microsoft's runtime
and a model file.

There are no client-side dependencies at all — the dashboard is hand-written
HTML, CSS and JavaScript with no framework, no bundler and no CDN, which is what
keeps the "no outbound network calls" promise literally true.

## What is original here

For completeness, the parts that are not derived from anything above: the
location-id grammar and resolver, the topology map layout, the session and
location state machines, the inferred-location confidence model, the estimated
time-aboard metric, the purchase/response pairing implementation, the SQLite
cache and fingerprinting scheme, the log simulator, the overlay window, and all
of the UI.
