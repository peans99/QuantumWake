// Records the combat callout voice pack: every phrase the combat watch says and
// every hull name it can put in one, each once, in one Kokoro voice. The app
// joins them when a callout fires, so it speaks at once instead of waiting
// ~3 s a sentence for the model on the pilot's CPU (measured on 2026-11-06).
//
//   npm install                                    (once; fetches ~90 MB of model; needs ffmpeg on PATH)
//   dotnet run --project ..\..\src\Quantumwake.Cli -c Release -- --voice-names > names.txt
//   node make-pack.mjs names.txt ..\..\src\Quantumwake.Ocr\Voices af_bella
//
// Kokoro-82M and kokoro-js are Apache-2.0; the recordings are ours to ship.
// Clips are trimmed of the silence at either end, so joining them leaves no
// dead air between words, then made AAC at 40 kbps with ffmpeg: the WAVs came
// to 18 MB, too much to embed in a single-file app, and the AAC to 2.7 MB.
import fs from 'node:fs';
import path from 'node:path';
import { execFileSync } from 'node:child_process';
import { KokoroTTS } from 'kokoro-js';

const [namesFile, outRoot, voice = 'af_bella'] = process.argv.slice(2);
if (!namesFile || !outRoot) {
  console.error('usage: node make-pack.mjs <names.txt> <out folder> [voice]');
  process.exit(1);
}

// The pieces CombatWatch and MiningWatch build their sentences from.
const phrases = [
  'Hostile target identified', 'Target identified', 'Target disabled', 'Target critical',
  'Hostile contact, likely', 'Unknown contact, likely', 'Hostile contact', 'Unknown contact',
  'Hostile', 'likely', 'or', 'wanted',
  'In the window', 'Out of the window', 'Overcharge, back off', 'Rock cracked',
  'Missile inbound', 'Entering hostile territory', 'Escort hull', 'Objective health', 'below 50 percent', 'below 25 percent',
  'Quantum Wake system online', 'New objective', 'Objective complete', 'Objective failed', 'Contract complete', 'Contract failed',
  // How many rocks a ping is: PingReadout.Sentence, up to its twenty.
  'One', 'Two', 'Three', 'Four', 'Five', 'Six', 'Seven', 'Eight', 'Nine', 'Ten',
  'Eleven', 'Twelve', 'Thirteen', 'Fourteen', 'Fifteen', 'Sixteen', 'Seventeen', 'Eighteen', 'Nineteen', 'Twenty',
  // The voice-command copilot's replies (1.2.2): VoiceCommands.Spoken(), which
  // VoicePackTests holds the embedded pack to, so a reply added there and
  // not here fails the build rather than falling back to the Windows voice.
  'Copilot on', 'Copilot off', 'Cancelled', "Can't press that", 'Game not in front',
  'Guns', 'Mining mode', 'Salvage mode', 'Scan mode', 'Quantum mode', 'Combat mode', 'Nav mode',
  'Ping', 'Scanning', 'Laser', 'Switching laser', 'Beam switched', 'Module one', 'Module two', 'Module three',
  'More power', 'Less power', 'Cargo jettisoned', 'Doors open', 'Doors closed', 'Shields to max',
  'Requesting clearance', 'Self destruct', 'Self destruct stopped', 'Confirm jettison?', 'Confirm self destruct?',
  // 1.2.5: shields, power, landing gear, and the abort that asks first.
  'Gear down', 'Gear up', 'Landing gear', 'Shields up', 'Shields down', 'Shields to minimum',
  'Weapons to max', 'Weapons up', 'Weapons down', 'Engines to max', 'Engines up', 'Engines down', 'Power balanced',
  'Front shields', 'Rear shields', 'Left shields', 'Right shields', 'Top shields', 'Bottom shields',
  'Shields balanced', 'Shields on', 'Shields off', 'Shields toggled', 'Confirm shields off?', 'Confirm abort self destruct?',
  // 1.2.25: the industrial-mode cycle the 4.10.3 PTU puts on M.
  'Next mode',
  // 1.2.74: the game's own warnings, from its telemetry stream (TelemetryWatch).
  'Taking hits', 'Hydrogen low', 'Oxygen low',
  // 1.2.78: the worn suit against the air the game reports (SuitCheck).
  'Outside suit range',
  // 1.2.95: hydration, nutrition and oxygen low, said in turn (TelemetryWatch.HydrationLines, NutritionLines, OxygenLines).
  'Hydration low. Even your sweat is thirsty.',
  'Hydration low. Water is cheap, medical bills are not.',
  'Thirsty work, pilot. Grab a drink.',
  'Glucose low. Eat something before you start chewing the controls.',
  'Your stomach just filed a complaint. Time to eat.',
  'Glucose low. Snack break, pilot.',
  'Oxygen low. Did you forget your helmet again?',
  'Oxygen low. Helmets are not just for looks, pilot.',
  'Oxygen low. Breathing is still highly recommended.',
  // 1.2.96: too cold or too hot for the worn suit (TelemetryWatch.ColdLines, HotLines).
  'Too cold for this suit. Your toes have filed for divorce.',
  'Too cold for this suit. Popsicle mode engaged.',
  'Too cold for this suit. Find a heater or a better outfit.',
  'Too hot for this suit. You are slowly becoming soup.',
  'Too hot for this suit. Medium rare and rising.',
  'Too hot for this suit. Maybe lose a layer, pilot.',
  // 1.2.147: the hangar's cargo transfer clock crossing its marks (CargoTransferWatch.Marks).
  'Ten minutes left on cargo autoload', 'Five minutes left on cargo autoload', 'Cargo autoload complete',
  // 1.3.67: decoys and noise down to three (TelemetryWatch.Stock), and the
  // 1.3.44 hull call, which was left out here and spoken by Windows until now.
  'Hull critical', 'Decoys low', 'Noise low',
  // 1.4.30: sinking too fast to stop before the ground (TelemetryWatch.TerrainText).
  'Pull up',
  // 1.4.9: crime stat, armistice, quantum arrival, quantum fuel and contract
  // deadline, plain and playful (CalloutLines.All, which the clip test checks).
  'Crime stat one.',
  'Crime stat one. Somebody noticed. Act natural.',
  'Crime stat one. Just a little paperwork, nothing to worry about.',
  'Crime stat one. A small smudge on a spotless record.',
  'Crime stat two.',
  'Crime stat two. That is no longer a misunderstanding.',
  'Crime stat two. Security has learned how to spell your name.',
  'Crime stat two. Maybe stop doing whatever that was.',
  'Crime stat three.',
  'Crime stat three. Your face is on a poster now. Not a flattering one.',
  "Crime stat three. You are officially somebody's paycheck.",
  'Crime stat three. Landing at a city is now a bold choice.',
  'Crime stat four.',
  'Crime stat four. This is the part where the sirens start.',
  'Crime stat four. Bounty hunters are clearing their calendars for you.',
  'Crime stat four. Your mother would be very disappointed.',
  'Crime stat five.',
  'Crime stat five. Alarm, alarm. Certified menace on board.',
  'Crime stat five. Every gun in the system would like a word.',
  'Crime stat five. Congratulations, you are the main event.',
  'Crime stat cleared.',
  'Crime stat cleared. Nobody needs to know about any of that.',
  'Crime stat cleared. Welcome back to polite society.',
  'Crime stat cleared. Your record is spotless. Officially.',
  'Entering armistice zone.',
  'Entering armistice zone. Weapons are now strictly decorative.',
  'Entering armistice zone. Play nice, everyone is watching.',
  'Entering armistice zone. Holster the attitude, pilot.',
  'Quantum arrival.',
  'Quantum arrival. Please keep your limbs inside the ship.',
  'Quantum arrival. Hope you enjoyed the light show.',
  'Quantum arrival. Wake up, pilot, we are here.',
  'Quantum fuel low.',
  'Quantum fuel low. Long jumps are now a matter of faith.',
  'Quantum fuel low. Refuel before it becomes a very long walk.',
  'Quantum fuel low. The next jump may be a short one.',
  'Contract ends in under ten minutes.',
  'Contract ends in under ten minutes. The client is tapping their watch.',
  'Contract ends in under ten minutes. Less sightseeing, more delivering.',
  'Contract ends in under ten minutes. Clock is ticking, pilot.',
  // 1.4.61: every Stream Deck command can be spoken (VoiceCommands.All), and
  // each says what it pressed; the four that can't be taken back ask first.
  'Flight ready', 'Master mode', 'Quantum jump', 'Requesting jump', 'Docking', 'Exiting seat',
  'Speed limiter', 'Acceleration up', 'Acceleration down', 'G safe', 'Stick precision', 'Proximity assist',
  'Missile mode', 'Gimbals', 'Next target', 'Target in view', 'Hostile targeted', 'Attacker targeted',
  'Friendly targeted', 'Next component', 'Target unlocked', 'Pins cleared', 'Hailing', 'Decoy', 'Noise',
  'Decoupled', 'Missile armed', 'Missiles reset',
  'Power toggled', 'Engines toggled', 'Weapons toggled', 'Power throttle up', 'Power throttle down',
  'Doors toggled', 'Doors locked', 'Doors unlocked', 'Door locks toggled',
  'Wider', 'Narrower', 'Next', 'Previous', 'Pulling in', 'Pushing out', 'Rotation reset', 'Detached',
  'Mobi glass', 'Star map', 'Vertical mode', 'Auto landing', 'Requesting loading', 'Lights', 'Night vision',
  'Configuration', 'Speed limit up', 'Speed limit down', 'Visor wiped', 'Emergency exit', 'Ejecting',
  'Left head', 'Right head', 'Fracture', 'Disintegrator', 'All heads', 'Gimbal reset', 'Beam axis', 'Structural mode',
  'Honk', 'Auto brake', 'Camera', 'Rotation lock',
  'Flashlight', 'Helmet', 'Primary', 'Secondary', 'Sidearm', 'Gadget', 'Holstered', 'Fire mode', 'Rescue requested',
  'Confirm exit seat?', 'Confirm power toggle?', 'Confirm emergency exit?', 'Confirm eject?',
];

// Spelled for the ear, not the eye: Mk II is "Mark Two", the C.O. hulls are
// "C O", and the letter after a dash is a letter of its own. 4.10.3 brought
// Mk IV and Mk V, which would otherwise be read as letters, and the dot in
// the Xi'an "San'tok.yāi", which would be read out as "dot".
const MARKS = { I: 'One', II: 'Two', III: 'Three', IV: 'Four', V: 'Five', VI: 'Six' };
const spoken = (name) => name
  .replace(/\bMk (VI|IV|V|I{1,3})\b/g, (_, n) => `Mark ${MARKS[n]}`).replace(/\bMk\b/g, 'Mark')
  .replace(/\bC\.O\./g, 'C O').replace(/(\w)-(\w)/g, '$1 $2').replace(/(\p{L})\.(\p{L})/gu, '$1 $2');

const slug = (text) => text.toLowerCase().replace(/[^a-z0-9]+/g, '_').replace(/^_|_$/g, '');

const names = fs.readFileSync(namesFile, 'utf8').split(/\r?\n/).map(s => s.trim()).filter(Boolean);
const outDir = path.join(outRoot, voice);
fs.mkdirSync(outDir, { recursive: true });

const tts = await KokoroTTS.from_pretrained('onnx-community/Kokoro-82M-v1.0-ONNX', { dtype: 'q8', device: 'cpu' });

/** Float samples to a 16-bit mono WAV, trimmed to the speech with 30 ms either side. */
function wav(samples, rate) {
  const quiet = 0.01, margin = Math.round(rate * 0.03);
  let start = 0, end = samples.length;
  while (start < end && Math.abs(samples[start]) < quiet) start++;
  while (end > start && Math.abs(samples[end - 1]) < quiet) end--;
  start = Math.max(0, start - margin); end = Math.min(samples.length, end + margin);
  const count = end - start, buffer = Buffer.alloc(44 + count * 2);
  buffer.write('RIFF', 0); buffer.writeUInt32LE(36 + count * 2, 4); buffer.write('WAVE', 8);
  buffer.write('fmt ', 12); buffer.writeUInt32LE(16, 16); buffer.writeUInt16LE(1, 20); buffer.writeUInt16LE(1, 22);
  buffer.writeUInt32LE(rate, 24); buffer.writeUInt32LE(rate * 2, 28); buffer.writeUInt16LE(2, 32); buffer.writeUInt16LE(16, 34);
  buffer.write('data', 36); buffer.writeUInt32LE(count * 2, 40);
  for (let i = 0; i < count; i++) buffer.writeInt16LE(Math.max(-32768, Math.min(32767, Math.round(samples[start + i] * 32767))), 44 + i * 2);
  return buffer;
}

// An existing pack is added to, not remade: clips already recorded are kept,
// so a new phrase or hull does not rewrite 2.7 MB of unchanged audio.
const manifestPath = path.join(outDir, 'manifest.json');
const manifest = fs.existsSync(manifestPath) ? JSON.parse(fs.readFileSync(manifestPath, 'utf8'))
  : { voice, model: 'Kokoro-82M-v1.0 (Apache-2.0)', phrases: {}, names: {} };
async function record(text, said, kind) {
  const stem = `${kind === 'phrases' ? 'p' : 'n'}_${slug(text)}`;
  if (manifest[kind][text] && fs.existsSync(path.join(outDir, manifest[kind][text]))) return;
  const audio = await tts.generate(said, { voice });
  const raw = path.join(outDir, stem + '.wav');
  fs.writeFileSync(raw, wav(audio.audio, audio.sampling_rate));
  execFileSync('ffmpeg', ['-v', 'error', '-y', '-i', raw, '-c:a', 'aac', '-b:a', '40k', '-ac', '1', path.join(outDir, stem + '.m4a')]);
  fs.unlinkSync(raw);
  manifest[kind][text] = stem + '.m4a';
}

for (const phrase of phrases) await record(phrase, phrase, 'phrases');
let done = 0;
for (const name of names) {
  await record(name, spoken(name), 'names');
  if (++done % 25 === 0) console.log(`${done} of ${names.length} names`);
}
fs.writeFileSync(path.join(outDir, 'manifest.json'), JSON.stringify(manifest, null, 2) + '\n');
console.log(`${phrases.length} phrases and ${names.length} names in ${outDir}`);
