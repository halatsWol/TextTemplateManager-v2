// node export_ame.mjs <out.mp4> [sequence name] [preset.epr]   exports with Media Encoder 2023 and media_encoder.epr
// (H.264, 2-pass VBR in software, 0.6 Mbps, maximum render quality). To change the settings, save another preset over media_encoder.epr;
// Media Encoder knows presets by their ID, so an edited copy needs a new PresetID.
import { spawnSync } from 'node:child_process';
import fs from 'node:fs'; import os from 'node:os'; import path from 'node:path'; import { fileURLToPath } from 'node:url';
const here = path.dirname(fileURLToPath(import.meta.url)), out = path.resolve(process.argv[2]), name = process.argv[3] ?? 'TTM Tutorial', preset = path.resolve(process.argv[4] ?? path.join(here, 'media_encoder.epr'));
if (fs.existsSync(out)) { console.log('exists already: ' + out); process.exit(1); }
const f = path.join(os.tmpdir(), 'ttm-ame.jsx');
fs.writeFileSync(f, `var s = app.project.activeSequence;
for (var i = 0; i < app.project.sequences.numSequences; i++) if (app.project.sequences[i].name === ${JSON.stringify(name)}) s = app.project.sequences[i];
if (!s || s.name !== ${JSON.stringify(name)}) return 'no sequence';
app.encoder.launchEncoder();
var id = app.encoder.encodeSequence(s, ${JSON.stringify(out)}, ${JSON.stringify(preset)}, 0, 1);
app.encoder.startBatch(); return 'queued ' + id;`);
const r = spawnSync(process.execPath, [path.join(here, 'run_in_premiere.mjs'), f, '100'], { encoding: 'utf8' }).stdout.trim(); console.log(r);
if (!r.startsWith('queued')) process.exit(1);
// The first of the two passes writes nothing for minutes. Media Encoder renames nothing at the end: done = the file has its index and can be opened for writing
const parts = () => { const d = path.dirname(out), n = path.parse(out).name + '.'; let x = 0; for (const f of fs.readdirSync(d)) if (f.startsWith(n)) try { x += fs.statSync(path.join(d, f)).size; } catch { } return x; };   // its temporary files, too
for (let last = -1, same = 0, t = Date.now(), seen = -1; ;) {
    const now = parts(); if (now !== seen) { seen = now; t = Date.now(); }
    await new Promise(r => setTimeout(r, 2000)); const size = fs.existsSync(out) ? fs.statSync(out).size : -1;
    if (size !== last) { last = size; same = 0; t = Date.now(); } else if (size > 0) same++;
    if (same >= 3) try { fs.closeSync(fs.openSync(out, 'r+')); break; } catch { }
    if (Date.now() - t > 600000) { console.log('no progress for 10 minutes: look at Media Encoder'); process.exit(1); }
}
console.log((fs.statSync(out).size / 1e6).toFixed(1) + ' MB');
