/* What a key asks the app for, and what the answer means on the key (1.2.13).
   Apart from plugin.js so it can be run without a Stream Deck: no imports, no
   timers, no network. The app presses every key; this plugin has no way to
   press one itself any more, so every answer that is not a press has to say
   on the key what went wrong. */
(() => {
  const LOCAL = /^http:\/\/(127\.0\.0\.1|localhost):\d+\//;
  const HOME = "http://127.0.0.1:31337/api/streamdeck/press";

  /* A key says "still held" this often. The app lets go of one it has not
     heard about for 1.5 s (HeldKeys.Lease), so three can go missing. */
  const BEAT_MS = 400;

  /** Where a key's press goes. One placed by hand, or built before 1.3.54, has no
      address of its own: it follows the other keys on the deck, then the app's usual port. */
  function url(settings, others = []) {
    for (const s of [settings, ...others]) {
      if (LOCAL.test(s?.pressUrl || "")) return s.pressUrl;
      if (LOCAL.test(s?.stateUrl || "")) return s.stateUrl.replace(/\/state$/, "/press");
    }
    return HOME;
  }

  /** The finger went down. `key` goes along for what the action cannot say: the wheel's
      direction, and a key with no action. The app finds the pilot's key itself. A key
      placed by hand has its command's action, unless the pilot typed a key into it - which
      is also what a profile from before 1.3.54 looks like, all of it Flight Ready by name. */
  function down(press, settings, r, globals = {}) {
    const written = (settings?.keyOverride || "").trim();
    const built = typeof settings?.action === "string" ? settings.action : undefined;
    const action = built ?? (written ? undefined : r.cmd?.action);
    return {
      press, action, holdMs: r.hold, tap: r.tap,
      // With an action, a blank key means it has none: r.key would be the placeholder command's.
      key: (built ? written : r.key) || undefined,
      own: (!!settings?.ownKey && !!written) || undefined,
      typed: globals.layout === "typed" || undefined,
    };
  }

  /**
   * What to show for an answer. `pressed`: it went, so the key is drawn pressed
   * until the finger lifts. `holding`: the app has the key down and is waiting
   * to hear about the finger. `flash`: the band on the key, or null.
   */
  function reading(answer) {
    const no = (kind, text, why) => ({ pressed: false, holding: false, flash: { kind, text }, why });
    if (answer?.error === "closed") return no("error", "app closed", "Quantum Wake is not running, and it is what presses the key");
    if (!answer || answer.error) return no("error", "no answer", "Quantum Wake did not answer in time");
    if (answer.route === "game")
      return { pressed: true, holding: false, why: answer.why,
        flash: answer.ok ? { kind: "game", text: "game" } : { kind: "refused", text: answer.word || "refused" } };
    if (answer.route === "app")
      return answer.ok ? { pressed: true, holding: !!answer.held, flash: null, why: answer.why }
        : no(answer.word === "game not in front" ? "refused" : "error", answer.word || "failed", answer.why);
    // An app before 1.4.79 answers "key": press it yourself. This plugin cannot.
    if (answer.route === "key") return no("error", "update app", "this Quantum Wake is older than the plugin and leaves the key to it; update Quantum Wake");
    return no("error", "failed", answer.why || answer.message);
  }

  globalThis.QWDeckPress = { url, down, reading, BEAT_MS };
})();
