import streamDeck, { SingletonAction } from "@elgato/streamdeck";
import "../data/commands.js"; // defines globalThis.SC_COMMANDS / SC_GROUPS
import "../data/live.js"; // defines globalThis.SC_LIVE
import { readFileSync } from "node:fs";
import { request as httpRequest } from "node:http";
import "./press.js"; // defines globalThis.QWDeckPress
import { renderKey, renderLive, svgDataUrl, prettyKey, classify } from "./icons.js";

const log = streamDeck.logger.createScope("sc");
const COMMANDS = new Map(globalThis.SC_COMMANDS.map((c) => [c.id, c]));
const GROUPS = globalThis.SC_GROUPS;
const PRESS = globalThis.QWDeckPress;
const PALETTE = JSON.parse(readFileSync(new URL('../data/appearance.json', import.meta.url), 'utf8'));

/** Global settings (shared by all keys), edited from any key's Property Inspector. */
let globals = { layout: "physical" };

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

/** Resolve the effective command for a key's settings. */
function resolve(settings) {
  const cmd = COMMANDS.get(settings.command) ?? COMMANDS.get("flight_ready");
  const key = (settings.keyOverride || "").trim() || cmd.key;
  const holdRaw = settings.holdMs;
  const hold = holdRaw === undefined || holdRaw === "" ? cmd.hold : Math.max(0, Number(holdRaw) || 0);
  const label = (settings.label || "").replace(/\\n/g, "\n") || cmd.label;
  const appearance = classify({ id: cmd.id, group: GROUPS[cmd.group]?.name || cmd.group, label }, PALETTE);
  const color = /^#[0-9a-f]{6}$/i.test(settings.color || "") ? settings.color : appearance.color;
  return { cmd, key, hold, label, color, icon: settings.icon || appearance.icon, tap: settings.tap === undefined ? !!cmd.tap : !!settings.tap };
}

function face(settings, pressed = false, warn = false, lit = undefined, value = undefined, more = {}) {
  const r = resolve(settings);
  return svgDataUrl(renderKey({
    label: r.label, color: r.color, icon: r.icon,
    keyText: settings.hideKey ? "" : prettyKey(r.key), pressed, warn, lit, value, ...more,
  }));
}

/*
 * Live keys (1.3.55): a reading from the game's telemetry, worked out by the
 * app and only drawn here. The graph style keeps the last readings itself.
 */
const HISTORY = 40; // about 18 s at the poll's pace
// The key's name with no reading in hand: offline, nothing tells it otherwise.
const LIVE_TITLES = new Map(globalThis.SC_LIVE.map((i) => [i.id, i.title]));

function liveImage(entry, settings, pressed = false) {
  return svgDataUrl(renderLive({
    face: entry?.face, status: entry?.status || "offline", dead: !!entry?.dead, style: settings.style || "number",
    label: (settings.label || "").trim() || undefined, title: LIVE_TITLES.get(settings.live) || settings.live, history: entry?.history, pressed,
    flash: entry?.flash, blink: beat,
  }));
}

/*
 * Follow Me (1.3.71): a key that is a different command in each situation -
 * flying, guns, mining, salvage, scanning, driving, on foot. The app says
 * which situation the game's telemetry describes; the key draws and presses
 * that situation's command. A plugin may switch only to profiles it ships
 * itself, and ours is built per pilot, so the keys change instead of the page.
 */
const situationOf = (entry) => entry?.situation || entry?.settings?.fallback || "flight";
const situationNow = (entry) => entry?.settings?.situations?.[situationOf(entry)] ?? null;
function situationImage(entry, pressed = false) {
  const now = situationNow(entry), tag = entry?.settings?.tags?.[situationOf(entry)] || "";
  if (!now) return svgDataUrl(renderKey({ empty: true, tag, pressed }));
  return face(now, pressed, false, entry.lit, entry.value, { flash: entry.flash, progress: entry.progress, blink: beat, tag });
}

/** The picture for a key on screen, of any kind. */
function image(entry, settings, pressed = false) {
  if (entry?.kind === "live") return liveImage(entry, settings, pressed);
  if (entry?.kind === "situation") return situationImage(entry, pressed);
  return face(settings, pressed, false, entry?.lit, entry?.value, { flash: entry?.flash, progress: entry?.progress, blink: beat });
}

/*
 * Movement (1.3.58). The Stream Deck shows each image as a still, so a key
 * moves only by being drawn again. One clock, ticking only while a key on
 * screen needs it, flips a beat that blinks what the game itself blinks:
 * gear or VTOL travelling, a warning light the game flashes, a reading gone
 * critical, the pilot downed. Every other key is drawn once per change, as
 * before - a deck of steady keys costs nothing.
 */
const BLINK_MS = 500;
let beat = true;
let blinking = null;
const blinks = (entry) => entry.kind === "live"
  ? entry.status === "live" && (entry.face?.level === "critical" || entry.dead || !!entry.face?.lamps?.some((l) => l.flash))
  : entry.lit === "moving";
function startBlinking(heldKeys) {
  if (blinking || ![...visible.values()].some(blinks)) return;
  blinking = setInterval(() => {
    const due = [...visible].filter(([, entry]) => blinks(entry));
    if (!due.length) { clearInterval(blinking); blinking = null; beat = true; return; }
    beat = !beat;
    for (const [context, entry] of due)
      if (!heldKeys.has(context)) entry.action.setImage(image(entry, entry.settings)).catch(() => {});
  }, BLINK_MS);
}

/*
 * What a press did, on the key for a moment (1.3.58): a band in place of
 * the key hint - green when the game ran it, amber with the game's reason
 * when it said no, red when nothing could be pressed. It replaces the
 * Stream Deck's yellow triangle, which said only that something was wrong.
 */
const FLASH_MS = 1200;
function flash(entry, kind, text, held) {
  if (!entry) return;
  const mark = { kind, text };
  entry.flash = mark;
  if (!held) entry.action.setImage(image(entry, entry.settings)).catch(() => {});
  setTimeout(() => {
    if (entry.flash !== mark) return;
    entry.flash = undefined;
    if (visible.get(entry.action.id) === entry) entry.action.setImage(image(entry, entry.settings)).catch(() => {});
  }, FLASH_MS);
}

/*
 * Lit keys (1.2.0): a key built by Quantum Wake 1.2.73 or later for a switch
 * the game's telemetry reports carries its action id and the app's address.
 * While one is on screen, the app is asked about twice a second which of them
 * are on, off or moving, and only a key whose answer changed is redrawn. The
 * press itself never depends on it: an app that is closed, a telemetry switch
 * that is off, or an answer that is late leaves every key drawn and pressing
 * exactly as before.
 */
const POLL_MS = 450;
const RETRY_MS = 5000;

/** Stream Deck action context -> { action, settings, lit } for keys on screen. */
const visible = new Map();
let polling = false;

const LOCAL = /^http:\/\/(127\.0\.0\.1|localhost):\d+\//;
const wantsLight = (settings) => typeof settings?.action === "string" && LOCAL.test(settings?.stateUrl || "");
const wantsLive = (settings) => typeof settings?.live === "string" && LOCAL.test(settings?.stateUrl || "");
const polled = (entry) => entry.kind === "live" ? wantsLive(entry.settings)
  : entry.kind === "situation" ? LOCAL.test(entry.settings?.stateUrl || "") : wantsLight(entry.settings);

/* A figure counts as changed by its text and its warning, so a count that
   holds steady is not redrawn 2 times a second (1.2.82). */
const sameValue = (a, b) => (a?.text ?? null) === (b?.text ?? null) && !!a?.warn === !!b?.warn;
async function redraw(entry, lit, value, held) {
  if (entry.lit === lit && sameValue(entry.value, value)) return;
  entry.lit = lit;
  entry.value = value;
  if (!held) await entry.action.setImage(image(entry, entry.settings)).catch(() => {});
}

/* A live key is redrawn when what it shows changed: its face, its state, the
   red wash, or - in the graph style - a new reading on the line. */
async function redrawLive(entry, answer, held) {
  // A face read from somewhere other than the stream - the power screen's
  // pips (1.3.56) - carries its own status; the rest follow the stream's.
  const found = answer?.live?.[entry.settings.live];
  const status = !answer ? "offline" : found?.status || answer.status || "offline";
  const next = status === "offline" && !found?.status ? undefined : found;
  let grew = false;
  if (status === "live" && typeof next?.number === "number") {
    entry.history = [...(entry.history || []), next.number].slice(-HISTORY);
    grew = entry.settings.style === "graph";
  }
  const dead = status === "live" && !!answer?.dead;
  const shown = JSON.stringify([next, status, dead]);
  if (shown === entry.shown && !grew) return;
  entry.shown = shown;
  entry.face = next;
  entry.status = status;
  entry.dead = dead;
  if (!held) await entry.action.setImage(image(entry, entry.settings)).catch(() => {});
}

/*
 * A Follow Me key moves to a new situation once two readings in a row agree,
 * about a second: a frame caught between leaving one seat and taking the
 * next does not flick every key over and back. Never while the key is held,
 * so the key that is let go is the key that was pressed. No answer, or one
 * with no situation, is Flying.
 */
const SWITCH_READINGS = 2;
async function redrawSituation(entry, answer, held) {
  const known = entry.settings?.situations || {};
  const seen = answer?.situation && answer.situation in known ? answer.situation : (entry.settings?.fallback || "flight");
  if (seen === situationOf(entry) || held) entry.pending = undefined;
  else if (!entry.settled) entry.situation = seen;
  else if (entry.pending === seen && ++entry.pendingSeen >= SWITCH_READINGS) { entry.situation = seen; entry.pending = undefined; }
  else if (entry.pending !== seen) { entry.pending = seen; entry.pendingSeen = 1; }
  entry.settled = true;
  const action = situationNow(entry)?.action;
  const lit = answer?.fresh && action ? answer.lit?.[action] : undefined;
  const value = action ? answer?.values?.[action] : undefined;
  const shown = JSON.stringify([situationOf(entry), lit ?? null, value?.text ?? null, !!value?.warn]);
  if (shown === entry.shown) return;
  entry.shown = shown;
  entry.lit = lit;
  entry.value = value;
  if (!held) await entry.action.setImage(image(entry, entry.settings)).catch(() => {});
}

async function pollOnce(heldKeys) {
  const urls = new Set([...visible.values()].filter(polled).map((e) => e.settings.stateUrl));
  if (!urls.size) return false;
  let failed = false;
  for (const url of urls) {
    let answer = null;
    try {
      const response = await fetch(url, { signal: AbortSignal.timeout(1500) });
      if (response.ok) answer = await response.json();
      else failed = true;
    } catch {
      failed = true;
    }
    for (const [context, entry] of visible) {
      if (entry.settings.stateUrl !== url || !polled(entry)) continue;
      if (entry.kind === "live") { await redrawLive(entry, answer, heldKeys.has(context)); continue; }
      if (entry.kind === "situation") { await redrawSituation(entry, answer, heldKeys.has(context) || !!entry.down); continue; }
      const lit = answer?.fresh ? answer.lit?.[entry.settings.action] : undefined;
      // Not gated on fresh since 1.3.56: the app sends only values it stands
      // behind, and the pip counts come off the screen with telemetry off.
      const value = answer?.values?.[entry.settings.action];
      await redraw(entry, lit, value, heldKeys.has(context));
    }
  }
  startBlinking(heldKeys);
  return !failed;
}

function startPolling(heldKeys) {
  if (polling) return;
  polling = true;
  (async () => {
    while (polling) {
      const ok = await pollOnce(heldKeys).catch(() => false);
      if (![...visible.values()].some(polled)) break;
      await sleep(ok ? POLL_MS : RETRY_MS);
    }
    polling = false;
  })();
}

/*
 * Every press goes to the app (1.2.13.0). It has Star Citizen run the action
 * itself when the game can, and presses the pilot's key when it cannot - the
 * key as it is bound now, not as it was when the profile was built. This
 * plugin used to press that second one with a keyboard sender of its own; the
 * app has one already, for voice and the MFD. So with the app closed a key
 * presses nothing, and says so.
 *
 * A key is down for as long as the finger is: the app puts it down on the
 * first request and lets it go on the second, and lets it go by itself when it
 * has not heard "held" for a second and a half.
 */
const CONNECT_MS = 250;   // loopback answers at once when the app is up; Windows takes ~2 s to refuse it when not
const ANSWER_MS = 1500;   // the app waits up to a second on the game
const UP_TRIES = 3;
let pressCount = 0;
const newPress = () => `${process.pid}-${Date.now().toString(36)}-${++pressCount}`;

/** The app's answer, or { error: "closed" } when nothing listens and { error: "late" } when it did not answer. */
function post(url, message, answerMs = ANSWER_MS) {
  const body = JSON.stringify(message);
  return new Promise((resolve) => {
    // A connection of its own for each: a kept one may belong to an app that
    // has restarted since, and opening one on loopback costs nothing to feel.
    const req = httpRequest(url, {
      method: "POST", agent: false, headers: { "Content-Type": "application/json", "Content-Length": Buffer.byteLength(body) },
    }, (res) => {
      let text = "";
      res.setEncoding("utf8");
      res.on("data", (chunk) => { text += chunk; });
      res.on("end", () => { try { resolve(JSON.parse(text)); } catch { resolve({ error: "late" }); } });
      res.on("error", () => resolve({ error: "late" }));
    });
    const connect = setTimeout(() => { req.destroy(); resolve({ error: "closed" }); }, CONNECT_MS);
    req.on("socket", (socket) => socket.once("connect", () => clearTimeout(connect)));
    req.setTimeout(answerMs, () => { req.destroy(); resolve({ error: "late" }); });
    req.on("error", () => { clearTimeout(connect); resolve({ error: "closed" }); });
    req.end(body);
  });
}

/** Tells the app the finger lifted, and again if that did not arrive: the lease is the last resort, not the plan. */
async function letGo(state, phase) {
  clearInterval(state.beating);
  state.beating = null;
  for (let i = 0; i < UP_TRIES; i++) {
    const answer = await post(state.url, { press: state.press, phase }, state.hold + ANSWER_MS);
    if (!answer.error) return;
    await sleep(50);
  }
  log.warn(`The app did not hear that ${state.press} was let go; it lets go by itself`);
}

/** Says the finger is still there until it is not, or until the app says the key is already up. */
function keepSaying(state) {
  state.beating = setInterval(async () => {
    const answer = await post(state.url, { press: state.press, phase: "held" });
    if (answer.held === false && state.beating) {
      log.warn(`The app let go of ${state.press} by itself`);
      clearInterval(state.beating);
      state.beating = null;
      state.holding = false;
    }
  }, PRESS.BEAT_MS);
}

const HOLD_SHOWN_MS = 250; // shorter holds are over before a bar could be seen
const FILL_MS = 80;
function startFilling(state, entry, ev) {
  entry.progress = 0;
  state.fill = setInterval(() => {
    entry.progress = Math.min(1, (Date.now() - state.downAt) / state.hold);
    ev.action.setImage(image(entry, entry.settings, true)).catch(() => {});
    if (entry.progress >= 1) { clearInterval(state.fill); state.fill = null; }
  }, FILL_MS);
}
function stopFilling(state, entry) {
  if (state?.fill) { clearInterval(state.fill); state.fill = null; }
  if (entry) entry.progress = undefined;
}

class ScCommand extends SingletonAction {
  manifestId = "com.nlebel.starcitizen.command";
  kind = "command";

  /** The picture for this key now, from what it last read. */
  draw(ev, pressed = false, settings = ev.payload.settings) {
    return image(visible.get(ev.action.id), settings, pressed);
  }

  /** action id -> the press under way, for keys a finger is on. */
  held = new Map();

  async onWillAppear(ev) {
    let settings = ev.payload.settings;
    if (!settings.command) {
      settings = { ...settings, command: "flight_ready" };
      await ev.action.setSettings(settings);
    }
    visible.set(ev.action.id, { action: ev.action, settings, kind: this.kind, lit: undefined, value: undefined });
    await ev.action.setImage(this.draw(ev, false, settings));
    if (polled(visible.get(ev.action.id))) startPolling(this.held);
  }

  async onDidReceiveSettings(ev) {
    const entry = visible.get(ev.action.id);
    if (entry) { entry.settings = ev.payload.settings; entry.shown = undefined; }
    await ev.action.setImage(this.draw(ev));
    if (entry && polled(entry)) startPolling(this.held);
  }

  /** The lamp a key shows now, so a press does not blink it out. */
  litOf(ev) {
    return visible.get(ev.action.id)?.lit;
  }

  /** The figure a key shows now, for the same reason. */
  valueOf(ev) {
    return visible.get(ev.action.id)?.value;
  }

  async onKeyDown(ev) {
    const settings = ev.payload.settings;
    const r = resolve(settings);
    const entry = visible.get(ev.action.id);
    if (this.held.has(ev.action.id)) return;
    if (!settings.action && !r.key) { flash(entry, "error", "no key", false); return; }
    // Held from the start, so a key let go while the app is still answering
    // waits for this press rather than finding nothing to release.
    let started;
    const state = { press: newPress(), url: PRESS.url(settings, [...visible.values()].map((e) => e.settings)), holding: false, beating: null,
      downAt: Date.now(), hold: r.hold, started: new Promise((done) => { started = done; }) };
    this.held.set(ev.action.id, state);
    try {
      const answer = await post(state.url, PRESS.down(state.press, settings, r, globals));
      const read = PRESS.reading(answer);
      log.debug(`${settings.action || r.key}: ${answer.route || answer.error}${read.why ? ", " + read.why : ""}`);
      if (!read.pressed) {
        log.info(`${settings.action || r.key} was not pressed: ${read.why}`);
        // Too late to be shown, but perhaps not too late to have been pressed.
        if (answer.error) post(state.url, { press: state.press, phase: "gone" });
        this.held.delete(ev.action.id);
        flash(entry, read.flash.kind, read.flash.text, false);
        return;
      }
      state.holding = read.holding;
      state.downAt = Date.now();
      if (read.flash) flash(entry, read.flash.kind, read.flash.text, true);
      if (read.holding) {
        keepSaying(state);
        // A long-press bind fills a bar along the foot until it has been held
        // long enough, so the pilot knows when to let go.
        if (r.hold >= HOLD_SHOWN_MS && entry) startFilling(state, entry, ev);
      }
      ev.action.setImage(this.draw(ev, true));
    } catch (err) {
      log.error(`${settings.action || r.key}: ${err.message}`);
      this.held.delete(ev.action.id);
      stopFilling(state, entry);
      flash(entry, "error", "failed", false);
    } finally {
      started();
    }
  }

  async onKeyUp(ev) {
    const entry = visible.get(ev.action.id);
    const state = this.held.get(ev.action.id);
    if (!state) return;
    await state.started;
    if (this.held.get(ev.action.id) !== state) return;
    // The app keeps a key with a fixed hold down for the rest of it, and
    // answers when it is up. The bar fills on through that wait: the bind is
    // still being held.
    if (state.holding) await letGo(state, "up");
    stopFilling(state, entry);
    this.held.delete(ev.action.id);
    await ev.action.setImage(this.draw(ev));
  }

  async onWillDisappear(ev) {
    visible.delete(ev.action.id);
    // Never leave a key stuck down if the page changes mid-press.
    const state = this.held.get(ev.action.id);
    if (state) {
      stopFilling(state, null);
      this.held.delete(ev.action.id);
      await state.started;
      if (state.holding) await letGo(state, "gone");
    }
  }

}

/*
 * SC Live (1.3.55): a key that shows a reading from the game's telemetry and,
 * when the app built it with an action, presses that action as a command key
 * would - so a shields gauge can still be the shield power key. Telemetry
 * only ever redraws it; a press is always the pilot's.
 */
class ScLive extends ScCommand {
  manifestId = "com.nlebel.starcitizen.live";
  kind = "live";

  async onWillAppear(ev) {
    // No placeholder command: a command key gets Flight Ready, whose key a
    // live key must never press.
    const settings = ev.payload.settings;
    visible.set(ev.action.id, { action: ev.action, settings, kind: this.kind });
    await ev.action.setImage(this.draw(ev, false, settings));
    if (polled(visible.get(ev.action.id))) startPolling(this.held);
  }

  async onKeyDown(ev) {
    const settings = ev.payload.settings;
    if (typeof settings.action !== "string") {
      await ev.action.setImage(this.draw(ev, true));
      await sleep(80);
      await ev.action.setImage(this.draw(ev));
      return;
    }
    return super.onKeyDown(ev);
  }
}

/*
 * SC Situation (1.3.71): a Follow Me key. Built by the app, one per slot,
 * with each situation's command settings; pressed as the command it shows.
 */
class ScSituation extends ScCommand {
  manifestId = "com.nlebel.starcitizen.situation";
  kind = "situation";

  async onWillAppear(ev) {
    const settings = ev.payload.settings;
    visible.set(ev.action.id, { action: ev.action, settings, kind: this.kind });
    await ev.action.setImage(this.draw(ev, false, settings));
    if (polled(visible.get(ev.action.id))) startPolling(this.held);
  }

  async onKeyDown(ev) {
    const entry = visible.get(ev.action.id);
    const now = situationNow(entry);
    if (!entry || !now) {
      await ev.action.setImage(this.draw(ev, true));
      await sleep(80);
      await ev.action.setImage(this.draw(ev));
      return;
    }
    entry.down = true;
    return super.onKeyDown({ action: ev.action, payload: { ...ev.payload, settings: now } });
  }

  async onKeyUp(ev) {
    try { await super.onKeyUp(ev); }
    finally { const entry = visible.get(ev.action.id); if (entry) entry.down = false; }
  }
}

streamDeck.settings.onDidReceiveGlobalSettings((ev) => {
  globals = { ...globals, ...ev.settings };
  log.info(`Global settings: ${JSON.stringify(globals)}`);
});

streamDeck.actions.registerAction(new ScCommand());
streamDeck.actions.registerAction(new ScLive());
streamDeck.actions.registerAction(new ScSituation());
await streamDeck.connect();
const g = await streamDeck.settings.getGlobalSettings();
globals = { ...globals, ...g };
