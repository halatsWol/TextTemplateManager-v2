// node export.mjs <out.mp4> [sequence name]   renders a sequence (default: TTM Tutorial) from the open project
import { spawnSync } from 'node:child_process';
import fs from 'node:fs'; import os from 'node:os'; import path from 'node:path'; import { fileURLToPath } from 'node:url';
const here = path.dirname(fileURLToPath(import.meta.url)), out = path.resolve(process.argv[2]).replace(/\//g, '\\'), name = process.argv[3] ?? 'TTM Tutorial';
const f = path.join(os.tmpdir(), 'ttm-export.jsx');
fs.writeFileSync(f, `for (var i = 0, s = null; i < app.project.sequences.numSequences; i++) if (app.project.sequences[i].name === ${JSON.stringify(name)}) s = app.project.sequences[i];
if (s) app.project.openSequence(s.sequenceID); else s = app.project.activeSequence;   // the list can be empty after a project was replaced
if (!s || s.name !== ${JSON.stringify(name)}) return 'open the sequence in Premiere first';
return s.exportAsMediaDirect(${JSON.stringify(out)}, 'C:\\\\Program Files\\\\Adobe\\\\Adobe Media Encoder 2023\\\\MediaIO\\\\systempresets\\\\4E49434B_48323634\\\\00 - Match Source - High bitrate.epr', 0);`);
process.exit(spawnSync(process.execPath, [path.join(here, 'run_in_premiere.mjs'), f, process.argv[4] ?? '900'], { stdio: 'inherit' }).status);
