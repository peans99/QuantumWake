// The Map page's 3D view (1.4.68): one system at its true distances and sizes,
// from the whole disc down to the outposts on a planet's globe.
//
// Loaded as a module the first time 3D is chosen (app.js adds the script tag),
// so the flat map never pays for three.js. app.js decides WHAT is on the map -
// the filters, the search, the colours - and hands over plain lists; this file
// decides only where that lands on the screen.
//
// Three things shape it.
//
// The scale is real, and it spans five orders of magnitude: Stanton's bodies
// reach 43 Gm and Hurston is 1 Mm in radius. A float holds seven digits, so
// positions stay in doubles here and are handed to the GPU relative to the
// point being looked at. Without that, a globe at 43 Gm shakes as it turns.
//
// Nothing is enlarged to be seen. A planet too small to see is a dot of fixed
// size on the 2D layer above the picture, and so is every place: the marks,
// names and lines are drawn there, at one size however far in the view is.
//
// It draws on change only. The map sits on a second monitor beside a game that
// wants the GPU, so a still map costs nothing.

import * as THREE from './vendor/three/three.module.min.js';
import { OrbitControls } from './vendor/three/addons/controls/OrbitControls.js';

/** One unit of the picture is a megametre: a planet is about 1, a system about 50,000. */
const UNIT = 1e6;
const FOV = 42;
/** Below this many pixels of radius a body is a dot; a mark that near a body belongs to it. */
const DOT_PX = 5;
const OPEN_PX = 26;
const MARK_GAP = 13;
const FLIGHT_MS = 1100;

// --- the arithmetic, which is what the tests cover ------------------------

const sub = (a, b) => ({ x: a.x - b.x, y: a.y - b.y, z: a.z - b.z });
const dot = (a, b) => a.x * b.x + a.y * b.y + a.z * b.z;
const len = (a) => Math.hypot(a.x, a.y, a.z);
const along = (a, b, k) => ({ x: a.x + (b.x - a.x) * k, y: a.y + (b.y - a.y) * k, z: a.z + (b.z - a.z) * k });

/** Metres from the star, Z up, to picture units round the focus, Y up. A turn, not a mirror. */
export function toPicture(p, focus) {
  return { x: (p.x - focus.x) / UNIT, y: (p.z - focus.z) / UNIT, z: -(p.y - focus.y) / UNIT };
}

/**
 * Whether a globe stands between the eye and a point. The globe is taken a
 * little small, because places on it are not all outside its radius: Wala's
 * lowest lies at 0.992 of it, and would hide itself.
 */
export function hiddenBy(eye, point, centre, radius) {
  const ray = sub(point, eye);
  const to = sub(centre, eye);
  const length2 = dot(ray, ray);
  if (!length2) return false;
  const t = Math.max(0, Math.min(1, dot(to, ray) / length2));
  return len(sub(along(eye, point, t), centre)) < radius * 0.985;
}

/** How much wider a globe looks than its radius at its centre's distance: the edge we see is nearer than the middle. */
export function bulge(eye, body) {
  const share = body.radius / len(sub(eye, body));
  return share < 1 ? 1 / Math.sqrt(1 - share * share) : 1;
}

/**
 * Which marks are drawn, when many fall on the same few pixels. The first in
 * priority order keeps the spot; the rest are counted into it, so a planet
 * seen from afar stands for its places and they come apart on the way in.
 */
export function gather(items) {
  const kept = [];
  for (const item of [...items].sort((a, b) => b.priority - a.priority)) {
    const host = kept.find((k) => {
      const room = Math.max(k.gather ?? MARK_GAP, item.gather ?? 0);
      return Math.abs(k.px - item.px) < room && Math.hypot(k.px - item.px, k.py - item.py) < room;
    });
    if (host) {
      host.held.push(item);
      if (item.lit) host.heldLit++;
    } else {
      kept.push(Object.assign(item, { held: [], heldLit: 0 }));
    }
  }
  return kept;
}

/**
 * A point on the way from one view to another, 0 to 1. The focus moves in step
 * with the distance, as a zoom about a fixed point does, so the destination
 * stays in the picture; two far places seen close up are joined by backing out
 * until both fit.
 */
export function flightAt(from, to, k) {
  const gap = len(sub(to.focus, from.focus));
  const geo = (a, b, t) => a * Math.pow(b / a, t);
  const near = Math.max(from.distance, to.distance);
  let distance;
  let share;
  if (gap > near * 3) {
    const top = gap;
    if (k < 0.5) {
      distance = geo(from.distance, top, k * 2);
      share = 0.5 * (distance - from.distance) / (top - from.distance);
    } else {
      distance = geo(top, to.distance, k * 2 - 1);
      share = 1 - 0.5 * (distance - to.distance) / (top - to.distance);
    }
  } else {
    distance = geo(from.distance, to.distance, k);
    const change = to.distance - from.distance;
    share = Math.abs(change) > near * 0.2 ? (distance - from.distance) / change : k;
  }
  return { focus: along(from.focus, to.focus, share), distance };
}

/**
 * How far out one zoom step leaves the eye. Near a globe it is the height over
 * the ground that shrinks, not the distance to the middle: that would stop a
 * step or two above the surface, and never bring two outposts apart.
 */
export function zoomed(distance, step, radius) {
  if (!radius || distance > radius * 3) return distance * step;
  return radius + Math.max((distance - radius) * step, radius * 0.02);
}

/**
 * Where a name goes when the four spots against its mark are taken: the
 * nearest free one round it, further out each turn. Never null, because a
 * planet without its name is a dot; with no room at all it goes where it
 * started and covers what is there.
 */
export function nameSpot(px, py, w, h, claimed, width, height) {
  const boxAt = (cx, cy) => [cx - w / 2, cy - h / 2, cx + w / 2, cy + h / 2];
  const free = (b) => b[0] >= 4 && b[1] >= 4 && b[2] <= width - 4 && b[3] <= height - 4
    && !claimed.some((o) => b[0] < o[2] && b[2] > o[0] && b[1] < o[3] && b[3] > o[1]);
  for (let away = 16; away <= 96; away += 10) {
    for (const [dx, dy] of [[1, -1], [-1, -1], [1, 1], [-1, 1], [0, -1], [0, 1], [1, 0], [-1, 0]]) {
      const cx = px + dx * (away + w / 2);
      const cy = py + dy * (away + h / 2);
      if (free(boxAt(cx, cy))) return { x: cx, y: cy, found: true };
    }
  }
  return { x: px + 16 + w / 2, y: py, found: false };
}

/** A rounded ruler at the focus plane, where the perspective scale is known. */
export function scaleBar(metresPerPixel, maxWidth = 122) {
  const limit = metresPerPixel * maxWidth;
  const decade = 10 ** Math.floor(Math.log10(limit));
  const metres = decade * ([5, 2, 1].find((step) => step * decade <= limit) ?? 1);
  const [divisor, unit] = [[1e9, 'Gm'], [1e6, 'Mm'], [1e3, 'km'], [1, 'm']]
    .find(([divisor]) => metres >= divisor) ?? [1, 'm'];
  return { width: metres / metresPerPixel, label: `${metres / divisor} ${unit}` };
}

/** Where a ray from the eye first meets a globe round the origin, or null. All in picture units. */
export function groundAt(eye, ray, radius) {
  const a = dot(ray, ray);
  const b = dot(eye, ray);
  const inside = b * b - a * (dot(eye, eye) - radius * radius);
  if (inside < 0) return null;
  const t = (-b - Math.sqrt(inside)) / a;
  return t > 0 ? along(eye, { x: eye.x + ray.x, y: eye.y + ray.y, z: eye.z + ray.z }, t) : null;
}

/**
 * Where to stand to look at a place. One on or near a body is seen from above
 * it with the body in the middle, so turning goes round the globe and never
 * through it; one in open space is looked at itself.
 */
export function standFor(point, bodies, reach) {
  let home = null;
  for (const body of bodies) {
    if (!body.radius) continue;
    const away = len(sub(point, body));
    if (away < body.radius * 8 && (!home || away < home.away)) home = { body, away };
  }
  if (!home) return { focus: { ...point }, distance: reach * 0.04, from: null };
  const out = sub(point, home.body);
  return {
    focus: { x: home.body.x, y: home.body.y, z: home.body.z },
    distance: Math.max(home.body.radius * 3.4, home.away * 2.6),
    from: home.away > home.body.radius * 0.1 ? out : null,
  };
}

// --- the picture ----------------------------------------------------------

const GLOBE_VERTEX = `
varying vec3 vNormal2; varying vec3 vEye; varying vec3 vSurface;
void main() {
  vec4 at = modelViewMatrix * vec4(position, 1.0);
  vNormal2 = normalize(normalMatrix * normal);
  vEye = normalize(-at.xyz);
  vSurface = position;
  gl_Position = projectionMatrix * at;
}`;
// The atlas has no surface textures or rotation epoch. The pattern is fixed
// to the illustrative globe and lit from the camera so it cannot imply daylight.
const GLOBE_FRAGMENT = `
uniform vec3 tint;
uniform float seed;
uniform float banded;
varying vec3 vNormal2; varying vec3 vEye; varying vec3 vSurface;

float hash(vec3 p) {
  p = fract(p * 0.3183099 + vec3(0.17, 0.31, 0.47));
  p *= 17.0;
  return fract(p.x * p.y * p.z * (p.x + p.y + p.z));
}

float noise(vec3 p) {
  vec3 i = floor(p);
  vec3 f = fract(p);
  f = f * f * (3.0 - 2.0 * f);
  vec2 xy = mix(vec2(hash(i), hash(i + vec3(0, 1, 0))),
    vec2(hash(i + vec3(1, 0, 0)), hash(i + vec3(1, 1, 0))), f.x);
  vec2 zw = mix(vec2(hash(i + vec3(0, 0, 1)), hash(i + vec3(0, 1, 1))),
    vec2(hash(i + vec3(1, 0, 1)), hash(i + vec3(1, 1, 1))), f.x);
  return mix(mix(xy.x, xy.y, f.y), mix(zw.x, zw.y, f.y), f.z);
}

void main() {
  vec3 surface = normalize(vSurface);
  vec3 p = surface * 4.2 + seed;
  float regions = noise(p) * 0.64 + noise(p * 3.8) * 0.26 + noise(p * 12.0) * 0.10;
  float bands = sin(surface.y * 32.0 + regions * 4.5) * 0.2 + 0.5;
  float variation = smoothstep(0.18, 0.82, mix(regions, bands, banded));
  vec3 base = mix(tint * tint * 0.35, tint * 0.88 + vec3(0.045), variation);
  vec3 normal = normalize(vNormal2);
  float lit = max(dot(normal, normalize(vec3(-0.48, 0.46, 0.76))), 0.0);
  float rim = pow(1.0 - max(dot(normal, normalize(vEye)), 0.0), 4.5);
  vec3 limb = mix(tint, vec3(0.20, 0.42, 0.69), 0.48);
  gl_FragColor = vec4(base * (0.38 + 0.69 * lit) + limb * rim * 0.78, 1.0);
  #include <colorspace_fragment>
}`;

/** Lines of latitude and longitude every 15 degrees, on a unit globe. */
function graticule() {
  const points = [];
  const at = (lat, lon) => [Math.cos(lat) * Math.cos(lon), Math.sin(lat), Math.cos(lat) * Math.sin(lon)];
  const step = Math.PI / 12;
  const fine = Math.PI / 48;
  for (let i = -5; i <= 5; i++)
    for (let a = 0; a < Math.PI * 2 - 1e-6; a += fine) points.push(...at(i * step, a), ...at(i * step, a + fine));
  for (let i = 0; i < 24; i++)
    for (let a = -Math.PI / 2; a < Math.PI / 2 - 1e-6; a += fine) points.push(...at(a, i * step), ...at(a + fine, i * step));
  return new THREE.BufferGeometry().setAttribute('position', new THREE.Float32BufferAttribute(points, 3));
}

function circle() {
  const points = [];
  for (let i = 0; i < 720; i++) points.push(Math.cos(i / 360 * Math.PI), 0, Math.sin(i / 360 * Math.PI));
  return new THREE.BufferGeometry().setAttribute('position', new THREE.Float32BufferAttribute(points, 3));
}

/** The sky: fixed specks, from a hash rather than chance so it is the same sky each time. */
function sky() {
  const points = [];
  const colours = [];
  const part = (i, k) => Math.abs(Math.sin(i * k + 311.7) * 43758.5453) % 1;
  const cool = new THREE.Color('#a3c7ef');
  const warm = new THREE.Color('#f1d4ac');
  const star = new THREE.Color();
  for (let i = 0; i < 1500; i++) {
    const up = part(i, 127.1) * 2 - 1;
    const turn = part(i, 269.5) * Math.PI * 2;
    const flat = Math.sqrt(1 - up * up);
    points.push(flat * Math.cos(turn), up, flat * Math.sin(turn));
    const light = 0.035 + 0.45 * part(i, 73.29) ** 6;
    star.copy(cool).lerp(warm, part(i, 44.97)).multiplyScalar(light);
    colours.push(star.r, star.g, star.b);
  }
  const geometry = new THREE.BufferGeometry()
    .setAttribute('position', new THREE.Float32BufferAttribute(points, 3))
    .setAttribute('color', new THREE.Float32BufferAttribute(colours, 3));
  return new THREE.Points(geometry, new THREE.PointsMaterial({
    // Solid rather than see-through: three.js draws see-through things last,
    // and the specks came out on top of the planets.
    vertexColors: true, size: 1.25, sizeAttenuation: false, depthTest: false, depthWrite: false,
  }));
}

/**
 * Puts the 3D map in an element and returns what drives it. Throws when the
 * browser gives no WebGL, and the page stays on the flat map.
 *
 * `fps` holds the moving moments - a flight, a drag settling - to that many
 * frames a second, for the cockpit display's map widget beside the game. A
 * still map draws nothing either way.
 */
export function mount(host, on, { fps = 0 } = {}) {
  const renderer = new THREE.WebGLRenderer({ antialias: true, alpha: true, powerPreference: 'low-power' });
  const over = document.createElement('canvas');
  over.className = 'map3d-over';
  host.append(renderer.domElement, over);
  const pen = over.getContext('2d');
  const font = getComputedStyle(host).fontFamily;
  const labelFont = getComputedStyle(host).getPropertyValue('--display').trim() || font;

  const stage = new THREE.Scene();
  const camera = new THREE.PerspectiveCamera(FOV, 1, 0.01, 1e6);
  const controls = new OrbitControls(camera, renderer.domElement);
  controls.enableDamping = true;
  controls.dampingFactor = 0.14;
  controls.rotateSpeed = 0.65;

  const heavens = sky();
  heavens.renderOrder = -1;
  heavens.frustumCulled = false;
  const world = new THREE.Group();
  stage.add(heavens, world);
  const sphere = new THREE.SphereGeometry(1, 72, 48);
  const grid = graticule();
  const loop = circle();

  let scene = null;
  let live = {};
  let focus = { x: 0, y: 0, z: 0 };
  let placed = [];
  let globes = [];
  let rings = [];
  let hits = [];
  let flight = null;
  let frameId = 0;
  let width = 0;
  let height = 0;
  let focalPixels = 0;
  let gone = false;
  let drawnAt = 0;

  const draw = () => { if (!frameId && !gone) frameId = requestAnimationFrame(render); };

  function clearWorld() {
    for (const child of [...world.children]) {
      world.remove(child);
      child.material.dispose();
      if (child.userData.own) child.geometry.dispose();
    }
    globes = [];
    rings = [];
  }

  function build() {
    clearWorld();
    for (const body of scene.bodies) {
      if (!body.radius) continue;
      const tint = new THREE.Color(body.colour);
      const ball = new THREE.Mesh(sphere, new THREE.ShaderMaterial({
        uniforms: {
          tint: { value: tint },
          seed: { value: body.name.charCodeAt(0) * 0.17 + body.name.length },
          banded: { value: body.lower === 'crusader' ? 1 : 0 },
        },
        vertexShader: GLOBE_VERTEX, fragmentShader: GLOBE_FRAGMENT,
      }));
      const lines = new THREE.LineSegments(grid, new THREE.LineBasicMaterial({ color: 0xa7c7df, transparent: true, depthWrite: false }));
      ball.scale.setScalar(body.radius / UNIT);
      lines.scale.setScalar(body.radius / UNIT * 1.001);
      world.add(ball, lines);
      globes.push({ body, ball, lines });
    }
    const ring = (metres, colour, opacity) => {
      const line = new THREE.LineLoop(loop, new THREE.LineBasicMaterial({ color: colour, transparent: true, opacity, depthWrite: false }));
      line.scale.setScalar(metres / UNIT);
      world.add(line);
      rings.push({ line, opacity });
    };
    const orbit = new THREE.Color();
    const orbitBase = new THREE.Color('#52718f');
    for (const body of scene.bodies) {
      if (body.moon) continue;
      orbit.set(body.colour).lerp(orbitBase, 0.72);
      ring(Math.hypot(body.x, body.y), orbit, 0.57);
    }
    for (const band of scene.bands) {
      const sheet = new THREE.Mesh(
        new THREE.RingGeometry(band.inner / UNIT, band.outer / UNIT, 256, 1),
        new THREE.MeshBasicMaterial({ color: 0xa08f6d, transparent: true, opacity: 0.2, side: THREE.DoubleSide, depthWrite: false }));
      sheet.rotation.x = -Math.PI / 2;
      sheet.userData.own = true;
      world.add(sheet);
      rings.push({ line: sheet, opacity: 0.2 });
      ring(band.inner, 0xb9a57d, 0.6);
      ring(band.outer, 0xb9a57d, 0.6);
    }
  }

  const eye = () => ({
    x: focus.x + camera.position.x * UNIT, y: focus.y - camera.position.z * UNIT, z: focus.z + camera.position.y * UNIT,
  });

  /** Brings the point looked at back to the middle of the numbers, where a float is exact. */
  function rebase() {
    const t = controls.target;
    if (!t.x && !t.y && !t.z) return;
    focus = { x: focus.x + t.x * UNIT, y: focus.y - t.z * UNIT, z: focus.z + t.y * UNIT };
    camera.position.sub(t);
    t.set(0, 0, 0);
  }

  /** The eye never goes inside a globe, however it was panned or zoomed. */
  function stayOut() {
    if (!scene) return;
    for (const body of scene.bodies) {
      if (!body.radius) continue;
      const c = toPicture(body, focus);
      const least = body.radius / UNIT * 1.02;
      const from = new THREE.Vector3(camera.position.x - c.x, camera.position.y - c.y, camera.position.z - c.z);
      if (from.length() < least) camera.position.copy(from.setLength(least)).add(new THREE.Vector3(c.x, c.y, c.z));
    }
  }

  const spot = new THREE.Vector3();
  /** Screen position of a point, or null when it is behind the eye. */
  function project(p) {
    const at = toPicture(p, focus);
    spot.set(at.x, at.y, at.z).applyMatrix4(camera.matrixWorldInverse);
    if (spot.z > -camera.near) return null;
    const scale = focalPixels / -spot.z;
    return { px: width / 2 + spot.x * scale, py: height / 2 - spot.y * scale, scale: scale / UNIT };
  }

  /** A line between two points, cut where it passes behind the eye. */
  function segment(a, b) {
    const view = (p) => { const q = toPicture(p, focus); return new THREE.Vector3(q.x, q.y, q.z).applyMatrix4(camera.matrixWorldInverse); };
    let va = view(a);
    let vb = view(b);
    const cut = -camera.near * 1.01;
    if (va.z > cut && vb.z > cut) return null;
    if (va.z > cut) va = va.lerp(vb, (cut - va.z) / (vb.z - va.z));
    else if (vb.z > cut) vb = vb.lerp(va, (cut - vb.z) / (va.z - vb.z));
    return [width / 2 + va.x * focalPixels / -va.z, height / 2 - va.y * focalPixels / -va.z,
      width / 2 + vb.x * focalPixels / -vb.z, height / 2 - vb.y * focalPixels / -vb.z];
  }

  function render(now) {
    frameId = 0;
    if (gone) return;
    if (fps && now - drawnAt < 1000 / fps - 2) { draw(); return; }
    drawnAt = now;
    // A page switched away from has no size; the next draw comes with its return.
    if (host.clientWidth !== width || host.clientHeight !== height) resize();
    if (!width || !height || !scene) return;

    let moving = false;
    if (flight) {
      const k = flight.ms ? Math.min(1, (now - (flight.start ??= now)) / flight.ms) : 1;
      const eased = k < 0.5 ? 4 * k * k * k : 1 - Math.pow(2 - 2 * k, 3) / 2;
      const at = flightAt(flight.from, flight.to, eased);
      focus = at.focus;
      const way = flight.from.way.clone().lerp(flight.to.way, eased);
      if (way.lengthSq() < 1e-4) way.set(0.3, 1, 0.3);
      camera.position.copy(way.setLength(at.distance / UNIT));
      if (k >= 1) flight = null; else moving = true;
    }
    // Close to the ground the same drag should cover the same few kilometres of it.
    const over3 = anchor();
    controls.rotateSpeed = 0.65 * (over3 ? Math.max(0.02, Math.min(1, (camera.position.length() * UNIT / over3.radius - 1) / 1.5)) : 1);
    if (controls.update()) moving = true;
    rebase();
    stayOut();
    camera.lookAt(0, 0, 0);

    const distance = camera.position.length();
    let nearest = distance;
    for (const { body, ball, lines } of globes) {
      const at = toPicture(body, focus);
      ball.position.set(at.x, at.y, at.z);
      lines.position.copy(ball.position);
      const depth = camera.position.distanceTo(ball.position);
      nearest = Math.min(nearest, depth - body.radius / UNIT);
      const apparentRadius = focalPixels * (body.radius / UNIT) / depth;
      lines.visible = apparentRadius > 38;
      lines.material.opacity = Math.min(0.17, Math.max(0, (apparentRadius - 38) / 500));
    }
    const star = toPicture({ x: 0, y: 0, z: 0 }, focus);
    // Beside a planet its orbit is a bright straight wall across the picture.
    const fade = Math.min(1, distance * UNIT / (scene.reach * 0.03));
    for (const { line, opacity } of rings) {
      line.position.set(star.x, star.y, star.z);
      line.material.opacity = opacity * fade;
      line.visible = fade > 0.03;
    }
    camera.near = Math.max(nearest * 0.4, 1e-3);
    camera.far = Math.max(distance * 4, scene.reach / UNIT * 6);
    camera.updateProjectionMatrix();
    camera.updateMatrixWorld();
    heavens.position.copy(camera.position);
    heavens.scale.setScalar(camera.far * 0.5);
    renderer.render(stage, camera);
    drawOver();
    if (moving) draw();
  }

  // --- the 2D layer: marks, names, lines ---

  const claimed = [];
  const clash = (b) => claimed.some((o) => b[0] < o[2] && b[2] > o[0] && b[1] < o[3] && b[3] > o[1]);

  function text(words, x, y, { size = 11, colour = '#b8c9d8', align = 'left', force = false, weight = 500, plate = false } = {}) {
    pen.font = `${weight} ${size}px ${plate ? labelFont : font}`;
    const w = pen.measureText(words).width;
    const left = align === 'left' ? x : align === 'right' ? x - w : x - w / 2;
    const x0 = force ? Math.max(7, Math.min(width - w - 7, left)) : left;
    if (force) y = Math.max(size, Math.min(height - size, y));
    const pad = plate ? 7 : 2;
    const box = [x0 - pad, y - size * 0.8, x0 + w + pad, y + size * 0.8];
    if (!force && (box[0] < 4 || box[2] > width - 4 || box[1] < 4 || box[3] > height - 4 || clash(box))) return false;
    claimed.push(box);
    pen.textAlign = 'left';
    pen.textBaseline = 'middle';
    if (plate) {
      pen.beginPath();
      pen.roundRect(box[0], box[1], box[2] - box[0], box[3] - box[1], 4);
      pen.fillStyle = '#091321eb';
      pen.fill();
      pen.lineWidth = 1;
      pen.strokeStyle = '#7499b55c';
      pen.stroke();
    } else {
      pen.lineWidth = 3;
      pen.lineJoin = 'round';
      pen.strokeStyle = '#070d15e6';
      pen.strokeText(words, x0, y);
    }
    pen.fillStyle = colour;
    pen.fillText(words, x0, y);
    return true;
  }

  function label(words, x, y, off, options) {
    return text(words, x + off, y, options)
      || text(words, x - off, y, { ...options, align: 'right' })
      || text(words, x, y + off + 5, { ...options, align: 'center' })
      || text(words, x, y - off - 5, { ...options, align: 'center' });
  }

  /** A planet's name: beside it if there is room, else on a leader to the nearest free spot. */
  function planetLabel(words, x, y, off, options) {
    if (label(words, x, y, off, options)) return;
    pen.font = `${options.weight} ${options.size}px ${labelFont}`;
    const w = pen.measureText(words).width + 14;
    const h = options.size * 1.6;
    const spot = nameSpot(x, y, w, h, claimed, width, height);
    if (spot.found) {
      // To the near edge of the plate, starting clear of the dot.
      const ex = Math.max(spot.x - w / 2, Math.min(spot.x + w / 2, x));
      const ey = Math.max(spot.y - h / 2, Math.min(spot.y + h / 2, y));
      const reach = Math.hypot(ex - x, ey - y);
      pen.beginPath();
      pen.moveTo(x + (ex - x) * 9 / reach, y + (ey - y) * 9 / reach);
      pen.lineTo(ex, ey);
      pen.strokeStyle = '#7499b5b0';
      pen.lineWidth = 1;
      pen.stroke();
    }
    text(words, spot.x, spot.y, { ...options, align: 'center', force: true });
  }

  const paths = new Map();
  const pathOf = (d) => { if (!paths.has(d)) paths.set(d, new Path2D(d)); return paths.get(d); };

  function mark(item) {
    const { px, py, size, colour, solid } = item;
    pen.save();
    pen.globalAlpha = item.dim ? 0.2 : solid ? 1 : 0.8;
    pen.translate(px, py);
    pen.scale(size, size);
    pen.lineCap = pen.lineJoin = 'round';
    for (const part of item.shape) {
      const path = pathOf(part.attrs.d);
      // A dark skirt, so a mark reads against a globe of its own colour.
      pen.strokeStyle = '#070d15';
      pen.lineWidth = 0.62;
      if (!part.inset) pen.stroke(path);
      if (!part.open && solid) { pen.fillStyle = colour; pen.fill(path, part.evenodd ? 'evenodd' : 'nonzero'); }
      pen.strokeStyle = part.inset && solid ? '#08131b' : colour;
      pen.lineWidth = part.open ? 0.19 : 0.22;
      pen.stroke(path);
    }
    pen.restore();
  }

  function ringAt(x, y, r, colour, w = 1.5, dash = []) {
    pen.beginPath();
    pen.arc(x, y, r, 0, Math.PI * 2);
    pen.strokeStyle = colour;
    pen.lineWidth = w;
    pen.setLineDash(dash);
    pen.stroke();
    pen.setLineDash([]);
  }

  function lineOf(a, b, colour, w, dash = []) {
    const s = segment(a, b);
    if (!s) return;
    pen.beginPath();
    pen.moveTo(s[0], s[1]);
    pen.lineTo(s[2], s[3]);
    pen.strokeStyle = colour;
    pen.lineWidth = w;
    pen.setLineDash(dash);
    pen.stroke();
    pen.setLineDash([]);
  }

  function drawRuler() {
    const at = project(focus);
    if (!at) return;
    const { width: length, label: distance } = scaleBar(1 / at.scale);
    const x = 17;
    const y = height - 17;
    text(distance, x + length / 2, y - 12, { size: 11, colour: '#c3d6e8', align: 'center', force: true });
    pen.beginPath();
    pen.moveTo(x, y - 5);
    pen.lineTo(x, y);
    pen.lineTo(x + length, y);
    pen.lineTo(x + length, y - 5);
    pen.strokeStyle = '#b7d6ec';
    pen.lineWidth = 1;
    pen.stroke();
  }

  function drawOver() {
    pen.setTransform(renderer.getPixelRatio(), 0, 0, renderer.getPixelRatio(), 0, 0);
    pen.clearRect(0, 0, width, height);
    claimed.length = 0;
    hits = [];
    const from = eye();
    const seen = scene.bodies.map((body) => ({ body, at: project(body) }))
      .map((s) => ({ ...s, r: s.at && s.body.radius ? s.body.radius * s.at.scale * bulge(from, s.body) : 0 }));
    const solid = seen.filter((s) => s.r > DOT_PX);
    const cover = (p) => solid.find((s) => hiddenBy(from, p, s.body, s.body.radius)) || null;
    const inside = (at, room = 40) => at && at.px > -room && at.py > -room && at.px < width + room && at.py < height + room;
    claimed.push([12, height - 40, 145, height - 8]);

    const sun = project({ x: 0, y: 0, z: 0 });
    const sunVisible = inside(sun, 78) && !cover({ x: 0, y: 0, z: 0 });
    if (sunVisible) {
      const glow = pen.createRadialGradient(sun.px, sun.py, 0, sun.px, sun.py, 78);
      glow.addColorStop(0, '#ffffff');
      glow.addColorStop(0.075, '#fff9e7');
      glow.addColorStop(0.15, scene.colour);
      glow.addColorStop(0.4, `${scene.colour}40`);
      glow.addColorStop(1, 'transparent');
      pen.fillStyle = glow;
      pen.fillRect(sun.px - 78, sun.py - 78, 156, 156);
      ringAt(sun.px, sun.py, 25, `${scene.colour}68`, 1, [2, 4]);
      claimed.push([sun.px - 14, sun.py - 14, sun.px + 14, sun.py + 14]);
    }

    const items = [];
    for (const s of seen) {
      if (!inside(s.at) || s.r > OPEN_PX || cover(s.body)) continue;
      items.push({
        body: s.body, px: s.at.px, py: s.at.py, r: s.r, gather: Math.max(MARK_GAP, s.r + 8),
        priority: 1e9 + (s.body.radius || 0) + (s.body.moon ? 0 : 1e8),
      });
    }
    const lost = new Map();
    for (const m of placed) {
      const at = project(m);
      if (!inside(at)) continue;
      const behind = cover(m);
      if (behind) {
        if (m.lit) lost.set(behind.body, (lost.get(behind.body) || 0) + 1);
        continue;
      }
      items.push(Object.assign(m, { px: at.px, py: at.py }));
    }
    const kept = gather(items);

    // Lines first, so every mark sits on them.
    for (const item of kept) {
      if (item.body || Math.abs(item.z) < 1e8) continue;
      const foot = { x: item.x, y: item.y, z: 0 };
      lineOf(item, foot, '#7fa6c4a0', 1, [2, 4]);
      const at = project(foot);
      if (at) ringAt(at.px, at.py, 2.5, '#7fa6c4a0', 1);
    }
    const stops = live.stops || [];
    for (let i = 1; i < stops.length; i++)
      lineOf(stops[i - 1], stops[i], stops[i].done ? '#4fd48a55' : '#4fd48ac0', 1.6, [6, 5]);
    const jump = live.travel;
    if (jump) {
      lineOf(jump.from, jump.to, '#67cbff25', 7);
      lineOf(jump.from, jump.to, '#92dfffaa', 1.2, [7, 5]);
      if (typeof jump.share === 'number') lineOf(jump.from, along(jump.from, jump.to, jump.share), '#a3f2ff', 2.3);
      const at = project(jump.to);
      if (at) ringAt(at.px, at.py, 13, '#7fe4ff', 1.4);
    }

    // Every mark claims its square before any name is placed.
    for (const item of kept) {
      const r = item.body ? Math.max(item.r, 5) : item.size;
      claimed.push([item.px - r, item.py - r, item.px + r, item.py + r]);
      hits.push({ item, px: item.px, py: item.py, r: Math.max(12, r + 4) });
    }

    for (const item of kept) {
      if (!item.body) {
        if (item.estimate) ringAt(item.px, item.py, item.size + 4, '#ffab3d', 1, [3, 3]);
        if (item.lit) ringAt(item.px, item.py, item.size + 5, item.shade || '#4fd48a', 1.6);
        mark(item);
        continue;
      }
      if (item.r <= DOT_PX) {
        const r = item.body.moon ? 3.6 : 5.4;
        const light = pen.createRadialGradient(item.px - r / 3, item.py - r / 3, 0, item.px, item.py, r);
        light.addColorStop(0, '#e5effa');
        light.addColorStop(0.48, item.body.colour);
        light.addColorStop(1, `${item.body.colour}80`);
        if (!item.body.moon) ringAt(item.px, item.py, r + 3, `${item.body.colour}65`, 1);
        pen.beginPath();
        pen.arc(item.px, item.py, r, 0, Math.PI * 2);
        pen.fillStyle = light;
        pen.fill();
        pen.strokeStyle = '#070d15';
        pen.lineWidth = 1;
        pen.stroke();
      }
      const lit = item.heldLit + (lost.get(item.body) || 0);
      if (lit) ringAt(item.px, item.py, Math.max(item.r, 5) + 5, '#4fd48a', 1.6);
    }

    // The pilot's own marks go over the map's, and their names are placed first.
    for (const p of live.points || []) {
      const at = project(p);
      if (!inside(at) || cover(p)) continue;
      pen.save();
      pen.translate(at.px, at.py);
      pen.rotate(Math.PI / 4);
      pen.strokeStyle = p.fix ? '#7fe4ff' : '#ffc45c';
      pen.lineWidth = 1.5;
      pen.strokeRect(-4.5, -4.5, 9, 9);
      pen.restore();
      label(p.label, at.px, at.py, 11, { size: 10.5, colour: p.fix ? '#7fe4ff' : '#ffd58c' });
    }
    stops.forEach((stop) => {
      const at = project(stop);
      if (!inside(at)) return;
      const y = at.py - 17;
      pen.beginPath();
      pen.arc(at.px, y, 8, 0, Math.PI * 2);
      pen.fillStyle = stop.next ? '#4fd48a' : '#0b1722';
      pen.fill();
      pen.strokeStyle = '#4fd48a';
      pen.lineWidth = 1.4;
      pen.stroke();
      text(stop.done ? '✓' : String(stop.number), at.px, y, { size: 10, align: 'center', force: true, colour: stop.next ? '#06251a' : '#a9f5c9' });
    });
    if (live.here) {
      const at = project(live.here);
      if (inside(at)) {
        // On the far side it is dimmed rather than dropped: losing yourself
        // because the globe turned is the one thing this mark may not do.
        pen.globalAlpha = cover(live.here) ? 0.35 : 1;
        ringAt(at.px, at.py, 15, '#35c8f0', 1.7);
        for (const [dx, dy] of [[1, 0], [-1, 0], [0, 1], [0, -1]]) {
          pen.beginPath();
          pen.moveTo(at.px + dx * 12, at.py + dy * 12);
          pen.lineTo(at.px + dx * 21, at.py + dy * 21);
          pen.stroke();
        }
        text(live.here.label, at.px + 19, at.py - 19, { size: 11, colour: '#7fe4ff', weight: 600, force: true });
        pen.globalAlpha = 1;
      }
    }
    if (jump && typeof jump.share === 'number') {
      const at = project(along(jump.from, jump.to, jump.share));
      const way = segment(jump.from, jump.to);
      if (at && way) {
        pen.save();
        pen.translate(at.px, at.py);
        pen.rotate(Math.atan2(way[3] - way[1], way[2] - way[0]));
        pen.beginPath();
        pen.moveTo(10, 0); pen.lineTo(-7, -7); pen.lineTo(-3, 0); pen.lineTo(-7, 7); pen.closePath();
        pen.fillStyle = '#7fe4ff';
        pen.fill();
        pen.restore();
      }
    }

    if (sunVisible) label(scene.system, sun.px, sun.py, 29, { size: 13, colour: scene.colour, weight: 650, plate: true });
    // Claim names of the bodies before the smaller places take their space.
    for (const s of solid) {
      if (s.r <= OPEN_PX || !inside(s.at, s.r)) continue;
      const far = lost.get(s.body);
      text(s.body.name.toUpperCase() + (far ? ` · ${scene.words.far(far)}` : ''), s.at.px, Math.max(16, s.at.py - s.r - 14),
        { size: 13, colour: far ? '#a9f5c9' : '#dce9f5', align: 'center', weight: 650, plate: true });
    }
    for (const item of kept) {
      if (!item.body) continue;
      const lit = item.heldLit + (lost.get(item.body) || 0);
      (item.body.moon ? label : planetLabel)(item.body.name + (lit ? ` · ${scene.words.lit(lit)}` : ''), item.px, item.py, Math.max(item.r, 5) + 13,
        { size: item.body.moon ? 11 : 12, colour: lit ? '#a9f5c9' : '#dce9f5', weight: 650, plate: !item.body.moon });
    }
    let budget = scene.density === 'all' ? Infinity : scene.density === 'quiet' ? 10 : 36;
    for (const item of kept) {
      if (item.body || !item.lit && (item.dim || budget <= 0)) continue;
      const more = item.held.length ? ` +${item.held.length}` : '';
      const name = item.name.length > 34 ? `${item.name.slice(0, 33)}…` : item.name;
      if (label(name + more, item.px, item.py, item.size + 5, { size: 10.5, colour: item.lit ? '#a9f5c9' : item.solid ? '#d1ddea' : '#95a9be' }) && !item.lit) budget--;
    }
    for (const band of scene.bands) {
      if (!band.name) continue;
      const a = -Math.PI * 0.62;
      const at = project({ x: Math.cos(a) * band.outer, y: Math.sin(a) * band.outer, z: 0 });
      if (inside(at) && camera.position.length() * UNIT > scene.reach * 0.1) text(band.name.toUpperCase(), at.px, at.py + 10, { size: 10, colour: '#c9b78f', align: 'center' });
    }
    drawRuler();
  }

  // --- the pointer ---

  const pointAt = (e) => { const box = renderer.domElement.getBoundingClientRect(); return { px: e.clientX - box.left, py: e.clientY - box.top }; };

  /** What is under the pointer: the nearest mark, else the globe. */
  function under({ px, py }) {
    let best = null;
    for (const hit of hits) {
      const away = Math.hypot(hit.px - px, hit.py - py);
      if (away < hit.r && (!best || away < best.away)) best = { item: hit.item, away };
    }
    if (best) return best.item;
    let globe = null;
    for (const { body } of globes) {
      const at = project(body);
      const r = at ? body.radius * at.scale : 0;
      if (at && r > DOT_PX && Math.hypot(at.px - px, at.py - py) < r && (!globe || at.scale > globe.scale)) globe = { body, scale: at.scale, held: [] };
    }
    return globe;
  }

  let press = null;
  let pointed = null;
  const surface = renderer.domElement;
  const down = (e) => { flight = null; press = { x: e.clientX, y: e.clientY }; };
  const move = (e) => {
    if (press && Math.hypot(e.clientX - press.x, e.clientY - press.y) > 4) press.dragged = true;
    if (e.buttons) { if (pointed) { pointed = null; on.leave(); } return; }
    const item = under(pointAt(e));
    const key = item ? item.body || item.id : null;
    surface.style.cursor = item ? 'pointer' : 'grab';
    if (key !== pointed) {
      pointed = key;
      if (!item) on.leave();
      else if (item.body) on.body(item.body);
      else on.place(item, item.held);
    }
    if (item) on.move(e);
  };
  const leave = () => { pointed = null; on.leave(); };
  const click = (e) => {
    const dragged = press?.dragged;
    press = null;
    if (dragged) return;
    const item = under(pointAt(e));
    if (!item) on.empty();
    else if (item.body) lookAt(item.body);
    else on.open(item);
  };
  const twice = (e) => { const item = under(pointAt(e)); if (item && !item.body) on.story(item); };

  /**
   * The wheel goes to what is under it. OrbitControls' own zoom closes on the
   * middle of the picture, which from the home view is the star: the one spot
   * nobody is heading for.
   */
  const wheel = (e) => {
    e.preventDefault();
    e.stopImmediatePropagation();
    if (!scene) return;
    flight = null;
    const notch = Math.max(-3, Math.min(3, e.deltaY * (e.deltaMode === 1 ? 0.33 : 0.01)));
    const s = Math.pow(1.22, notch);
    if (s < 1) {
      const at = pointAt(e);
      const item = under(at);
      const body = item?.body || (item && nearBody(item));
      let to = body || item || onPlane(at);
      const globe = anchor();
      if (globe && (!body || body === globe)) {
        // Already over this globe: come down, then turn it so the ground
        // pointed at is back under the pointer.
        const radius = globe.radius / UNIT;
        focus = { x: globe.x, y: globe.y, z: globe.z };
        const ground = groundAt(camera.position, rayAt(at), radius);
        if (ground) {
          zoom(s);
          settle();
          const vector = (p) => new THREE.Vector3(p.x, p.y, p.z).normalize();
          // North stays up, so each turn also rolls the picture a little and
          // moves the spot again: once left it 54 px off in three notches.
          for (let i = 0; i < 6; i++) {
            const now = groundAt(camera.position, rayAt(at), radius);
            if (!now) break;
            camera.position.applyQuaternion(new THREE.Quaternion().setFromUnitVectors(vector(now), vector(ground)));
            settle();
          }
          return;
        }
        to = null;
      }
      if (to) {
        // A thing pointed at is drawn to the middle; bare sky just stays under the pointer.
        const pull = Math.min(1, (1 - s) * (item ? 1.9 : 1));
        focus = along(focus, { x: to.x, y: to.y, z: to.z || 0 }, pull);
      }
    }
    zoom(s);
  };

  /** The body in the middle of the picture, when there is one. */
  const anchor = () => scene?.bodies.find((b) => b.radius && len(sub(b, focus)) < b.radius * 0.01) || null;

  const rayAt = ({ px, py }) => new THREE.Vector3(px / width * 2 - 1, 1 - py / height * 2, 0.5).unproject(camera).sub(camera.position);

  const nearBody = (p) => scene.bodies.find((b) => b.radius && len(sub(p, b)) < b.radius * 1.5) || null;

  /** The spot on the system's plane under the pointer, when it is within the map. */
  function onPlane(at) {
    const ray = rayAt(at);
    const y = -focus.z / UNIT - camera.position.y;
    const t = y / ray.y;
    if (!(t > 0)) return null;
    const p = { x: focus.x + (camera.position.x + ray.x * t) * UNIT, y: focus.y - (camera.position.z + ray.z * t) * UNIT, z: 0 };
    return Math.hypot(p.x, p.y) < scene.reach * 2 ? p : null;
  }

  /** Brings the camera's own arithmetic up to date between draws: a fast wheel turns several notches in one. */
  function settle() {
    camera.lookAt(0, 0, 0);
    camera.updateMatrixWorld();
  }

  function zoom(s) {
    const least = 0.02;
    const most = scene.reach / UNIT * 7;
    const globe = anchor();
    camera.position.setLength(Math.max(least, Math.min(most, zoomed(camera.position.length(), s, globe && globe.radius / UNIT))));
    draw();
  }

  surface.addEventListener('wheel', wheel, { passive: false, capture: true });
  surface.addEventListener('pointerdown', down);
  surface.addEventListener('pointermove', move);
  surface.addEventListener('pointerleave', leave);
  surface.addEventListener('click', click);
  surface.addEventListener('dblclick', twice);
  controls.addEventListener('change', draw);
  controls.addEventListener('start', draw);
  surface.addEventListener('webglcontextrestored', draw);

  // --- the camera ---

  function fly(to, way = null) {
    const still = window.matchMedia?.('(prefers-reduced-motion: reduce)')?.matches;
    // In the picture's axes: metres' Z is up there and Y runs away.
    const heading = way ? new THREE.Vector3(way.x, way.z, -way.y).normalize() : camera.position.clone().normalize();
    // Straight over a pole the horizon spins; a little off it does not.
    if (Math.abs(heading.y) > 0.985) heading.set(0.12, heading.y, 0.12).normalize();
    flight = {
      ms: still ? 0 : FLIGHT_MS,
      from: { focus, distance: camera.position.length() * UNIT, way: camera.position.clone().normalize() },
      to: { ...to, way: heading },
    };
    draw();
  }

  const HOME = { x: 0, y: -0.80, z: 0.60 };
  const homeStand = () => ({
    focus: { x: 0, y: 0, z: 0 },
    distance: scene.reach * 2.35 * Math.max(1, 1.5 * Math.min(width, height) / Math.max(1, width)),
  });

  function lookAt(body) {
    fly({ focus: { x: body.x, y: body.y, z: body.z }, distance: body.radius ? body.radius * 4 : scene.reach * 0.04 });
  }

  function resize() {
    width = host.clientWidth;
    height = host.clientHeight;
    if (!width || !height) return;
    const ratio = Math.min(2, window.devicePixelRatio || 1);
    renderer.setPixelRatio(ratio);
    renderer.setSize(width, height);
    over.width = Math.round(width * ratio);
    over.height = Math.round(height * ratio);
    over.style.width = `${width}px`;
    over.style.height = `${height}px`;
    camera.aspect = width / height;
    // Fit to the short edge so a close-up globe also fits a portrait viewport.
    // Mark projection, hit testing and the WebGL camera share that focal length.
    focalPixels = Math.min(width, height) / (2 * Math.tan(FOV * Math.PI / 360));
    camera.fov = THREE.MathUtils.radToDeg(2 * Math.atan(height / (2 * focalPixels)));
  }
  const watcher = typeof ResizeObserver === 'function' ? new ResizeObserver(draw) : null;
  watcher?.observe(host);

  return {
    /** What is on the map. A new system starts from its home view; the same one keeps the camera. */
    update(next) {
      const fresh = !scene || scene.system !== next.system;
      scene = next;
      placed = next.places;
      pointed = null;
      build();
      if (fresh) {
        flight = null;
        resize();
        const home = homeStand();
        focus = home.focus;
        camera.position.set(HOME.x, HOME.z, -HOME.y).setLength(home.distance / UNIT);
        controls.target.set(0, 0, 0);
      }
      draw();
    },
    /** What moves: you, the jump, the plan and your own marks. */
    live(next) { live = next || {}; draw(); },
    focus(point) {
      if (!scene) return;
      const stand = standFor(point, scene.bodies, scene.reach);
      fly(stand, stand.from);
    },
    frame(points) {
      if (!scene || !points.length) return;
      if (points.length === 1) { this.focus(points[0]); return; }
      const low = { x: Infinity, y: Infinity, z: Infinity };
      const high = { x: -Infinity, y: -Infinity, z: -Infinity };
      for (const p of points) for (const axis of ['x', 'y', 'z']) {
        low[axis] = Math.min(low[axis], p[axis]);
        high[axis] = Math.max(high[axis], p[axis]);
      }
      const centre = along(low, high, 0.5);
      const spread = len(sub(high, low)) / 2;
      const body = nearBody(centre);
      if (body && spread < body.radius * 1.5) lookAt(body);
      else fly({ focus: centre, distance: Math.max(spread * 2.9, scene.reach * 0.02) });
    },
    home(overhead = false) { if (scene) fly(homeStand(), overhead ? { x: 0, y: -0.18, z: 0.984 } : HOME); },
    zoom(s) { if (scene) { flight = null; zoom(s); } },
    /** Where the eye stands, in plain numbers, so a window can come back to the view its pilot left. */
    view: () => (scene ? { system: scene.system, focus: { ...focus }, distance: camera.position.length() * UNIT,
      way: (({ x, y, z }) => ({ x, y, z }))(camera.position.clone().normalize()) } : null),
    /** Puts the eye back there at once, on the same system's map only. */
    stand(view) {
      const way = view?.way;
      if (!scene || view?.system !== scene.system || !(view.distance > 0) || ![way?.x, way?.y, way?.z, view.focus?.x, view.focus?.y, view.focus?.z].every(Number.isFinite)) return false;
      flight = null;
      focus = { x: view.focus.x, y: view.focus.y, z: view.focus.z };
      camera.position.set(way.x, way.y, way.z).setLength(view.distance / UNIT);
      controls.target.set(0, 0, 0);
      draw();
      return true;
    },
    /** For the page's own checks: where things landed, and how far out the eye is. */
    where: (id) => { const p = placed.find((m) => m.id === id || m.name === id); return p ? project(p) : null; },
    state: () => ({ focus, distance: camera.position.length() * UNIT, drawn: hits.length, flying: !!flight }),
    dispose() {
      gone = true;
      cancelAnimationFrame(frameId);
      watcher?.disconnect();
      controls.dispose();
      clearWorld();
      for (const shared of [sphere, grid, loop, heavens.geometry, heavens.material]) shared.dispose();
      renderer.dispose();
      // A browser keeps few WebGL contexts; the ship viewer wants one too.
      renderer.forceContextLoss();
      surface.remove();
      over.remove();
    },
  };
}

window.QWMap3D = { mount };
window.dispatchEvent(new Event('qwmap3d-ready'));
