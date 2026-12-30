// Builds the Premiere project from tools\timeline.json. Premiere must be running with the PProPanel sample panel open.
// node build.mjs <project.prproj> [chapter,chapter,...]   (only these chapters, for a test)
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
const here = path.dirname(fileURLToPath(import.meta.url)), root = path.dirname(here);
const T = JSON.parse(fs.readFileSync(path.join(here, 'timeline.json'), 'utf8'));
const project = path.resolve(process.argv[2]);
const only = process.argv[3]?.split(',').map(Number);
const sleep = ms => new Promise(r => setTimeout(r, ms));

export async function run(code, sec = 100) {
    const [t] = await (await fetch('http://127.0.0.1:7777/json')).json();
    const ws = new WebSocket(t.webSocketDebuggerUrl);
    await new Promise((r, j) => { ws.onopen = r; ws.onerror = j; });
    const wrapped = `(function(){try{${code}\n}catch(e){return 'ERR line '+e.line+': '+e.message;}})()`;
    const out = await new Promise(r => {
        const timer = setTimeout(() => r('TIMEOUT'), sec * 1000);
        ws.onclose = () => r('CLOSED');
        ws.onmessage = m => { const d = JSON.parse(m.data); if (d.id === 1) { clearTimeout(timer); r(d.result?.result?.value ?? JSON.stringify(d)); } };
        ws.send(JSON.stringify({ id: 1, method: 'Runtime.evaluate', params: { awaitPromise: true, returnByValue: true, expression: `new Promise(r=>new CSInterface().evalScript(${JSON.stringify(wrapped)},r))` } }));
    });
    ws.close();
    return out;
}
async function must(what, code, sec) { const t = Date.now(), r = await run(code, sec); console.log(`${what}: ${r} [${((Date.now() - t) / 1000).toFixed(1)} s]`); if (/^(ERR|TIMEOUT|CLOSED|EvalScript)|WRONG/.test(r)) process.exit(1); }

const js = s => JSON.stringify(s);
// closing the last project reloads the panel, so its answer can get lost
await run(`for (var i = app.projects.numProjects - 1; i >= 0; i--) if (/TextTemplateManager tutorial|TTM tutorial/i.test(app.projects[i].name)) app.projects[i].closeDocument(0, 0); return app.newProject(${js(project)});`, 20);
for (let i = 0; i < 20; i++) { await sleep(1500); try { if (await run('return app.project.path', 5) === project) break; } catch { } if (i === 19) { console.log('project not open'); process.exit(1); } }
await must('helpers', fs.readFileSync(path.join(here, 'build_lib.jsx'), 'utf8'));
const seqs = only ? T.sequences.filter((_, i) => only.includes(i + 1)) : T.sequences;
// in time order: a new still starts out at Premiere's default length and would overwrite a later clip on its track
for (const q of seqs) q.clips.sort((a, b) => a.start - b.start);
const need = new Set(seqs.flatMap(q => q.clips.map(c => c.item)));
const full = f => f.startsWith('graphics/') ? path.join(root, 'graphics', T.scheme, f.slice(9)) : path.join(root, f);
for (const [dir, bin] of [['graphics', 'Graphics'], ['windows', 'Screens'], ['audio', 'Narration']]) {
    const f = T.files.filter(x => need.has(x) && x.startsWith(dir + '/'));
    for (let i = 0; i < f.length; i += 60) await must('import', `return TTM.load(${js(f.slice(i, i + 60).map(full))}, ${js(bin)}, ${js(dir + '/')})`);
}
for (const q of seqs) await must('sequence', `return TTM.sequence(${js(q)})`, 170);
let t = 0;
const main = { ...T.main, clips: seqs.map(q => { const c = { item: 'sequence/' + q.name, track: 0, start: t }; t += q.length; return c; }), length: t };
await must('main', `return TTM.sequence(${js(main)})`, 170);
await must('save', 'app.project.save(); return app.project.path');
process.exit(0);
