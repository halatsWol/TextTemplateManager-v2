// node apply_edits.mjs <edits.json> [sequence name start]   applies the changes from edits.py to the open project, clip by clip
import fs from 'node:fs'; import os from 'node:os'; import path from 'node:path'; import { spawnSync } from 'node:child_process'; import { fileURLToPath } from 'node:url';
const here = path.dirname(fileURLToPath(import.meta.url)), root = path.dirname(here), E = JSON.parse(fs.readFileSync(process.argv[2], 'utf8')), T = JSON.parse(fs.readFileSync(path.join(here, 'timeline.json'), 'utf8'));
const lib = fs.readFileSync(path.join(here, 'edit_lib.jsx'), 'utf8'), f = path.join(os.tmpdir(), 'ttm-edit.jsx');
for (const q of E.sequences) {
    if (process.argv[3] && !q.name.startsWith(process.argv[3]) || !q.edits.length) continue;
    // removed clips first; then clips that move left from the front, the others from the back, so nothing moves onto a neighbour
    const turn = e => e.do === 'remove' ? 0 : e.do === 'add' ? 3 : e.by < 0 ? 1 : 2;
    q.edits.sort((a, b) => turn(a) - turn(b) || (turn(a) === 1 ? a.start - b.start : b.start - a.start));
    for (const e of q.edits) if (e.do === 'add') e.file = e.item.startsWith('graphics/') ? path.join(root, 'graphics', T.scheme, e.item.slice(9)) : path.join(root, e.item);
    fs.writeFileSync(f, lib + `\nreturn edit(${JSON.stringify(q)});`);
    const r = spawnSync(process.execPath, [path.join(here, 'run_in_premiere.mjs'), f, '170'], { encoding: 'utf8' }); console.log(r.stdout.trim(), r.stderr.trim());
    if (!/: ok/.test(r.stdout)) process.exit(1);
}
