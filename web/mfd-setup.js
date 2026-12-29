'use strict';
// The markup first, before anything below holds a reference into it.
if (typeof txDocument === 'function') txDocument(document.body);
const say = QwMfd.say;
const setupElement = id => document.getElementById(id);
const host = window.chrome?.webview;
let monitors = [{ id: 'example', x: 0, y: 0, width: 1920, height: 1080, primary: true }];
let layout = { enabled: false, blackout: true, brightness: 1, textScale: 1, sleepAfterMinutes: 0, follow: 'right', followSwitch: ['fight', 'quantum'], buttons: null, panels: [
  { id: 'left', monitor: 'example', x: 360, y: 280, width: 480, height: 480, cougar: 1 },
  { id: 'right', monitor: 'example', x: 960, y: 280, width: 480, height: 480, cougar: 2 }
] };
let selected = 0, transform, dragging, previewing = false, savedLayout = null, dirty = false;
const desktop = setupElement('desktop');
const selectedPanel = () => layout.panels[selected];
function send(type) { host?.postMessage({ type, layout }); }
function status(text, error = false) { setupElement('status').textContent = text; setupElement('status').classList.toggle('error', error); }
function snapshot(value) { return JSON.parse(JSON.stringify(value)); }
// Preview applies changes immediately, so compare against the host-supplied layout to make drafts visible.
function syncDirty() {
  if (!savedLayout) return;
  const next = JSON.stringify(layout) !== JSON.stringify(savedLayout);
  if (next === dirty) return;
  dirty = next;
  setupElement('save-state').hidden = !dirty;
  setupElement('save').textContent = dirty ? say('Save layout · unsaved') : say('Save layout');
  host?.postMessage({ type: 'dirty', dirty });
}
function changedStatus() { status(say('Changes are in preview only. Save layout to keep them.')); }
/* Coalesced to one send a frame. A drag raises pointermove far faster than a
   window can be moved, and each message crosses into the host, repositions two
   displays and recuts a full-screen backdrop; sending them all would queue up
   work the pilot has already dragged past. */
let previewQueued = false;
function pushPreview() {
  if (previewQueued || !previewing) return;
  previewQueued = true;
  requestAnimationFrame(() => { previewQueued = false; if (previewing) send('preview'); });
}
function changed() { syncDirty(); changedStatus(); draw(); pushPreview(); }
function fillEditor() {
  const panel = selectedPanel();
  setupElement('selected-title').textContent = panel.id === 'left' ? say('Left MFD') : say('Right MFD');
  const monitor = setupElement('monitor'); monitor.replaceChildren();
  for (const [i, m] of monitors.entries()) monitor.add(new Option(say('Monitor {number} · {width} × {height}', { number: i + 1, width: m.width, height: m.height }), m.id));
  if (!monitors.some(m => m.id === panel.monitor)) monitor.add(new Option(say('Disconnected monitor'), panel.monitor));
  monitor.value = panel.monitor;
  setupElement('placement-note').textContent = monitors.some(m => m.id === panel.monitor)
    ? say('This rectangle represents the visible screen opening, including the edge labels.')
    : say('This MFD stays hidden until its monitor returns or you choose another monitor.');
  for (const key of ['x', 'y', 'width', 'height', 'cougar']) setupElement(key).value = panel[key];
  // Blank is the default, and the placeholder says what the default comes to
  // on this panel, so a pilot nudging one side knows where they started.
  for (const edge of ['left', 'right', 'top', 'bottom']) {
    const field = setupElement('inset-' + edge);
    field.value = panel.inset?.[edge] ?? '';
    field.placeholder = QwMfd.defaultInset(panel, edge);
  }
  setupElement('enabled').checked = layout.enabled;
  setupElement('blackout').checked = layout.blackout !== false;
  showScreen();
  setupElement('separate').disabled = monitors.length < 2;
}
function draw() {
  if (!monitors.length) return;
  const bounds = QwMfd.extent(monitors), margin = 24;
  const scale = Math.min((desktop.clientWidth - margin * 2) / bounds.width, (desktop.clientHeight - margin * 2) / bounds.height);
  transform = { scale, x: (desktop.clientWidth - bounds.width * scale) / 2 - bounds.x * scale,
    y: (desktop.clientHeight - bounds.height * scale) / 2 - bounds.y * scale };
  desktop.replaceChildren();
  const place = (el, x, y, width, height) => Object.assign(el.style, {
    left: (transform.x + x * scale) + 'px', top: (transform.y + y * scale) + 'px',
    width: width * scale + 'px', height: height * scale + 'px' });
  monitors.forEach((m, i) => {
    // A monitor showing a panel is drawn the way it will look: black, with
    // the openings the only thing on it. The switch below explains itself.
    const dark = layout.blackout !== false && layout.panels.some(p => p.monitor === m.id);
    const node = document.createElement('div');
    // Without the desktop app there is nothing to detect, and the stand-in is
    // drawn as one: an example that looked like a detected monitor read as
    // "Quantum Wake can only see one of my three".
    node.className = ['monitor', dark ? 'blacked' : '', host ? '' : 'example'].filter(Boolean).join(' ');
    const label = document.createElement('span');
    label.textContent = host
      ? `${i + 1} · ${m.width} × ${m.height}${m.primary ? ` · ${say('primary')}` : ''}`
      : say('Example only · {width} × {height} · not one of your monitors', { width: m.width, height: m.height });
    node.append(label); place(node, m.x, m.y, m.width, m.height); desktop.append(node);
  });
  layout.panels.forEach((p, i) => {
    const monitor = monitors.find(m => m.id === p.monitor); if (!monitor) return;
    const node = document.createElement('button'); node.className = `mfd-area ${p.id}${selected === i ? ' selected' : ''}`;
    node.dataset.panel = i; node.textContent = `${say(p.id === 'left' ? 'LEFT' : 'RIGHT')} · ${p.cougar}`;
    node.setAttribute('aria-label', p.id === 'left' ? say('Left MFD. Drag to move; use the corner to resize.') : say('Right MFD. Drag to move; use the corner to resize.'));
    const resize = document.createElement('span'); resize.className = 'resize'; node.append(resize);
    place(node, monitor.x + p.x, monitor.y + p.y, p.width, p.height); desktop.append(node);
  });
  fillEditor();
}
desktop.addEventListener('pointerdown', event => {
  const node = event.target.closest('[data-panel]'); if (!node || event.button !== 0) return;
  selected = Number(node.dataset.panel);
  const p = selectedPanel(), m = monitors.find(m => m.id === p.monitor);
  dragging = { pointer: event.pointerId, x: event.clientX, y: event.clientY, original: { ...p }, monitor: m,
    resize: event.target.classList.contains('resize') };
  desktop.setPointerCapture(event.pointerId); event.preventDefault(); draw();
});
desktop.addEventListener('pointermove', event => {
  if (!dragging || event.pointerId !== dragging.pointer) return;
  const d = dragging, dx = (event.clientX - d.x) / transform.scale, dy = (event.clientY - d.y) / transform.scale;
  layout.panels[selected] = d.resize
    ? QwMfd.fit({ ...d.original, width: d.original.width + dx, height: d.original.height + dy }, d.monitor)
    : QwMfd.move(layout.panels[selected], d.monitor.x + d.original.x + dx, d.monitor.y + d.original.y + dy, monitors);
  // Under the hand, not on release. Aligning a frame is a matter of a few
  // pixels, and a preview that only catches up when you let go means dropping
  // it, looking up, and starting again.
  draw(); pushPreview();
});
function endDrag(event) {
  if (!dragging || event.pointerId !== dragging.pointer) return;
  dragging = null;
  if (desktop.hasPointerCapture(event.pointerId)) desktop.releasePointerCapture(event.pointerId);
  changed(); desktop.querySelector(`[data-panel="${selected}"]`)?.focus();
}
desktop.addEventListener('pointerup', endDrag);
desktop.addEventListener('pointercancel', endDrag);
desktop.addEventListener('focusin', event => {
  const node = event.target.closest('[data-panel]'); if (!node) return;
  selected = Number(node.dataset.panel);
  desktop.querySelectorAll('[data-panel]').forEach(el => el.classList.toggle('selected', Number(el.dataset.panel) === selected));
  fillEditor();
});
desktop.addEventListener('keydown', event => {
  const node = event.target.closest('[data-panel]'); if (!node) return;
  selected = Number(node.dataset.panel);
  const delta = { ArrowLeft: [-1,0], ArrowRight: [1,0], ArrowUp: [0,-1], ArrowDown: [0,1] }[event.key];
  if (!delta) return;
  event.preventDefault(); const p = selectedPanel(), m = monitors.find(m => m.id === p.monitor), step = event.shiftKey ? 10 : 1;
  layout.panels[selected] = QwMfd.fit({ ...p, x: p.x + delta[0] * step, y: p.y + delta[1] * step }, m);
  changed(); desktop.querySelector(`[data-panel="${selected}"]`)?.focus();
});
setupElement('monitor').onchange = event => {
  layout.panels[selected] = QwMfd.fit({ ...selectedPanel(), monitor: event.target.value }, monitors.find(m => m.id === event.target.value)); changed();
};
for (const key of ['x', 'y', 'width', 'height']) setupElement(key).onchange = event => {
  const p = selectedPanel(); layout.panels[selected] = QwMfd.fit({ ...p, [key]: Number(event.target.value) }, monitors.find(m => m.id === p.monitor)); changed();
};
for (const edge of ['left', 'right', 'top', 'bottom']) setupElement('inset-' + edge).onchange = event => {
  const p = selectedPanel(), value = event.target.value.trim();
  const inset = { ...(p.inset || {}), [edge]: value === '' ? null : Number(value) };
  layout.panels[selected] = QwMfd.fit({ ...p, inset }, monitors.find(m => m.id === p.monitor)); changed();
};
for (let n = 1; n <= 8; n++) setupElement('cougar').add(new Option('F16 MFD ' + n, n));
setupElement('cougar').onchange = event => { selectedPanel().cougar = Number(event.target.value); changed(); };
setupElement('enabled').onchange = event => { layout.enabled = event.target.checked; changed(); };
setupElement('blackout').onchange = event => { layout.blackout = event.target.checked; changed(); };
/* Percentages on the text slider, fractions in the file: a pilot reads 70%, and
   the display multiplies by .7. Brightness is four numbered levels instead,
   because a button on the frame has to be able to land on every one of them. */
function showScreen() {
  const level = QwMfd.brightnessLevel(layout.brightness ?? 1), text = Math.round((layout.textScale ?? 1) * 100);
  setupElement('brightness').value = level;
  setupElement('brightness-value').textContent =
    level + ' · ' + Math.round(QwMfd.brightnessAt(level) * 100) + '%';
  setupElement('text-scale').value = text;
  setupElement('sleep-after').value = String(layout.sleepAfterMinutes || 0);
  setupElement('follow').value = ['left', 'off'].includes(layout.follow) ? layout.follow : 'right';
  const ticks = QwMfd.followSwitches(layout.followSwitch);
  for (const box of setupElement('follow-switch').querySelectorAll('input')) {
    box.checked = ticks.includes(box.value);
    box.disabled = layout.follow === 'off';
  }
  setupElement('text-scale-value').textContent = text + '%';
}
setupElement('sleep-after').onchange = event => {
  layout.sleepAfterMinutes = Number(event.target.value) || 0;
  syncDirty();
  if (previewing) send('preview');
  status(layout.sleepAfterMinutes
    ? say('Frames dim after {minutes} idle minutes. Save to keep it.', { minutes: layout.sleepAfterMinutes })
    : say('Frames stay at full brightness. Save to keep it.'));
};
setupElement('follow').onchange = event => {
  layout.follow = event.target.value;
  syncDirty();
  if (previewing) send('preview');
  status(layout.follow === 'off'
    ? say('Neither frame changes page on its own. Save to keep it.')
    : say('The {side} frame follows the action. Save to keep it.', { side: layout.follow === 'left' ? say('left') : say('right') }));
  showScreen();
};
/* What the frame did with those ticks (1.2.141), from the record each frame
   keeps (MfdFollowLog): the week, or the month when the week is empty. A
   setup that turns the page and is pressed away from straight after is a
   tick to take off; this is where that shows. */
async function showFollowRecord() {
  const line = setupElement('follow-record');
  if (!line) return;
  try {
    const response = await fetch('/api/mfd/follow-log', { signal: AbortSignal.timeout(8000) });
    if (!response.ok) return;
    const record = await response.json();
    const text = QwMfd.followRecordText(record.week) || QwMfd.followRecordText(record.month);
    line.textContent = text || '';
    line.hidden = !text;
  } catch { /* the record is a footnote; setup works without it */ }
}
showFollowRecord();
/* Which reasons turn the page (1.2.123); the fight alone by default. */
setupElement('follow-switch').onchange = () => {
  layout.followSwitch = [...setupElement('follow-switch').querySelectorAll('input')].filter(b => b.checked).map(b => b.value);
  syncDirty();
  if (previewing) send('preview');
  status(layout.followSwitch.length
    ? say('The frame turns the page by itself for: {reasons}. Save to keep it.', { reasons: layout.followSwitch.join(', ') })
    : say('The frame never turns the page by itself; it lights the button instead. Save to keep it.'));
};
setupElement('text-scale').oninput = event => {
  layout.textScale = Number(event.target.value) / 100;
  syncDirty();
  showScreen();
  // Under the hand, like a drag: the preview is what you are judging it by.
  pushPreview();
};
setupElement('brightness').oninput = event => {
  layout.brightness = QwMfd.brightnessAt(Number(event.target.value));
  syncDirty();
  showScreen();
  pushPreview();
};
setupElement('swap').onclick = () => { [layout.panels[0].cougar, layout.panels[1].cougar] = [layout.panels[1].cougar, layout.panels[0].cougar]; changed(); };
setupElement('together').onclick = () => {
  const m = monitors.find(m => m.id === selectedPanel().monitor) || monitors[0];
  const size = Math.min(480, Math.floor(m.width / 2), m.height);
  layout.panels = layout.panels.map((p, i) => QwMfd.fit({ ...p, monitor: m.id, x: i * size, y: 0, width: size, height: size }, m)); changed();
};
setupElement('separate').onclick = () => {
  if (monitors.length < 2) return;
  const first = monitors.find(m => m.id === selectedPanel().monitor) || monitors[0];
  const pair = [first, monitors.find(m => m.id !== first.id)];
  layout.panels = layout.panels.map((p, i) => QwMfd.fit({ ...p, monitor: pair[i].id, x: 0, y: 0 }, pair[i])); changed();
};
/* Rebuilt only when the whole profile changes, never on a single dropdown:
   redrawing the grid under the pilot's hand would take the focus off the row
   they were part-way through setting. */
/* The frame, not a list of dropdowns.
 *
 * Twenty-eight selects of thirty-six options each is a thousand entries in
 * front of somebody whose actual question is "what does THIS button do" - and
 * they are looking at the button while they ask it. So the editor is shaped
 * like the thing in their hands: press a button, its position lights up, and
 * one grouped list assigns it.
 *
 * The rockers get a row of their own below the frame, because which rocker
 * reports which number is the one thing no datasheet answers - the tester is
 * how you find out, and the row is where the answer lands.
 */
const edges = { top: [1, 2, 3, 4, 5], right: [6, 7, 8, 9, 10], bottom: [15, 14, 13, 12, 11], left: [20, 19, 18, 17, 16] };
const rockers = Array.from({ length: QwMfd.BUTTONS - QwMfd.OSBS }, (_, i) => QwMfd.OSBS + 1 + i);
let picked = 1;

/* Four kinds of thing were sharing one flat list: screens to open, menus to
   step into, the five positions that follow the screen, and plain controls. */
function optionGroups() {
  const menus = QwMfd.groups.map(g => g.id);
  const slots = QwMfd.commands.filter(c => /^menu-[1-5]$/.test(c.id)).map(c => c.id);
  const screens = QwMfd.pageIds.slice();
  const rest = QwMfd.commands.map(c => c.id)
    .filter(id => !menus.includes(id) && !slots.includes(id) && !screens.includes(id));
  return [
    [say('Menu positions · what the screen offers'), slots],
    [say('Open a screen directly'), screens],
    [say('Open a menu'), menus.concat(['home', 'back'])],
    [say('Controls'), rest.filter(id => id !== 'home' && id !== 'back')]
  ];
}

function assign(number, id) {
  const next = QwMfd.buttons(layout.buttons);
  // Cleared is kept as null, so a default added later never fills it (1.2.80).
  if (id) next[number] = id; else next[number] = null;
  layout.buttons = next;
  syncDirty();
  drawButtons();
  if (previewing) send('preview');
  status(say('Button {number}: {action}. Save to keep it.', { number: String(number).padStart(2, '0'), action: id ? labelOf(id) : say('unassigned') }));
}

/* A saved file is allowed to name a command this build has never heard of —
   that is how a profile survives going back a version — so nothing here may
   assume the lookup succeeds. Showing the raw name is the honest answer: it
   is what the frame will act on, and it is not this page's to quietly drop. */
// The command's label in the page language; an unknown one keeps its raw name.
const labelOf = id => { const label = QwMfd.commands.find(c => c.id === id)?.label; return label ? commandLabel(label) : id; };

/* A command's label as the setup page reads it. Most are fixed; the menu
   entries are "Menu · {title}" and the five slots "Menu position {n} · …". */
function commandLabel(label) {
  const menu = /^Menu · (.+)$/.exec(label);
  if (menu) return say('Menu · {title}', { title: say(menu[1]) });
  const slot = /^Menu position (\d) · follows the screen$/.exec(label);
  if (slot) return say('Menu position {number} · follows the screen', { number: slot[1] });
  return say(label);
}

function keycap(number, map) {
  const cell = document.createElement('button');
  cell.type = 'button';
  cell.id = 'bind-' + number;
  cell.className = 'key' + (number === picked ? ' picked' : '') + (map[number] ? '' : ' empty');
  cell.onclick = () => { picked = number; drawButtons(); };
  const n = document.createElement('small'); n.textContent = String(number).padStart(2, '0');
  const what = document.createElement('span');
  // A caption this build has no word for still has a binding, so the cap
  // must not read as blank - blank here means nothing is bound.
  what.textContent = QwMfd.caption(map[number], true) || (map[number] ? '?' : '—');
  cell.append(n, what);
  cell.title = map[number]
    ? say('Cougar button {number}: {caption}', { number, caption: labelOf(map[number]) })
    : say('Cougar button {number}: unassigned', { number });
  return cell;
}

function drawButtons() {
  const map = QwMfd.buttons(layout.buttons);
  const panel = setupElement('buttons');
  panel.replaceChildren();

  const frame = document.createElement('div'); frame.className = 'cougar';
  for (const [side, numbers] of Object.entries(edges)) {
    const row = document.createElement('div'); row.className = 'side ' + side;
    for (const number of numbers) row.append(keycap(number, map));
    frame.append(row);
  }
  const face = document.createElement('div'); face.className = 'face';
  face.textContent = 'MFD';
  frame.append(face);

  const rockerTitle = document.createElement('div'); rockerTitle.className = 'group';
  rockerTitle.textContent = say('ROCKERS {first}–{last}', { first: rockers[0], last: rockers[rockers.length - 1] });
  const rockerHint = document.createElement('p'); rockerHint.className = 'hint muted';
  rockerHint.textContent = say('Which rocker reports which number is not something a datasheet answers. Press one and its number lights up here.');
  const rockerRow = document.createElement('div'); rockerRow.className = 'rockers';
  for (const number of rockers) rockerRow.append(keycap(number, map));

  const editor = document.createElement('div'); editor.className = 'assign';
  const label = document.createElement('label');
  label.append(say('Button {number} does', { number: String(picked).padStart(2, '0') }));
  const select = document.createElement('select'); select.className = 'select';
  select.add(new Option(say('Nothing'), ''));
  for (const [title, ids] of optionGroups()) {
    const set = document.createElement('optgroup'); set.label = title;
    for (const id of ids) {
      const command = QwMfd.commands.find(c => c.id === id);
      if (command) set.append(new Option(commandLabel(command.label), command.id));
    }
    select.append(set);
  }
  // An unknown binding needs an entry of its own, or selecting it back would be
  // impossible and the blank would read as 'unassigned' when it is not.
  const current = map[picked] || '';
  if (current && !Array.from(select.options).some(o => o.value === current)) {
    select.append(new Option(say('{command} (from a newer version)', { command: current }), current));
  }
  select.value = current;
  select.onchange = () => assign(picked, select.value);
  label.append(select);
  editor.append(label);

  panel.append(frame, editor, rockerTitle, rockerHint, rockerRow);
}
setupElement('restore').onclick = () => {
  layout.buttons = null;
  syncDirty();
  drawButtons();
  if (previewing) send('preview');
  status(say('Shipped button profile restored. Save to keep it.'));
};
setupElement('preview').onclick = () => { previewing = true; send('preview'); };
setupElement('stop-preview').onclick = () => { previewing = false; send('stopPreview'); status(dirty ? say('Preview stopped. Unsaved changes remain; save them or close and discard.') : say('Preview stopped. Saved placement restored.')); };
/* Saving keeps the preview running. Turning it off here was the bug that made
   the whole editor feel dead: after one save nothing else reached the displays,
   so every later change needed another save to be seen at all. Saving writes
   the file; it is not a reason to stop looking at the thing. */
setupElement('save').onclick = () => send('save');
function showDevices(devices) {
  setupElement('devices').textContent = devices.length ? devices.map(n => 'F16 MFD ' + n).join(' · ') : say('No default Cougar devices detected. Check the driver and USB connection.');
  if (new Set(devices).size !== devices.length) setupElement('devices').textContent += ` · ${say('Duplicate numbers: input is paused for those devices.')}`;
}
host?.addEventListener('message', ({ data }) => {
  if (data.type === 'setup') {
    monitors = data.monitors; layout = data.layout; savedLayout = snapshot(layout); previewing = false; dirty = false;
    setupElement('save-state').hidden = true;
    setupElement('save').textContent = say('Save layout');
    showDevices(data.devices); drawButtons(); draw();
  }
  if (data.type === 'monitors') {
    monitors = data.monitors;
    layout.panels = layout.panels.map(p => QwMfd.fit(p, monitors.find(m => m.id === p.monitor)));
    draw(); status(say('Monitor layout changed. Check placement before saving.'));
  }
  if (data.type === 'devices') showDevices(data.devices);
  if (data.type === 'button') {
    setupElement('button-test').textContent = `F16 MFD ${data.cougar} → BUTTON ${String(data.button).padStart(2, '0')}`;
    // The only way to find out which rocker is which: press it and watch its
    // row light up, then bind the number that answered.
    if (data.button >= 1 && data.button <= QwMfd.BUTTONS) { picked = data.button; drawButtons(); }
    for (const lit of document.querySelectorAll('.key.hit')) lit.classList.remove('hit');
    setupElement('bind-' + data.button)?.classList.add('hit');
  }
  if (data.type === 'result') {
    if (data.ok && data.saved) {
      savedLayout = snapshot(layout);
      dirty = false;
      setupElement('save-state').hidden = true;
      setupElement('save').textContent = say('Save layout');
    }
    status(say(data.message), !data.ok);
  }
});
if (!host) {
  setupElement('host-note').hidden = false;
  for (const id of ['save', 'preview', 'stop-preview', 'enabled', 'blackout', 'sleep-after']) setupElement(id).disabled = true;
  setupElement('devices').textContent = say('USB input is available in the desktop app.');
  // "Your monitors" over a single invented rectangle reads as a detection that
  // found one monitor, which is the wrong thing to be told when you have three.
  setupElement('monitors-title').replaceChildren(say('Example layout'));
  const aside = document.createElement('span');
  aside.textContent = say('Your own monitors are only detected in the desktop app');
  setupElement('monitors-title').append(aside);
}
new ResizeObserver(draw).observe(desktop);
drawButtons();
draw();


/* Who runs the Cougar buttons (1.2.81, a switch since 1.2.104). The game
   reads the Cougars as joysticks, and a binding there makes one press do two
   things: Home on the left frame also cycled the master mode on this install,
   so the pages leave such a button alone. Handing the buttons to Quantum Wake
   moves each of those game actions to the keyboard - the key it already has,
   or a free chord - and the app presses them; the server keeps what it took,
   so the other half gives them back to Star Citizen where they were. The lit
   half is read from the live profile, never from the last click. Either way
   waits for a second click: it changes the pilot's own keybindings, and the
   server keeps a backup and will not write the profile of a game that is
   running (it hands over an import file instead). */
let cougarPlan = null, cougarWant = null;
const cougarWhere = m => say('MFD {cougar} · button {button}', { cougar: m.cougar, button: String(m.button).padStart(2, '0') });
function cougarLines(entries) {
  setupElement('cougar-game-list').replaceChildren(...entries.map(([text, error]) => {
    const item = document.createElement('li');
    item.textContent = text;
    if (error) item.classList.add('error');
    return item;
  }));
}
function showCougars() {
  if (!cougarPlan) return;
  const moves = cougarPlan.moves || [], back = cougarPlan.giveBack || [], unplugged = cougarPlan.unplugged || [];
  const runs = cougarPlan.runs === 'game' ? 'game' : 'app';
  /* An import file the game has yet to load (1.2.109): the lit half stays the
     profile's, which is still true, and the other half says it is on its way,
     so a Confirm made with the game open does not look like a lost click. */
  const pending = !cougarWant && cougarPlan.pending && cougarPlan.pending.to !== runs ? cougarPlan.pending : null;
  for (const who of ['app', 'game']) {
    const half = setupElement('cougar-runs-' + who);
    half.setAttribute('aria-checked', String(who === runs));
    half.classList.toggle('armed', who === cougarWant);
    half.classList.toggle('pending', !!pending && who === pending.to);
  }
  const view = cougarWant || runs;
  const lines = [];
  let state;
  if (view === 'game' && runs === 'game' && !cougarWant) {
    const buttons = new Set(moves.map(m => `${m.cougar}/${m.button}`)).size;
    state = say('Star Citizen has {count} actions on {buttons} Cougar buttons, so a press on one does both and the pages leave it alone. Handed to Quantum Wake, each action moves to a keyboard key and the app presses it:', { count: moves.length, buttons });
  } else if (view === 'app' && cougarWant) {
    state = say('Each of these moves to a keyboard key, and the button becomes the frames\' alone:');
  } else if (view === 'game') {
    state = say('These go back on the Cougars where they were. The keyboard keys they were given stay as well:');
  } else {
    state = back.length || unplugged.length
      ? say('Quantum Wake runs every Cougar button. Star Citizen had {count} actions on them, now on the keyboard. Choose Star Citizen to put them back:', { count: back.length + unplugged.length })
      : say('Quantum Wake runs every Cougar button: Star Citizen has nothing bound on them.');
  }
  if (view === 'app' && (cougarWant || runs === 'game')) {
    for (const m of moves) {
      const to = m.lost ? say('no free key: it would be left unbound')
        : m.newKey ? say('new key {key}', { key: m.key }) : say('keeps {key}', { key: m.key });
      lines.push([`${cougarWhere(m)} · ${m.label} → ${to}`, m.lost]);
    }
  } else if (view === 'game' && runs === 'game' && !cougarWant) {
    for (const m of moves) lines.push([`${cougarWhere(m)} · ${m.label} → ${m.lost ? say('no free key') : m.key}`, m.lost]);
  } else {
    for (const m of back) lines.push([`${cougarWhere(m)} · ${m.label}`, false]);
    for (const m of unplugged) lines.push([`${cougarWhere(m)} · ${m.label} · ${say('that Cougar was unplugged when the game last saved, so this one waits')}`, true]);
  }
  if (pending) {
    const who = pending.to === 'app' ? say('Quantum Wake') : say('Star Citizen');
    state = say('Waiting for Star Citizen to load the change to {who}. The game was running, so it was saved as an import file rather than written to your keybindings: type {command} in the game console or load it from the keybinding screen in the game, or close the game and confirm again to write it directly. Until then Star Citizen keeps the buttons as listed:',
      { who, command: pending.command });
  }
  setupElement('cougar-game-state').textContent = state;
  cougarLines(lines);
  const go = setupElement('cougar-free');
  go.hidden = !cougarWant;
  const importOnly = !!cougarPlan.gameRunning;
  go.textContent = cougarWant === 'app'
    ? (importOnly ? say('Confirm: save an import file for Quantum Wake') : say('Confirm: Quantum Wake runs them'))
    : (importOnly ? say('Confirm: save an import file for Star Citizen') : say('Confirm: give them back to Star Citizen'));
  setupElement('cougar-free-note').textContent = !cougarWant ? ''
    : importOnly ? say('Star Citizen is running, so your keybindings cannot be written now: this saves an import file you load from the game console. Close the game first to have it take effect straight away. Your keybinding profile is backed up first.')
    : say('Your keybinding profile is backed up first.');
}
async function loadCougarPlan() {
  const block = setupElement('cougar-game');
  if (!block) return;
  try {
    const response = await fetch('/api/mfd/free-cougars');
    if (!response.ok) throw new Error(String(response.status));
    cougarPlan = await response.json();
  } catch {
    block.hidden = true;
    return;
  }
  // Nothing either way - no game binding on them and nothing to give back -
  // is a switch with no choice in it, so the card stays away.
  block.hidden = !(cougarPlan.moves || []).length && !(cougarPlan.giveBack || []).length && !(cougarPlan.unplugged || []).length;
  cougarWant = null;
  showCougars();
}
function pickCougarRunner(who) {
  if (!cougarPlan) return;
  // A half only arms when it would change something: Quantum Wake while the
  // game has a binding on them, Star Citizen while something can go back.
  const has = who === 'app' ? (cougarPlan.moves || []).length : (cougarPlan.giveBack || []).length;
  cougarWant = has && cougarWant !== who ? who : null;
  showCougars();
}
async function freeCougars() {
  if (!cougarWant) return;
  const to = cougarWant;
  cougarWant = null;
  setupElement('cougar-free').disabled = true;
  try {
    const response = await fetch('/api/mfd/cougars', { method: 'POST', headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ to }) });
    const result = await response.json();
    if (!response.ok) { status(result.message || say('The keybindings could not be changed.'), true); return; }
    const who = to === 'app' ? say('Quantum Wake runs the Cougar buttons') : say('Star Citizen runs the Cougar buttons again');
    status(result.how === 'live'
      ? say('{who}. Star Citizen reads the change when it next starts. Your keybindings as they were are kept in the app under Controls, Backups.', { who })
      : result.how ? say('Saved as an import file: type {command} in the game console to load it. Your keybindings as they were are kept in the app under Controls, Backups.', { command: result.command || 'pp_rebindkeys' })
      : say('Nothing to change.'));
  } catch {
    status(say('The app did not answer.'), true);
  } finally {
    setupElement('cougar-free').disabled = false;
    // The profile is read again when the game's file changes, a moment after
    // the write, so look twice rather than show the old state as the answer.
    await loadCougarPlan();
    setTimeout(loadCougarPlan, 2000);
  }
}
setupElement('cougar-free')?.addEventListener('click', freeCougars);
setupElement('cougar-runs-app')?.addEventListener('click', () => pickCougarRunner('app'));
setupElement('cougar-runs-game')?.addEventListener('click', () => pickCougarRunner('game'));
loadCougarPlan();

/* Ship functions with no key (1.2.83). FLIGHT and POWER press the game's own
   keys, and some switches - G-safe, ESP, the speed limiter, proximity assist
   on a default profile - have none. This finds a free chord for each, all at
   once so no two share one, and binds them on a second click: it changes the
   pilot's keybindings, so it waits for a yes given here rather than for a
   press in flight. */
let freeKeysPlan = null, freeKeysArmed = false;
async function loadFreeKeys() {
  const block = setupElement('free-keys');
  if (!block) return;
  try {
    const response = await fetch('/api/mfd/free-keys?ids=' + encodeURIComponent(QwMfd.pageGameActions().join(',')));
    if (!response.ok) throw new Error(String(response.status));
    freeKeysPlan = await response.json();
  } catch {
    block.hidden = true;
    return;
  }
  const moves = freeKeysPlan.moves || [], waiting = freeKeysPlan.waiting || [];
  const unkeyed = moves.filter(m => !m.also), shared = moves.filter(m => m.also);
  block.hidden = !moves.length && !waiting.length;
  if (block.hidden) return;
  // A key given while the game ran waits in an import file until the game
  // loads it, and is said so rather than offered again (1.2.143); a key the
  // app gave out twice gets one of its actions moved.
  const lines = [];
  if (unkeyed.length) lines.push(say('{count} buttons on the FLIGHT and POWER pages have no key in Star Citizen, so pressing them does nothing yet.', { count: unkeyed.length }));
  if (shared.length) lines.push(say('{count} keys do two things in Star Citizen, so one press fires both.', { count: shared.length }));
  if (waiting.length) lines.push(say('Keys already given are waiting for Star Citizen to load them: type {command} in the game console.', { command: waiting[0].command }));
  setupElement('free-keys-state').textContent = lines.join(' ');
  const line = (text, error) => { const item = document.createElement('li'); item.textContent = text; if (error) item.classList.add('error'); return item; };
  setupElement('free-keys-list').replaceChildren(
    ...unkeyed.map(m => line(`${QwMfd.caption('game:' + m.id) || m.label} · ${m.label} → ${m.key ? say('new key {key}', { key: m.key }) : say('no free key left')}`, !m.key)),
    ...shared.map(m => line(`${m.label} · ${say('shares {also}', { also: m.also })} → ${m.key ? say('new key {key}', { key: m.key }) : say('no free key left')}`, !m.key)),
    ...waiting.map(w => line(`${QwMfd.caption('game:' + w.id) || w.label} · ${w.label} → ${say('{key}, waiting', { key: w.key })}`, false)));
  setupElement('free-keys-go').hidden = !moves.length;
  freeKeysArmed = false;
  setupElement('free-keys-go').textContent = say('Give them free keys');
  setupElement('free-keys-note').textContent = '';
}
async function giveFreeKeys() {
  if (!freeKeysPlan?.changes?.length) return;
  if (!freeKeysArmed) {
    freeKeysArmed = true;
    setupElement('free-keys-go').textContent = say('Confirm: change my keybindings');
    setupElement('free-keys-note').textContent = say('Your keybinding profile is backed up first.');
    return;
  }
  freeKeysArmed = false;
  setupElement('free-keys-go').disabled = true;
  try {
    const response = await fetch('/api/controls/bindings', { method: 'POST', headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ name: freeKeysPlan.name, changes: freeKeysPlan.changes }) });
    const result = await response.json();
    if (!response.ok) { status(result.message || say('The keybindings could not be changed.'), true); return; }
    status(result.how === 'live'
      ? say('Bound. Star Citizen reads the new keys when it next starts. Your keybindings as they were are kept in the app under Controls, Backups.')
      : say('Saved as an import file: type {command} in the game console to load it. Your keybindings as they were are kept in the app under Controls, Backups.', { command: result.command || 'pp_rebindkeys' }));
  } catch {
    status(say('The app did not answer.'), true);
  } finally {
    setupElement('free-keys-go').disabled = false;
    loadFreeKeys();
  }
}
setupElement('free-keys-go')?.addEventListener('click', giveFreeKeys);
loadFreeKeys();
