/* A DOM small enough to run web/app.js headlessly, and no smaller.
 *
 * The page is a single script against the browser's globals, so testing it at
 * all means providing those globals. This stub answers every selector with an
 * element rather than modelling the document: the assertions are about what the
 * code puts INTO the page - rows, classes, numbers, colours - not about how the
 * markup is nested, which index.html already decides.
 *
 * Anything the app cannot sensibly do without a browser (network, timers,
 * animation) is stubbed inert, so a test drives the app explicitly rather than
 * racing it.
 *
 * One thing it cannot answer: Jint settles an `await` by draining the job queue
 * where it stands, so a request is never *in flight* - the first caller's fetch
 * has already returned by the time the second one starts. Withholding a
 * response to arrange that hangs the engine rather than overlapping the
 * callers. Guards against two callers racing to fill the same thing are
 * therefore not testable here; assert the result, not the overlap. */

class ClassList {
  constructor() { this.set = new Set(); }
  add(...names) { names.forEach((n) => n && this.set.add(n)); }
  remove(...names) { names.forEach((n) => this.set.delete(n)); }
  contains(name) { return this.set.has(name); }
  toggle(name, on) {
    const wanted = on === undefined ? !this.set.has(name) : !!on;
    if (wanted) this.set.add(name); else this.set.delete(name);
    return wanted;
  }
  toString() { return [...this.set].join(' '); }
}

class El {
  constructor(tag, id) {
    this.tagName = String(tag || 'div').toLowerCase();
    this.id = id || '';
    this.children = [];
    this.attrs = {};
    this.dataset = {};
    // setProperty for the custom properties the MFD sets its text scale with.
    this.style = { setProperty(name, value) { this[name] = value; }, removeProperty(name) { delete this[name]; } };
    this.classList = new ClassList();
    this.listeners = {};
    this.own = '';
    this.value = '';
    this.title = '';
    this.checked = false;
    this.hidden = false;
    this.disabled = false;
    this.tabIndex = 0;

    /* A file input's picked files. Empty until a test puts one there, as an
       empty picker is in a browser. */
    this.files = [];
    this.parentElement = null;
  }

  get className() { return this.classList.toString(); }
  set className(value) {
    this.classList.set = new Set(String(value || '').split(' ').filter(Boolean));
  }

  get options() { return this.children.filter((c) => c.tagName === 'option'); }

  /* Elements only, so a text node does not make an "is this list already
     filled?" guard answer yes. The app leans on that guard. */
  get childElementCount() { return this.children.filter((c) => c instanceof El).length; }

  get selectedOptions() {
    const chosen = this.options.find((o) => o.value === this.value);
    return chosen ? [chosen] : this.options.slice(0, 1);
  }

  get selectedIndex() { return this.options.findIndex((o) => o.value === this.value); }
  set selectedIndex(index) {
    const option = this.options[index];
    if (option) this.value = option.value;
  }

  get textContent() {
    return this.own + this.children.map((c) => (c && c.textContent) || '').join('');
  }

  set textContent(value) {
    this.children = [];
    this.own = value === undefined || value === null ? '' : String(value);
  }

  /* Appending a node that already has a parent MOVES it, as a browser does.
     Pushing without detaching left the node in two places at once, so code
     that reorders by re-appending appeared to duplicate every card - a test
     failing about the stub rather than about the app. */
  /* A string is appended as text, as a browser's append does: a line built
     from a link and the words around it - append(link, ' · 3 SCU') - kept the
     link and silently lost the words, so a test read half a sentence. */
  append(...nodes) {
    for (let node of nodes) {
      if (typeof node === 'string' || typeof node === 'number') node = { textContent: String(node) };
      if (node instanceof El) {
        node.remove();
        node.parentElement = this;
      }
      this.children.push(node);
    }
  }

  /* The MFD redraws its readings wholesale rather than diffing them, which is
     what a four-row panel should do and what the dashboard never needed. */
  replaceChildren(...nodes) {
    for (const child of this.children) if (child instanceof El) child.parentElement = null;
    this.children = [];
    this.append(...nodes);
  }

  prepend(node) {
    if (typeof node === 'string' || typeof node === 'number') node = { textContent: String(node) };
    if (node instanceof El) {
      node.remove();
      node.parentElement = this;
    }
    this.children.unshift(node);
  }

  /* Swap this node for another in place. The Servers table edits a note by
     replacing the text with a box and the box with the text, and a stub that
     could only remove-and-append would put the box at the end of the cell. */
  replaceWith(node) {
    const parent = this.parentElement;
    if (!parent) return;
    const at = parent.children.indexOf(this);
    if (node instanceof El) {
      node.remove();
      node.parentElement = parent;
    }
    parent.children.splice(at, 1, node);
    this.parentElement = null;
  }
  remove() {
    const parent = this.parentElement;
    if (!parent) return;
    parent.children = parent.children.filter((c) => c !== this);
    this.parentElement = null;
  }

  /* Insert a sibling straight after this one. The tables that open a detail
     row do it this way rather than by rebuilding the body, so a stub without
     it fails on the app doing something entirely ordinary. */
  after(node) {
    const parent = this.parentElement;
    if (!parent) return;

    if (node instanceof El) {
      node.remove();
      node.parentElement = parent;
    }

    const at = parent.children.indexOf(this);
    parent.children.splice(at + 1, 0, node);
  }

  get nextElementSibling() {
    const parent = this.parentElement;
    if (!parent) return null;

    const at = parent.children.indexOf(this);
    return parent.children.slice(at + 1).find((c) => c instanceof El) ?? null;
  }

  /* The class attribute and the class list are one thing, which matters here:
     the map is SVG, and SVG elements are classed with setAttribute. */
  setAttribute(name, value) {
    this.attrs[name] = String(value);
    if (name === 'class') this.className = value;
  }

  getAttribute(name) {
    if (name === 'class') return this.className;
    return Object.prototype.hasOwnProperty.call(this.attrs, name) ? this.attrs[name] : null;
  }
  removeAttribute(name) { delete this.attrs[name]; }
  // The cockpit display hides SVG parts this way: on an SVG element the
  // hidden property does nothing in a browser, the attribute does.
  toggleAttribute(name, force) {
    const on = force === undefined ? !Object.prototype.hasOwnProperty.call(this.attrs, name) : Boolean(force);
    if (on) this.attrs[name] = ''; else delete this.attrs[name];
    if (name === 'hidden') this.hidden = on;
    return on;
  }
  addEventListener(type, handler) { (this.listeners[type] ||= []).push(handler); }
  removeEventListener() {}

  /* The parts of a panel are copies of one page, each with ids of its own in a
     shadow root (display-panel.js). Ids are made on demand there as they are
     in the document, and kept apart, which is the whole of what is tested. */
  cloneNode() { return new El(this.tagName, this.id); }
  attachShadow() {
    const root = new El('#shadow'), made = new Map();
    root.getElementById = (id) => {
      const found = root.descendants().find((n) => n.id === id) || made.get(id);
      if (found) return found;
      const el = new El('div', id);
      made.set(id, el);
      return el;
    };
    return root;
  }
  getBoundingClientRect() { return { left: 0, top: 0, width: 900, height: 700 }; }
  setPointerCapture() {}
  releasePointerCapture() {}
  scrollIntoView() {}
  focus() {}
  blur() {}

  /* A synthetic click, as the download path does to an anchor it never adds to
     the document. Recorded so a test can assert what would have been saved -
     there is no downloads folder here, and the assertion worth making is about
     the name and the href, not about the file system. */
  click() {
    if (this.tagName === 'a' && this.download) {
      globalThis.__downloads.push({ name: this.download, href: this.href });
    }
    this.fire('click');
  }
  closest() { return null; }
  matches() { return false; }

  /**
   * Fires a listener the app attached, as a click or change would.
   *
   * The last handler's return value comes back so a test can await an async
   * one: half these handlers are submit handlers that post and re-render, and
   * asserting before that settles tests the moment before the answer.
   */
  fire(type, event) {
    let last;
    for (const handler of this.listeners[type] || []) {
      // currentTarget as well as target: the page's handlers read it to reach
      // the button that was pressed - disabling it while the work runs - and
      // an event without it made every clickable control throw here rather
      // than do its job.
      last = handler(event || { target: this, currentTarget: this, preventDefault() {}, stopPropagation() {} });
    }
    return last;
  }

  /** Every element beneath this one, for assertions. */
  descendants() {
    const out = [];
    for (const child of this.children) {
      if (!(child instanceof El)) continue;
      out.push(child, ...child.descendants());
    }
    return out;
  }

  /** Elements below here carrying a class, in document order. */
  byClass(name) {
    return this.descendants().filter((n) => n.classList.contains(name));
  }

  querySelectorAll(selector) {
    if (typeof selector !== 'string') return [];
    if (selector.startsWith('.')) return this.byClass(selector.slice(1));

    // A bare tag name, for the tables the app reaches into: table.querySelector('tbody').
    if (/^[a-z]+$/.test(selector)) {
      return this.descendants().filter((n) => n.tagName === selector);
    }

    return [];
  }

  /* Conjures a missing tag the same way node() conjures a missing id, and for
     the same reason: the markup really does contain a tbody inside every table
     the app writes to, and a stub that returns null there fails where a browser
     would not - which is a test failing about the stub rather than the app. */
  querySelector(selector) {
    const found = this.querySelectorAll(selector)[0];
    if (found) return found;

    if (typeof selector === 'string' && /^(tbody|thead|tfoot)$/.test(selector)) {
      const made = new El(selector);
      this.append(made);
      return made;
    }

    return null;
  }
}

/* One element per selector, made on demand: the app asks for ids the tests do
   not care about, and a missing node would throw where the browser would not. */
const NODES = new Map();

function node(selector) {
  if (!NODES.has(selector)) {
    const el = new El(selector.includes('select') ? 'select' : 'div', selector.replace(/^#/, ''));
    NODES.set(selector, el);
  }

  return NODES.get(selector);
}

/** Selectors whose contents the app iterates, rather than merely writing to. */
const GROUPS = {
  'select.period': ['#map-window'],
  '#map-side button': ['#side-sell', '#side-buy'],
  '[data-stats-toggle]': ['#contracts-stats-toggle'],
  '#tabs button': ['#test-tab-now', '#test-tab-about', '#test-tab-fleet', '#test-tab-garage', '#test-tab-mining', '#test-tab-jobs', '#test-tab-itinerary', '#test-tab-armoury'],
  '.view': ['#view-now', '#view-about', '#view-help', '#view-data', '#view-fleet', '#view-garage', '#view-mining', '#view-jobs', '#view-itinerary'],
  '#tabs .tab-group': [],
  '#view-now .card[data-card]': [
    '#now-readings-card', '#now-briefing-card', '#now-feed-card',
    '#now-job-card', '#now-checklist-card', '#now-trip-card', '#trade-advice-card',
  ],
  // The grid's own cards, which the layouts (1.4.13) arrange.
  '#view-now .now-grid .card[data-card]': [
    '#now-readings-card', '#now-briefing-card', '#now-feed-card',
    '#now-job-card', '#now-checklist-card', '#now-trip-card', '#trade-advice-card',
  ],
  // The overlay layout sweeps the same cards by a looser selector, and the
  // console's parts with them (1.4.19).
  '#view-now [data-card]': [
    '#now-readings-card', '#now-briefing-card', '#now-feed-card',
    '#now-job-card', '#now-checklist-card', '#now-trip-card', '#trade-advice-card',
    '#now-contract-card', '#now-gauges-flight', '#console-status',
    '#now-tonight-card', '#now-money-card',
  ],
};

globalThis.__dom = {
  node,
  reset() {
    NODES.clear();
    globalThis.__fetch.routes = {};
    globalThis.__fetch.calls = [];
    globalThis.__fetch.unreachable = [];
    globalThis.__fetch.headers = {};
    globalThis.__fetch.failures = {};
    globalThis.__downloads = [];
  },
};

globalThis.Option = function Option(text, value) {
  const option = new El('option');
  option.textContent = text;
  option.value = value === undefined ? text : value;
  return option;
};

globalThis.document = {
  body: new El('body'),
  documentElement: new El('html'),
  createElement: (tag) => new El(tag),
  createElementNS: (ns, tag) => new El(tag),

  /* A text node is only ever read back through textContent, so it needs to be
     no more than something carrying one - and staying outside El is what keeps
     childElementCount counting elements. */
  createTextNode: (text) => ({ textContent: text === undefined || text === null ? '' : String(text) }),

  /* Kept, and fired only by a test: the Actions page follows a dragged key
     with pointermove and pointerup on the document, and a drop could not be
     tested at all while these went nowhere. */
  listeners: {},
  addEventListener(type, handler) { (this.listeners[type] ||= []).push(handler); },
  fire(type, event) {
    let last;
    for (const handler of this.listeners[type] || []) last = handler(event);
    return last;
  },
  removeEventListener() {},

  /* The dashboard reaches for everything through querySelector, so this was
     never needed until the MFD panel came under the same harness - it addresses
     its twenty buttons and its readings by id. */
  getElementById(id) { return node('#' + id); },

  querySelector(selector) {
    const group = GROUPS[selector];
    return group ? node(group[0]) : node(selector);
  },

  querySelectorAll(selector) {
    const group = GROUPS[selector];
    if (group) return group.map(node);

    // Everything else the app sweeps over is markup this stub does not model.
    return [];
  },
};

node('#contracts-stats-toggle').dataset.statsToggle = 'contracts';

node('#test-tab-now').dataset.view = 'now';
node('#test-tab-about').dataset.view = 'about';

/* A third tab, so opening a view can be tested and not only the renderer it
   calls. The Fleet page's two screenshot sections were written, documented and
   covered by tests that called their renderer directly - and nothing else
   called it at all, so no pilot ever saw either. showView gives up when no tab
   carries the name, which is why the view has to be reachable here. */
node('#test-tab-fleet').dataset.view = 'fleet';

/* And the Garage, so that the Hangar and Fleet cards' button can be seen to
   land there rather than only to set the class it will show. */
node('#test-tab-garage').dataset.view = 'garage';
node('#test-tab-mining').dataset.view = 'mining';
node('#test-tab-jobs').dataset.view = 'jobs';

/* The Itinerary page renders on entry, so the map panel's button can be seen
   to land there rather than only to set the plan it should open. */
node('#test-tab-itinerary').dataset.view = 'itinerary';

/* The Armoury, so a saved kit's gun can be seen to open there with its
   attachments on, rather than only to set the gun it should open. */
node('#test-tab-armoury').dataset.view = 'armoury';

node('#side-sell').dataset.side = 'sell';
node('#side-buy').dataset.side = 'buy';

for (const [selector, card] of [
  ['#now-readings-card', 'readings'], ['#now-briefing-card', 'briefing'],
  ['#now-feed-card', 'feed'],
  ['#now-job-card', 'job'], ['#now-checklist-card', 'checklist'], ['#now-trip-card', 'trip'], ['#trade-advice-card', 'trade'],
]) node(selector).dataset.card = card;
// As index.html marks them: the gauges by their group, the lights as the console's.
node('#now-contract-card').dataset.card = 'contract';
node('#now-gauges-flight').dataset.card = 'gauges-flight';
node('#now-gauges-flight').dataset.overlay = 'gauges';
node('#console-status').dataset.card = 'lamps';
node('#console-status').dataset.overlay = 'console';
node('#now-tonight-card').dataset.card = 'tonight';
node('#now-money-card').dataset.card = 'money';

/* Network: a routing table the test fills in, and a record of what was asked. */
globalThis.__fetch = { routes: {}, calls: [], unreachable: [], headers: {}, failures: {} };

globalThis.fetch = (url, options) => {
  globalThis.__fetch.calls.push({ url, method: (options && options.method) || 'GET', body: options && options.body, headers: options && options.headers });

  // A dropped connection rejects rather than answering with a status, and the
  // app's error paths are reached only by that shape - not by a 404.
  if (globalThis.__fetch.unreachable.includes(url))
    return Promise.reject(new Error(`unreachable: ${url}`));

  /* A refusal that still answers: an endpoint returning 502 with a problem
     body is a different shape from a dropped connection, and the page reads
     the body to say which of eleven files failed. */
  const refusal = globalThis.__fetch.failures[url];
  if (refusal) {
    return Promise.resolve({
      ok: false,
      status: refusal.status,
      statusText: 'Error',
      headers: { get: () => null },
      json: () => Promise.resolve(refusal.body),
      text: () => Promise.resolve(JSON.stringify(refusal.body)),
    });
  }

  const body = Object.prototype.hasOwnProperty.call(globalThis.__fetch.routes, url)
    ? globalThis.__fetch.routes[url]
    : null;

  /* Headers a test asked for, keyed lowercase as a browser does. Only the ones
     a route was given: a response nobody described carries none. */
  const headers = globalThis.__fetch.headers[url] || {};
  const serialized = JSON.stringify(body);

  return Promise.resolve({
    ok: body !== null,
    status: body !== null ? 200 : 404,
    headers: { get: (name) => headers[String(name).toLowerCase()] ?? null },
    json: () => Promise.resolve(body),
    text: () => Promise.resolve(serialized),
    blob: () => Promise.resolve(new Blob([serialized], { type: 'application/json' })),
  });
};

globalThis.window = globalThis;
globalThis.self = globalThis;
/* Counted rather than performed: changing language reloads the page, and the
   assertion worth making is that it asked to. */
globalThis.__reloads = 0;
globalThis.location = { search: '', hash: '', href: 'http://localhost/', reload() { globalThis.__reloads++; } };
globalThis.history = { replaceState() {} };
globalThis.navigator = { userAgent: 'quantumwake-tests', clipboard: { writeText: () => Promise.resolve() } };

/* Saving a file: enough of Blob and URL for the download path to run.
   Blob keeps its own text so a test can read what would have been written. */
globalThis.__downloads = [];

globalThis.Blob = class {
  constructor(parts = [], options = {}) {
    this.parts = parts;
    this.type = options.type || '';
    this.text = parts.map((p) => String(p)).join('');
    this.size = this.text.length;
  }
};

globalThis.URL = {
  objects: new Map(),
  next: 0,

  createObjectURL(blob) {
    const url = `blob:quantumwake/${globalThis.URL.next++}`;
    globalThis.URL.objects.set(url, blob);
    return url;
  },

  revokeObjectURL(url) { globalThis.URL.objects.delete(url); },
};

/* Reading a file the user picked. onload is called synchronously because the
   engine settles awaits where they stand anyway - see the note at the top. */
globalThis.FileReader = class {
  readAsText(file) {
    this.result = typeof file === 'string' ? file : (file && file.text) || '';
    if (this.onload) this.onload({ target: this });
  }
};

globalThis.localStorage = {
  store: {},
  getItem(key) { return Object.prototype.hasOwnProperty.call(this.store, key) ? this.store[key] : null; },
  setItem(key, value) { this.store[key] = String(value); },
  removeItem(key) { delete this.store[key]; },
};

globalThis.setTimeout = () => 0;
globalThis.clearTimeout = () => {};
globalThis.setInterval = () => 0;
globalThis.clearInterval = () => {};
globalThis.requestAnimationFrame = () => 0;

/* Every fetch the MFD makes carries a timeout signal. Without this the calls
   threw before they were made and landed in their own catch, which reads as a
   server that answered nothing rather than a stub missing a global. */
globalThis.AbortSignal = { timeout: () => null };
globalThis.cancelAnimationFrame = () => {};

globalThis.EventSource = class {
  constructor() { this.readyState = 0; }
  addEventListener() {}
  close() {}
};

globalThis.Event = class {
  constructor(type) { this.type = type; }
};

globalThis.console = {
  log: (...args) => host_log(args.join(' ')),
  info: () => {},
  warn: () => {},
  error: (...args) => host_log(`error: ${args.join(' ')}`),
  debug: () => {},
};

globalThis.URLSearchParams = class {
  constructor(search) {
    this.map = new Map();

    for (const pair of String(search || '').replace(/^\?/, '').split('&')) {
      if (!pair) continue;
      const [key, value = ''] = pair.split('=');
      this.map.set(decodeURIComponent(key), decodeURIComponent(value));
    }
  }

  has(key) { return this.map.has(key); }
  get(key) { return this.map.has(key) ? this.map.get(key) : null; }
};

/* The page listens on window for hashchange and keyboard shortcuts. Inert:
   a test drives the app by calling it, not by faking browser events. */
globalThis.addEventListener = () => {};
globalThis.removeEventListener = () => {};
globalThis.dispatchEvent = () => true;

/* Diagnostics: a page that will not settle is nearly always a poll loop whose
   timer never fires, so count what it keeps asking for. */
globalThis.__fetch.counts = {};

const countedFetch = globalThis.fetch;
globalThis.fetch = (url, options) => {
  const key = String(url).split('?')[0];
  const seen = (globalThis.__fetch.counts[key] || 0) + 1;
  globalThis.__fetch.counts[key] = seen;

  if (seen % 500 === 0) host_log(`${key} fetched ${seen} times`);

  return countedFetch(url, options);
};

globalThis.__error = null;

/* The 3D viewer unpacks a mesh header with TextDecoder, which Jint does not
   ship. UTF-8 only, which is all a JSON header is. */
globalThis.TextDecoder = class {
  decode(bytes) {
    let out = '';
    for (let i = 0; i < bytes.length;) {
      const b = bytes[i++];
      if (b < 0x80) { out += String.fromCharCode(b); continue; }
      const n = b >= 0xf0 ? 3 : b >= 0xe0 ? 2 : 1;
      let code = b & (0x3f >> n);
      for (let k = 0; k < n; k++) code = (code << 6) | (bytes[i++] & 0x3f);
      out += String.fromCodePoint(code);
    }
    return out;
  }
};
