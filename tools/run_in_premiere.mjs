import fs from 'node:fs';
const code = fs.readFileSync(process.argv[2], 'utf8');
const [t] = await (await fetch('http://127.0.0.1:7777/json')).json();
const ws = new WebSocket(t.webSocketDebuggerUrl);
await new Promise((r, j) => { ws.onopen = r; ws.onerror = j; });
const timer = setTimeout(() => { console.log('TIMEOUT'); process.exit(2); }, (+process.argv[3] || 50) * 1000);
ws.onmessage = m => { const d = JSON.parse(m.data); if (d.id === 1) { clearTimeout(timer); console.log(d.result?.result?.value ?? JSON.stringify(d)); process.exit(0); } };
const wrapped = `(function(){try{${code}\n}catch(e){return 'ERR line '+e.line+': '+e.message;}})()`;
ws.send(JSON.stringify({ id: 1, method: 'Runtime.evaluate', params: { awaitPromise: true, returnByValue: true, expression: `new Promise(r=>new CSInterface().evalScript(${JSON.stringify(wrapped)},r))` } }));
