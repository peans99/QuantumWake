/* Shared by the builder and the plugin: the preview must use the same label
   wrapping and symbols as the physical buttons. No game or device access. */
(() => {
  const icons = {
    command: '<rect x="4" y="4" width="6" height="6" rx="1"/><rect x="14" y="4" width="6" height="6" rx="1"/><rect x="4" y="14" width="6" height="6" rx="1"/><rect x="14" y="14" width="6" height="6" rx="1"/>',
    flight: '<path d="m12 2 8 18-8-4-8 4Z"/><path d="M12 16v6M8 10h8"/>',
    engine: '<path d="M7 3h10v10l-3 3h-4l-3-3ZM7 8H3v7h4m10-7h4v7h-4M10 19l2 3 2-3M9 6h6"/>',
    navigation: '<circle cx="12" cy="12" r="10"/><path d="m15 6-1 8-8 4 4-8Z"/>',
    combat: '<circle cx="12" cy="12" r="7"/><path d="M12 1v6m0 10v6M1 12h6m10 0h6m-11-3v6m-3-3h6"/>',
    power: '<path d="m13 2-8 12h6l-1 8 9-12h-7Z"/>',
    mining: '<path d="m5 20 12-12M3 6q9-6 18 3l-6-1-4 5-2-6Z"/>',
    salvage: '<path d="M8 3 3 8l4 4m9-9 5 5-4 4M7 12l-2 6 7 4 7-4-2-6M9 8h6v7H9Z"/>',
    ground: '<path d="M3 15V9h4l3-5h7l4 7v4ZM7 9h11M12 4v5"/><circle cx="7" cy="17" r="3"/><circle cx="18" cy="17" r="3"/>',
    utilities: '<path d="M14 4a6 6 0 0 0-7 7l-5 5 4 4 5-5a6 6 0 0 0 7-7l-4 4-4-4Z"/>',
    extended: '<rect x="3" y="3" width="18" height="18" rx="3"/><path d="M12 7v10M7 12h10"/>',
    gear: '<path d="M12 3v9m-7-4 7 4 7-4M5 8v9m14-9v9"/><circle cx="5" cy="19" r="2"/><circle cx="19" cy="19" r="2"/><circle cx="12" cy="15" r="2"/>',
    radio: '<path d="M10 16a5 5 0 0 1 0-10m4 10a5 5 0 0 0 0-10M6 20a10 10 0 0 1 0-18m12 18a10 10 0 0 0 0-18M12 12v10m-4 0h8"/><circle cx="12" cy="11" r="1"/>',
    shield: '<path d="m12 2 9 4v6c0 5-9 10-9 10S3 17 3 12V6Z"/><path d="M12 7v10m-4-5h8"/>',
    target: '<circle cx="12" cy="12" r="6"/><path d="M12 1v5m0 12v5M1 12h5m12 0h5"/><circle cx="12" cy="12" r="1"/>',
    weapons: '<path d="m4 20 5-10 5 2-4 8Zm5-10 3-6 8 4-3 6Zm4-8 9 4m-5 8 4-8M3 20h9"/>',
    missile: '<path d="M8 16C8 7 15 3 21 3c0 6-4 13-13 13Zm0 0-5 1 2-5m3 4-1 5 5-2M4 20l-2 2"/><circle cx="16" cy="8" r="2"/>',
    countermeasures: '<path d="m12 3 2 5-2 5-2-5Zm-7 8 2 4-2 4-2-4Zm14 0 2 4-2 4-2-4ZM12 16v6M1 6l4 2m18-2-4 2"/>',
    quantum: '<path d="m3 12 9-10 9 10-9 10Z"/><path d="m8 12 4-5 4 5-4 5ZM1 12h6m10 0h6"/>',
    tractor: '<rect x="2" y="8" width="4" height="8" rx="1"/><path d="M6 10 22 4M6 14l16 6"/><rect x="13" y="9" width="6" height="6" rx="1"/><path d="m10 10-2 2 2 2"/>',
    scan: '<path d="M3 12a9 9 0 0 1 18 0M6 12a6 6 0 0 1 12 0M12 12l6-8M4 19h16"/><circle cx="12" cy="12" r="2"/>',
    lights: '<path d="M4 7q8 0 8 5t-8 5ZM15 5l6-2m-6 6 7-1m-7 5h7m-7 4 6 2"/>',
    door: '<path d="M4 22V3h16v19M9 22V7l11-4M13 14v3M2 22h20"/>',
    // Docking (1.2.143): two hulls closing on a collar. It drew the flight
    // arrow before, like five other keys in Flight.
    dock: '<path d="M2 7h6l2 2v6l-2 2H2M22 7h-6l-2 2v6l2 2h6M10 12h4M12 4v3m0 10v3"/>',
    lock: '<rect x="4" y="10" width="16" height="12" rx="2"/><path d="M8 10V6a4 4 0 0 1 8 0v4m-4 5v3"/>',
    seat: '<path d="m8 2 2 10h9l2 7H7L4 5M7 19l-2 3m13-3 2 3"/>',
    camera: '<path d="M3 7h5l2-3h5l2 3h4v14H3Z"/><circle cx="12" cy="13" r="4"/>',
    inventory: '<path d="M4 7h16v14H4ZM8 7V3h8v4m-8 5h8m-4 0v5"/>',
    brake: '<circle cx="12" cy="12" r="7"/><path d="M3 4a12 12 0 0 0 0 16M21 4a12 12 0 0 1 0 16M10 8v8m4-8v8"/>',
    cruise: '<path d="M3 18a10 10 0 1 1 18 0M12 14l6-6M5 12h2m10 5 2 1M12 4v2"/><circle cx="12" cy="14" r="2"/>',
    warning: '<path d="m12 2 10 19H2Z"/><path d="M12 8v6m0 3v1"/>',
    // Shield faces (1.2.115): the ship seen from above, nose up, with the face
    // the key raises drawn heavy; Top and Bottom see it side on. Balance draws
    // every face light. On the deck they stand round Balance as on the ship.
    shield_front: '<path d="m12 7 4.5 10-4.5-2.5L7.5 17Z"/><path d="M5 5q7-4.5 14 0" stroke-width="3.2"/>',
    shield_back: '<path d="m12 7 4.5 10-4.5-2.5L7.5 17Z"/><path d="M5 19q7 4.5 14 0" stroke-width="3.2"/>',
    shield_left: '<path d="m12 7 4.5 10-4.5-2.5L7.5 17Z"/><path d="M5 5q-4.5 7 0 14" stroke-width="3.2"/>',
    shield_right: '<path d="m12 7 4.5 10-4.5-2.5L7.5 17Z"/><path d="M19 5q4.5 7 0 14" stroke-width="3.2"/>',
    shield_top: '<path d="M4 13h12l4-1.5-3-1.5H7Z"/><path d="M4 7q8-5 16 0" stroke-width="3.2"/>',
    shield_bottom: '<path d="M4 13h12l4-1.5-3-1.5H7Z"/><path d="M4 18q8 5 16 0" stroke-width="3.2"/>',
    shield_balance: '<path d="m12 7 4.5 10-4.5-2.5L7.5 17Z"/><path d="M6 4q6-3.5 12 0M6 20q6 3.5 12 0M4 6q-3.5 6 0 12M20 6q3.5 6 0 12"/>',
    back: '<path d="m10 4-8 8 8 8M3 12h19"/>',
    next: '<path d="m5 4 8 8-8 8m9-16 8 8-8 8"/>'
  };
  const esc = value => String(value ?? '').replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
  const colorOf = color => /^#[0-9a-f]{6}$/i.test(color || '') ? color : '#a6bad0';
  function classify(command, palette) {
    const group = String(command.group || '').toLowerCase();
    const base = palette.groups.find(rule => rule.match.some(word => group.includes(word.toLowerCase()))) || palette.fallback;
    const text = (String(command.id || '').split('/').pop() + ' ' + command.label).replace(/\s+/g, ' ').toLowerCase();
    const action = palette.actions.find(rule => rule.match.some(word => text.includes(word.toLowerCase())));
    return { icon: action?.icon || base.icon, color: action?.color || base.color };
  }
  function prettyKey(combo) {
    const names = { lctrl:'Ctrl', rctrl:'R Ctrl', lalt:'Alt', ralt:'R Alt', lshift:'Shift', rshift:'R Shift',
      backspace:'Bksp', enter:'Enter', space:'Space', escape:'Esc', capslock:'Caps', scrolllock:'Scroll', numlock:'Num Lock',
      mouse1:'LMB', mouse2:'RMB', mouse3:'MMB', mwheel_up:'Wheel ↑', mwheel_down:'Wheel ↓',
      np_enter:'Num Enter', np_period:'Num .', np_multiply:'Num ×', np_divide:'Num /', np_add:'Num +', np_subtract:'Num −',
      pgup:'PgUp', pgdn:'PgDn', up:'↑', down:'↓', left:'←', right:'→' };
    const parts = String(combo || '').split('+').map(part => part.trim().toLowerCase());
    const modifier = key => /^(l|r)(ctrl|alt|shift)$/.test(key);
    return [...parts.filter(modifier), ...parts.filter(key => !modifier(key))].map(part => {
      const key = part.trim().toLowerCase();
      return names[key] || (/^np_\d$/.test(key) ? 'Num ' + key.slice(3) : key.toUpperCase());
    }).join(' + ');
  }
  // The device's SVG renderer has no canvas to measure with. These Segoe UI
  // advances were measured in Chrome; a small allowance keeps edges clear.
  const advances = [0.276,0.328,0.494,0.593,0.576,0.868,0.85,0.293,0.37,0.37,0.456,0.708,0.271,0.405,0.271,0.444,0.576,0.576,0.576,0.576,0.576,0.576,0.576,0.576,0.576,0.576,0.271,0.271,0.708,0.708,0.708,0.438,0.955,0.704,0.642,0.625,0.738,0.533,0.521,0.711,0.767,0.317,0.446,0.649,0.512,0.958,0.791,0.759,0.615,0.759,0.653,0.561,0.586,0.724,0.667,1.005,0.656,0.607,0.607,0.37,0.437,0.37,0.708,0.416,0.314,0.539,0.621,0.48,0.62,0.542,0.384,0.62,0.603,0.285,0.285,0.56,0.285,0.917,0.605,0.612,0.621,0.62,0.398,0.44,0.39,0.605,0.542,0.798,0.553,0.539,0.48,0.37,0.327,0.37,0.708];
  function width(text, size) {
    return [...text].reduce((sum, ch) => {
      const code = ch.normalize('NFD').charCodeAt(0) - 32;
      return sum + size * (code >= 0 && code < advances.length ? advances[code] * 1.02 : 1);
    }, 0);
  }
  // Where a word too wide for the key can be broken without cutting a word in
  // two: after _ / or -, and where a lower-case letter meets a capital. 256 of
  // the game's 1,093 action labels are untranslated ids with no spaces at all,
  // like character_customizer_yaw_left, and were cut at whichever letter ran
  // out of room.
  const pieces = word => word.split(/(?<=[_\/-])(?=.)|(?<=[a-z])(?=[A-Z])/);
  function wrap(text, size, available, hyphenate = false) {
    const result = [];
    for (const paragraph of String(text || '').replace(/\\n/g, '\n').split('\n')) {
      let line = '';
      const put = (part, space) => {
        const joined = line + (line && space ? ' ' : '') + part;
        if (line && width(joined, size) > available) { result.push(line); line = part; }
        else line = joined;
      };
      for (const word of paragraph.trim().split(/\s+/).filter(Boolean)) {
        if (width(word, size) <= available) { put(word, true); continue; }
        pieces(word).forEach((piece, index) => {
          // Last resort, and said so with a hyphen rather than silently.
          while (hyphenate && width(piece, size) > available && [...piece].length > 3) {
            const chars = [...piece]; let cut = 2;
            while (cut < chars.length - 2 && width(chars.slice(0, cut + 1).join('') + '-', size) <= available) cut++;
            if (line) result.push(line);
            result.push(chars.slice(0, cut).join('') + '-'); line = ''; piece = chars.slice(cut).join('');
          }
          put(piece, index === 0);
        });
      }
      if (line) result.push(line);
    }
    return result;
  }
  function textBlock(label, center, available = 122, maxSize = 36, twoLineSize = 28) {
    let size = maxSize, lines = [];
    const fits = (candidate, at, room = available) => candidate.every(line => width(line, at) <= room);
    // Shrink intact words first. Breaking a short word at a large size can
    // make it look worse than the same word fitting cleanly one size down.
    for (; size >= 18; size -= 2) {
      lines = wrap(label, size, available);
      if (fits(lines, size)
          && (lines.length <= 1 || (size <= twoLineSize && lines.length <= 2) || (size <= 18 && lines.length <= 3))) break;
    }
    size = Math.max(18, size);
    if (!fits(lines, size)) {
      // One word wider than the key even at the floor (Compensation,
      // Disintegration, [Experimental]): a size smaller reads better than the
      // word in two pieces. Only for those, so long labels keep the floor.
      // It may also take 6 px of the side margin, still 8 px clear of the
      // frame: Countermeasure is 127 px at 16 and the usual room is 122.
      const room = available + 6, smaller = wrap(label, 16, room);
      if (fits(smaller, 16, room)) { size = 16; lines = smaller; }
      else lines = wrap(label, size, available, true);
    }
    if (lines.length > 3) {
      lines = lines.slice(0, 3); let last = lines[2];
      while (last && width(last + '…', size) > available) last = last.slice(0, -1);
      lines[2] = last + '…';
    }
    const step = size * 1.1, y = center - (lines.length - 1) * step / 2 + size * .34;
    return lines.map((line, index) => `<text x="72" y="${(y + index * step).toFixed(1)}" font-size="${size}">${esc(line)}</text>`).join('');
  }
  const glyph = (icon, color, x, y, size) => `<g transform="translate(${x} ${y}) scale(${size / 24})" fill="none" stroke="${color}" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">${icons[icon] || icons.command}</g>`;
  /* The look (1.3.58). A key is lit from above in its own colour - a soft
     wash behind the icon over a dark ground - with a bright strip along the
     top and a hairline border; a pressed key darkens, takes a full-strength
     border and sinks 2 px, so a press is felt on the glass. Gradients only:
     the Stream Deck's SVG renderer (Qt SVG Tiny) draws no filters or blur. */
  const hex = color => [1, 3, 5].map(i => parseInt(color.slice(i, i + 2), 16));
  const mix = (color, toward, t) => '#' + hex(color).map((c, i) => Math.round(c + (hex(toward)[i] - c) * t).toString(16).padStart(2, '0')).join('');
  const frame = (color, pressed, warn, edge) => {
    const id = color.slice(1) + (pressed ? 'p' : '');
    const top = mix(color, '#0a1018', pressed ? .9 : .82), border = edge || (warn ? '#ffa08b' : color);
    return `<defs><linearGradient id="g${id}" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="${top}"/><stop offset=".55" stop-color="#0a1018"/><stop offset="1" stop-color="#06090e"/></linearGradient>`
      + `<radialGradient id="h${id}" cx=".5" cy=".24" r=".5"><stop offset="0" stop-color="${color}" stop-opacity="${pressed ? .12 : .2}"/><stop offset="1" stop-color="${color}" stop-opacity="0"/></radialGradient></defs>`
      + `<rect width="144" height="144" rx="12" fill="url(#g${id})"/><rect width="144" height="144" rx="12" fill="url(#h${id})"/>`
      + `<rect x="2" y="2" width="140" height="140" rx="10" fill="none" stroke="${border}" stroke-opacity="${pressed || warn || edge ? 1 : .42}" stroke-width="${pressed || warn || edge ? 3 : 1.5}"/>`
      + `<path d="M22 3.5h100" stroke="${color}" stroke-opacity=".28" stroke-width="7" stroke-linecap="round"/><path d="M22 3.5h100" stroke="${pressed ? '#ffffff' : color}" stroke-width="3" stroke-linecap="round"/>`;
  };
  // A pressed key's face sinks a little, as a real key would.
  const sink = (pressed, body) => pressed ? `<g transform="translate(0 2)">${body}</g>` : body;
  // A lamp in the top-right corner for a key the game's telemetry can speak
  // for (1.2.73): green when what it switches is on, dim when off, amber while
  // gear or VTOL is moving - blinking since 1.3.58, as the game's own lamp
  // does while it travels. No lamp at all when nothing is known.
  const LAMP = { on: '#5ef08a', off: '#3a4a5c', moving: '#ffbf3c' };
  const lamp = (lit, blink) => {
    if (!LAMP[lit]) return '';
    const dim = lit === 'moving' && blink === false;
    return (lit === 'on' || (lit === 'moving' && !dim) ? `<circle cx="124" cy="20" r="12" fill="${LAMP[lit]}" fill-opacity=".22"/>` : '')
      + `<circle cx="124" cy="20" r="7" fill="${dim ? '#5a4a22' : LAMP[lit]}" stroke="#0a1018" stroke-width="2"/>`;
  };
  // A live figure in the top-left corner (1.2.82): decoys left, boost
  // reserve, pips off the screen. On a dark pill since 1.3.58, so it reads
  // over the icon's wash. Amber when it is low. Nothing when the game has not said.
  const figure = value => {
    if (!value?.text) return '';
    const text = String(value.text), size = text.length <= 2 ? 19 : text.length === 3 ? 15 : 12;
    const w = Math.max(24, width(text, size) + 12), color = value.warn ? '#ffbf3c' : '#e8f4ff';
    return `<rect x="8" y="12" width="${w.toFixed(1)}" height="${size + 8}" rx="${(size + 8) / 2}" fill="#06090e" fill-opacity=".85" stroke="${color}" stroke-opacity=".35"/>`
      + `<text x="${(8 + w / 2).toFixed(1)}" y="${(12 + size + 2).toFixed(1)}" text-anchor="middle" font-family="Segoe UI, Arial, sans-serif" font-size="${size}" font-weight="700" fill="${color}">${esc(text)}</text>`;
  };
  /* What a press did (1.3.58), for a moment after it: a band across the
     foot of the key in place of the key hint. Green when the game ran it,
     amber when the game said no (with its reason in a word: NOT HERE,
     BLOCKED, TOO SOON), red when nothing could be pressed. Before this a
     refusal was the Stream Deck's own yellow triangle, the same for every
     reason, and a press the game ran looked like any other. */
  const FLASH = { game: '#2f9e5a', refused: '#d9901c', error: '#d8453a' };
  const band = flash => {
    if (!flash || !FLASH[flash.kind]) return '';
    const text = String(flash.text || '').toUpperCase(), mark = flash.kind === 'game' ? '✓ ' : flash.kind === 'error' ? '✕ ' : '';
    return `<rect x="7" y="111" width="130" height="26" rx="7" fill="${FLASH[flash.kind]}"/>`
      + `<text x="72" y="129" text-anchor="middle" font-family="Segoe UI, Arial, sans-serif" font-size="${fit(mark + text, 118, 15, 9)}" font-weight="800" fill="#ffffff">${esc(mark + text)}</text>`;
  };
  // How far through its hold a press is: a bar filling along the foot, for
  // a key that has to be held (self destruct's half second, a pip held to max).
  const holding = (progress, color) => progress == null ? ''
    : `<rect x="10" y="137" width="124" height="4" rx="2" fill="#1c2733"/><rect x="10" y="137" width="${(124 * Math.max(0, Math.min(1, progress))).toFixed(1)}" height="4" rx="2" fill="${progress >= 1 ? '#5ef08a' : color}"/>`;
  // Which situation a Follow Me key is showing (1.3.71), where a figure
  // would go: a key that changed under the finger says why.
  const tagPill = tag => {
    if (!tag) return '';
    const text = String(tag), w = width(text, 11) + 12;
    return `<rect x="8" y="12" width="${w.toFixed(1)}" height="18" rx="9" fill="#06090e" fill-opacity=".85" stroke="#90a8c0" stroke-opacity=".35"/>`
      + `<text x="${(8 + w / 2).toFixed(1)}" y="25" text-anchor="middle" font-family="Segoe UI, Arial, sans-serif" font-size="11" font-weight="700" fill="#a9bccf">${esc(text)}</text>`;
  };
  const svg = (body, title) => `<svg xmlns="http://www.w3.org/2000/svg" width="144" height="144" viewBox="0 0 144 144" style="letter-spacing:0"><title>${esc(title)}</title>${body}</svg>`;
  function renderKey(options) {
    // A Follow Me slot with nothing in it for this situation: a dim key that
    // says so, rather than a blank one that looks broken.
    if (options.empty) return svg(frame('#3a4a5c', options.pressed, false) + tagPill(options.tag)
      + `<text x="72" y="84" text-anchor="middle" font-family="Segoe UI, Arial, sans-serif" font-size="14" font-weight="600" fill="#6d8296">${esc(options.label || 'Nothing here')}</text>`,
      (options.tag ? options.tag + ' · ' : '') + (options.label || 'Nothing here'));
    const color = colorOf(options.color), key = options.keyText || '', label = String(options.label || '');
    let keySize = width(key, 18) <= 124 ? 18 : 14;
    let hints = key ? wrap(key, keySize, 124) : [];
    if (hints.length > 2) { keySize = 12; hints = wrap(key, keySize, 124); }
    const center = hints.length > 1 ? 78 : 81, iconSize = hints.length > 1 ? 28 : 32;
    const flash = options.flash && FLASH[options.flash.kind] ? options.flash : null;
    return svg(frame(color, options.pressed, options.warn, flash ? FLASH[flash.kind] : null) + sink(options.pressed, lamp(options.lit, options.blink) + (options.value?.text ? figure(options.value) : tagPill(options.tag))
      + glyph(options.warn ? 'warning' : options.icon, options.warn ? '#ffa08b' : color, 72 - iconSize / 2, 12, iconSize)
      + `<g fill="#f5f8fc" font-weight="650" text-anchor="middle" font-family="Segoe UI, Arial, sans-serif">${textBlock(label, center, 122, 36, hints.length > 1 ? 24 : 28)}</g>`
      + (key && !flash ? `<path d="M16 115h112" stroke="#90a8c0" stroke-opacity=".24"/><g fill="#c9d6e5" text-anchor="middle" font-size="${keySize}" font-weight="600" font-family="Segoe UI, Arial, sans-serif">${hints.map((line, index) => `<text x="72" y="${hints.length > 1 ? 126 + index * 13 : 133}">${esc(line)}</text>`).join('')}</g>` : '')
      + band(flash) + holding(options.progress, color)), label + (key ? ' · ' + key : '') + (LAMP[options.lit] ? ' · ' + options.lit : '') + (options.value?.text ? ' · ' + options.value.text : '') + (flash ? ' · ' + flash.text : ''));
  }
  function renderFolder(options) {
    const color = colorOf(options.color);
    // Two stacked tabs in the corner: this key opens a page, it presses nothing.
    const opens = options.icon === 'back' || options.icon === 'next' ? ''
      : `<g fill="none" stroke="${color}" stroke-width="2" stroke-linejoin="round" stroke-opacity=".7"><path d="M114 14h16v12h-16z"/><path d="M118 10h16v12" stroke-opacity=".4"/></g>`;
    return svg(frame(color, false, false) + opens + glyph(options.icon || 'command', color, 49, 13, 46)
      + `<g fill="#f5f8fc" font-weight="650" text-anchor="middle" font-family="Segoe UI, Arial, sans-serif">${textBlock(options.label, 107, 122, 26)}</g>`, options.label || '');
  }
  /* Live keys (1.3.55): a reading from the game's telemetry, worked out by
     the app (StreamDeckLive.cs) and drawn here in the key's style. The same
     drawing is the deck page's preview. States: "live"; "stale", the last
     reading greyed with STALE under it; "offline", nothing but the word. A
     red wash while the pilot is dead or downed. A key whose reading is not
     in the frame shows a dash, never a zero. */
  const LEVEL = { low: '#ffbf3c', critical: '#ff6b5b' };
  const LAMP_FILL = { ok: '#2f9e5a', minor: '#e0a526', major: '#e2473a', off: '#1c2733' };
  const font = 'font-family="Segoe UI, Arial, sans-serif"';
  // The largest size up to max at which text fits the width, never under min.
  const fit = (text, room, max, min = 12) => { let size = max; while (size > min && width(String(text), size) > room) size -= 1; return size; };
  const line = (text, y, size, fill, weight = 700) => `<text x="72" y="${y}" text-anchor="middle" ${font} font-size="${size}" font-weight="${weight}" fill="${fill}">${esc(text)}</text>`;
  const arc = (ratio, r, cx, cy) => {
    const a = Math.max(0, Math.min(1, ratio)) * 2 * Math.PI, x = cx + r * Math.sin(a), y = cy - r * Math.cos(a);
    return ratio >= .999 ? `<circle cx="${cx}" cy="${cy}" r="${r}"/>` : `<path d="M${cx} ${cy - r}A${r} ${r} 0 ${a > Math.PI ? 1 : 0} 1 ${x.toFixed(2)} ${y.toFixed(2)}"/>`;
  };
  /* Tape (1.3.73): the reading on a scale that slides under a fixed caret,
     as an aircraft's speed or heading tape - the number above it, so the
     tape adds where it is heading rather than replacing what it is. Majors
     on a 1-2-5 step near half the value, five minors to each; a reading in
     degrees is a compass, 30 degrees a major, wrapping past 360. */
  const niceStep = x => {
    const p = 10 ** Math.floor(Math.log10(x)), m = x / p;
    return p * (m < 1.5 ? 1 : m < 3.5 ? 2 : m < 7.5 ? 5 : 10);
  };
  function tape(value, degrees, accent) {
    const major = degrees ? 30 : niceStep(Math.max(Math.abs(value), 1) / 2), minor = major / 5, px = 46 / major;
    const lo = value - 64 / px, hi = value + 64 / px;
    let marks = `<rect x="8" y="86" width="128" height="40" rx="5" fill="#0f1720" stroke="#3a4a5c"/>`;
    for (let k = Math.ceil(lo / minor); k <= Math.floor(hi / minor); k++) {
      const t = k * minor, x = 72 + (t - value) * px, big = k % 5 === 0;
      if (x < 10 || x > 134) continue;
      marks += `<path d="M${x.toFixed(1)} 126v-${big ? 12 : 6}" stroke="#90a8c0" stroke-width="${big ? 2 : 1}"/>`;
      if (big && x > 22 && x < 122) {
        const shown = degrees ? ((Math.round(t) % 360) + 360) % 360 : +t.toFixed(major < 1 ? 1 : 0);
        marks += `<text x="${x.toFixed(1)}" y="106" text-anchor="middle" ${font} font-size="13" font-weight="600" fill="#a9bccf" stroke="#0f1720" stroke-width="3" paint-order="stroke">${esc(String(shown))}</text>`;
      }
    }
    return marks + `<path d="M64 86h16l-8 9z" fill="${accent}"/><path d="M72 112v14" stroke="${accent}" stroke-width="2"/>`;
  }
  function liveBody(face, style, accent, history, base, status_ = 'live', blink) {
    const text = face.text ?? '—', sub = face.sub || '';
    const main = (size, y) => line(text, y, fit(text, 124, size), face.level ? accent : '#f5f8fc');
    const second = y => sub ? line(sub, y, fit(sub, 124, 16, 11), '#a9bccf', 600) : '';
    if (face.lamps) {
      return face.lamps.map((lamp, i) => {
        const x = 7 + (i % 5) * 26.4, y = 42 + Math.floor(i / 5) * 42;
        // A lamp the game flashes blinks here too (1.3.58): out on the off beat, its colour kept as an outline.
        const dark = lamp.flash && blink === false, fill = LAMP_FILL[lamp.state];
        return `<rect x="${x}" y="${y}" width="24" height="34" rx="4" fill="${dark ? '#1c2733' : fill || '#0f1720'}" stroke="${dark ? fill : '#3a4a5c'}" stroke-width="${dark ? 1.5 : lamp.state ? 0 : 1}"/>`
          + `<text x="${x + 12}" y="${y + 21}" text-anchor="middle" ${font} font-size="${lamp.name.length > 3 ? 7.5 : 10}" letter-spacing="-0.2" font-weight="700" fill="${lamp.state && lamp.state !== 'off' && !dark ? '#0a1018' : '#6d8296'}">${esc(lamp.name)}</text>`;
      }).join('');
    }
    if (face.bars && style === 'columns') {
      // The power screen's own shape: systems side by side, filled bottom up.
      const n = face.bars.length, w = (120 - 6 * (n - 1)) / n;
      return face.bars.map((bar, i) => {
        const x = 12 + i * (w + 6), fill = LEVEL[bar.level] || (status_ === 'live' && bar.color) || base, h = 74 * (bar.ratio ?? 0);
        return `<rect x="${x.toFixed(1)}" y="40" width="${w.toFixed(1)}" height="74" rx="3" fill="#1c2733"/>`
          + (bar.ratio == null ? '' : `<rect x="${x.toFixed(1)}" y="${(114 - h).toFixed(1)}" width="${w.toFixed(1)}" height="${h.toFixed(1)}" rx="3" fill="${fill}"/>`)
          + `<text x="${(x + w / 2).toFixed(1)}" y="132" text-anchor="middle" ${font} font-size="${fit(bar.name, w + 4, 12, 8)}" font-weight="700" fill="#a9bccf">${esc(bar.name)}</text>`;
      }).join('');
    }
    if (face.bars) {
      return face.bars.map((bar, i) => {
        const y = 42 + i * 23, fill = LEVEL[bar.level] || base;
        return `<text x="10" y="${y + 13}" ${font} font-size="${fit(bar.name, 37, 13, 8)}" font-weight="700" fill="#a9bccf">${esc(bar.name)}</text>`
          + `<rect x="50" y="${y + 2}" width="84" height="13" rx="3" fill="#1c2733"/>`
          + (bar.ratio == null ? '' : `<rect x="50" y="${y + 2}" width="${(84 * bar.ratio).toFixed(1)}" height="13" rx="3" fill="${fill}"/>`);
      }).join('');
    }
    if (style === 'pips' && face.of > 0) {
      // As the game's power screen draws them: a column per system, a box per
      // pip it has room for, lit from the bottom up - the same way up as the
      // + over − of the Power folder, so the key reads like the screen.
      const n = Math.min(face.of, 16), lit = Math.max(0, Math.min(face.number ?? 0, n)), gap = n > 10 ? 2 : 3;
      const h = (96 - gap * (n - 1)) / n;
      const boxes = Array.from({ length: n }, (_, i) => {
        const y = 134 - (i + 1) * h - i * gap;
        return `<rect x="92" y="${y.toFixed(1)}" width="36" height="${h.toFixed(1)}" rx="2" fill="${i < lit ? accent : '#1c2733'}" stroke="${i < lit ? 'none' : '#3a4a5c'}"/>`;
      }).join('');
      const text = face.text ?? '—';
      return `<text x="48" y="96" text-anchor="middle" ${font} font-size="${fit(text, 76, 34)}" font-weight="700" fill="${face.level ? accent : '#f5f8fc'}">${esc(text)}</text>` + boxes;
    }
    if (style === 'ring' && face.ratio != null) {
      return `<g fill="none" stroke-width="9" stroke-linecap="round"><circle cx="72" cy="80" r="40" stroke="#1c2733"/><g stroke="${accent}">${arc(face.ratio, 40, 72, 80)}</g></g>`
        + line(text, 88, fit(text, 64, 24), face.level ? accent : '#f5f8fc') + (sub ? line(sub, 136, fit(sub, 124, 13, 10), '#a9bccf', 600) : '');
    }
    if (style === 'bar' && face.ratio != null) {
      return main(30, 76) + second(97)
        + `<rect x="12" y="${sub ? 106 : 96}" width="120" height="16" rx="4" fill="#1c2733"/><rect x="12" y="${sub ? 106 : 96}" width="${(120 * Math.max(0, Math.min(1, face.ratio))).toFixed(1)}" height="16" rx="4" fill="${accent}"/>`;
    }
    if (style === 'tape' && Number.isFinite(face.number)) {
      return main(28, 72) + tape(face.number, /°$/.test(String(face.text ?? '')), accent);
    }
    if (style === 'graph' && history && history.length > 1) {
      const low = Math.min(...history), high = Math.max(...history), span = high - low || 1;
      const points = history.map((v, i) => `${(12 + 120 * i / (history.length - 1)).toFixed(1)},${(128 - 44 * (v - low) / span).toFixed(1)}`).join(' ');
      return main(26, 66) + `<polyline points="${points}" fill="none" stroke="${accent}" stroke-width="2.5" stroke-linejoin="round"/>`;
    }
    // number, text, or a styled gauge with no scale to draw.
    if (!sub) return main(text.length > 8 ? 30 : 40, 92);
    return main(32, 82) + second(112);
  }
  function renderLive(options) {
    const face = options.face, status = options.status || 'offline';
    const base = colorOf(options.color || face?.color || '#6fd3e8');
    const accent = status !== 'live' ? '#6d8296' : LEVEL[face?.level] || base;
    const title = String(options.label || face?.title || String(options.title || '').toUpperCase());
    let body;
    if (status === 'offline') body = line('OFFLINE', face?.sub ? 80 : 86, 24, '#6d8296') + (face?.sub ? line(face.sub, 108, fit(face.sub, 124, 14, 10), '#a9bccf', 600) : '');
    else if (!face) body = line('—', 92, 40, '#6d8296');
    else body = `<g opacity="${status === 'stale' ? .45 : 1}">${liveBody(face, options.style, accent, options.history, status === 'live' ? base : accent, status, options.blink)}</g>`
      + (status === 'stale' ? `<rect x="44" y="118" width="56" height="18" rx="4" fill="#3a4a5c"/>` + line('STALE', 132, 12, '#e8f4ff') : '');
    // Critical pulses (1.3.58): the border beats in red with the blink, so a
    // reading that needs the pilot now is seen out of the corner of an eye.
    const flash = options.flash && FLASH[options.flash.kind] ? options.flash : null;
    const pulse = status === 'live' && face?.level === 'critical' && options.blink !== false ? LEVEL.critical : null;
    return svg(frame(accent, options.pressed, false, flash ? FLASH[flash.kind] : pulse)
      + (options.dead && status === 'live' ? `<rect x="2" y="2" width="140" height="140" rx="10" fill="#ff3b30" fill-opacity="${options.blink === false ? .12 : .24}"/>` : '')
      + sink(options.pressed, line(title, 26, fit(title, 120, 15, 10), '#a9bccf', 700) + body + band(flash)),
      title + ' · ' + (status === 'live' ? (face?.text ?? '—') : status) + (face?.sub ? ' · ' + face.sub : ''));
  }
  globalThis.QWDeckArt = Object.freeze({ icons, classify, prettyKey, renderKey, renderFolder, renderLive,
    svgDataUrl: source => 'data:image/svg+xml;charset=utf8,' + encodeURIComponent(source) });
})();
