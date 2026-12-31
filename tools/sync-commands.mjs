// Writes the MFD's game actions into web/mfd-core.js from the one catalogue,
// src/Quantumwake.Core/Controls/commands.json. Run it after editing that file:
//
//   node tools/sync-commands.mjs
//
// The page carries the list rather than fetching it, so an MFD on a tablet has
// its soft keys before it has heard from the app. CommandCatalogueTests fails
// when the two differ.
import { readFileSync, writeFileSync } from "node:fs";

const read = (path) => readFileSync(new URL("../" + path, import.meta.url), "utf8");
const commands = JSON.parse(read("src/Quantumwake.Core/Controls/commands.json"));
const quote = (text) => `'${text.replace(/\\/g, "\\\\").replace(/'/g, "\\'")}'`;

const START = "  /* Written by tools/sync-commands.mjs", END = "  /* end of tools/sync-commands.mjs */";
const block = [
  `${START} from commands.json: change them there. */`,
  "  const gameActions = [",
  ...commands.filter((c) => c.mfd).map((c) => `    [${[c.id, c.mfd.label, c.mfd.caption, c.mfd.short, c.mfd.icon].map(quote).join(", ")}],`),
  "  ];",
  "  // Actions the game has moved to another map, for a button saved before it did.",
  "  const movedActions = {",
  ...commands.filter((c) => c.mfd).flatMap((c) => (c.was || []).map((map) => `    ${quote(`game:${map}/${c.id.split("/")[1]}`)}: ${quote("game:" + c.id)},`)),
  "  };",
  END,
].join("\n");

const target = new URL("../web/mfd-core.js", import.meta.url);
const text = readFileSync(target, "utf8"), crlf = text.includes("\r\n"), core = text.replace(/\r\n/g, "\n");
const from = core.indexOf(START), to = core.indexOf(END);
if (from < 0 || to < from) throw new Error("web/mfd-core.js has lost the markers this writes between.");
const next = core.slice(0, from) + block + core.slice(to + END.length);
writeFileSync(target, crlf ? next.replace(/\n/g, "\r\n") : next);
console.log(next === core ? "web/mfd-core.js was up to date" : "web/mfd-core.js written");
