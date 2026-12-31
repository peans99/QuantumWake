/* Runs the Stream Deck plugin's real plugin.js without a Stream Deck: the SDK
   is a stub that keeps the three actions, and the app is a server here that
   writes down what it is asked and answers as told. StreamDeckPluginRunTests
   starts it; by hand: node plugin-run.mjs <com.nlebel.starcitizen.sdPlugin> <empty folder> */
import { cpSync, mkdirSync, writeFileSync } from "node:fs";
import { createServer } from "node:http";
import { join, resolve } from "node:path";
import { pathToFileURL } from "node:url";
import assert from "node:assert/strict";

const [source, into] = process.argv.slice(2).map((p) => resolve(p));
for (const part of ["bin", "data", "package.json"]) cpSync(join(source, part), join(into, part), { recursive: true });
const sdk = join(into, "node_modules", "@elgato", "streamdeck");
mkdirSync(sdk, { recursive: true });
writeFileSync(join(sdk, "package.json"), '{"name":"@elgato/streamdeck","type":"module","main":"index.js"}');
writeFileSync(join(sdk, "index.js"), `
const quiet = { debug() {}, info() {}, warn(m) { globalThis.WARNED = m; }, error(m) { globalThis.FAILED = m; } };
export class SingletonAction {}
export default { logger: { createScope: () => quiet }, connect: async () => {},
  settings: { onDidReceiveGlobalSettings() {}, getGlobalSettings: async () => ({}) },
  actions: { registerAction(a) { (globalThis.ACTIONS ??= {})[a.manifestId.split(".").pop()] = a; } } };`);

const asked = [];
let answer = () => ({ route: "app", ok: true, held: true });
const app = createServer((req, res) => {
  let text = "";
  req.on("data", (c) => { text += c; });
  req.on("end", () => {
    const body = JSON.parse(text);
    asked.push({ at: performance.now(), ...body });
    const said = answer(body);
    if (said === null) return; // never answered
    res.end(JSON.stringify(said));
  });
});
await new Promise((done) => app.listen(0, "127.0.0.1", done));
const pressUrl = `http://127.0.0.1:${app.address().port}/api/streamdeck/press`;

await import(pathToFileURL(join(into, "bin", "plugin.js")).href);
const { command, live, situation } = globalThis.ACTIONS;
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
let keys = 0;
/** A key on the deck: what it was last drawn as, and events for it. */
async function key(settings, kind = command) {
  const drawn = [], id = "key" + ++keys;
  const action = { id, setImage: async (url) => { drawn.push(decodeURIComponent(url)); }, setSettings: async (s) => { settings = s; } };
  const ev = () => ({ action, payload: { settings } });
  await kind.onWillAppear(ev());
  return { drawn, down: () => kind.onKeyDown(ev()), up: () => kind.onKeyUp(ev()), gone: () => kind.onWillDisappear(ev()),
    shows: (text) => drawn.some((d) => d.includes(text)) };
}
const boost = { command: "flight_ready", action: "vehicle_driver/v_boost", keyOverride: "lshift", holdMs: 0, tap: false, label: "Boost", pressUrl };
const phases = () => asked.map((a) => a.phase || "down");
const ran = [];
async function check(name, run) { asked.length = 0; answer = () => ({ route: "app", ok: true, held: true }); await run(); ran.push(name); }

await check("a key is down while the finger is, and spoken for", async () => {
  const k = await key(boost);
  await k.down(); await sleep(900); await k.up();
  assert.deepEqual(phases(), ["down", "held", "held", "up"]);
  assert.equal(asked[0].action, boost.action);
  assert.equal(asked[0].key, "lshift");
  assert.equal(new Set(asked.map((a) => a.press)).size, 1);
  await sleep(500);
  assert.equal(asked.length, 4, "nothing is said once the finger has lifted");
});

await check("a finger lifted before the app answered is still told to it, after", async () => {
  const k = await key(boost);
  const down = k.down(), up = k.up();
  await Promise.all([down, up]);
  assert.deepEqual(phases(), ["down", "up"]);
});

await check("a page that changes under the finger lets go at once", async () => {
  const k = await key(boost);
  await k.down(); await k.gone();
  assert.deepEqual(phases(), ["down", "gone"]);
});

await check("a press the game ran is not held", async () => {
  answer = () => ({ route: "game", ok: true, why: "done" });
  const k = await key(boost);
  await k.down(); await sleep(500); await k.up();
  assert.deepEqual(phases(), ["down"]);
  assert.ok(k.shows("GAME"));
});

await check("every no is written on the key", async () => {
  for (const [said, text] of [
    [{ route: "game", ok: false, word: "not here" }, "NOT HERE"],
    [{ route: "app", ok: false, word: "game not in front" }, "GAME NOT IN FRONT"],
    [{ route: "app", ok: false, word: "no key" }, "NO KEY"],
    [{ route: "app", ok: false, word: "app can't press" }, "APP CAN"],
    [{ route: "key", why: "an app before 1.4.79" }, "UPDATE APP"],
  ]) {
    answer = () => said;
    const k = await key(boost);
    await k.down(); await k.up();
    assert.ok(k.shows(text), `${JSON.stringify(said)} should show ${text}`);
  }
  assert.ok(phases().every((p) => p === "down"));
});

await check("a key placed by hand sends its own key to the app the others use", async () => {
  await key(boost);
  const k = await key({});
  await k.down(); await k.up();
  assert.equal(asked[0].action, "spaceship_general/v_flightready");
  assert.equal(asked[0].key, "ralt+r");
  assert.equal(asked[0].press, asked[1].press);

  // A key typed into it, or a profile from before keys carried their action:
  // every key of those is Flight Ready by name and something else by key.
  asked.length = 0;
  const old = await key({ command: "flight_ready", keyOverride: "n" });
  await old.down(); await old.up();
  assert.equal(asked[0].action, undefined);
  assert.equal(asked[0].key, "n");
});

await check("a blank key on a built one is not the placeholder's", async () => {
  const k = await key({ ...boost, keyOverride: "" });
  await k.down(); await k.up();
  assert.equal(asked[0].key, undefined);
});

await check("a live key with no action presses nothing, and one with an action presses it", async () => {
  const plain = await key({ live: "speed" }, live);
  await plain.down(); await plain.up();
  assert.equal(asked.length, 0);
  const pressed = await key({ live: "shields", action: "spaceship_power/v_power_toggle_shields", pressUrl }, live);
  await pressed.down(); await pressed.up();
  assert.deepEqual(phases(), ["down", "up"]);
});

await check("a Follow Me key presses the command it shows", async () => {
  const k = await key({ fallback: "flight", tags: {}, situations: { flight: boost } }, situation);
  await k.down(); await k.up();
  assert.equal(asked[0].action, boost.action);
});

await check("an app that never answers is told the finger has gone", async () => {
  answer = (body) => (body.phase ? { held: false } : null);
  const k = await key(boost);
  await k.down(); await k.up(); await sleep(100);
  assert.deepEqual(phases(), ["down", "gone"]);
  assert.ok(k.shows("NO ANSWER"));
});

await new Promise((done) => { app.close(done); app.closeAllConnections(); });
await check("with the app closed the key says so, quickly, every time", async () => {
  for (let i = 0; i < 2; i++) {
    const k = await key(boost), began = performance.now();
    await k.down();
    assert.ok(performance.now() - began < 1500);
    assert.ok(k.shows("APP CLOSED"));
  }
});
assert.equal(globalThis.FAILED, undefined);
console.log(ran.map((r) => "ok " + r).join("\n"));
process.exit(0);
