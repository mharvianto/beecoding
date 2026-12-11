// Smoke test of a running stack (the containers workflow; also works against a local app). Needs the demo seed and Admin__Emails=teacher@demo.test.
//   node scripts/container-smoke.mjs          sign in, judge AC/WA/TLE/CE (CE needs GCC 14), IntelliSense through the clangd node
//   node scripts/container-smoke.mjs judge    judging only (after Redis was restarted or wiped)
const B = process.env.BASE_URL ?? 'http://127.0.0.1:8080';
const sleep = ms => new Promise(r => setTimeout(r, ms));
let failed = 0;
const check = (name, ok, detail = '') => { console.log(`${ok ? 'PASS' : 'FAIL'}  ${name}${ok ? '' : '  ' + detail}`); if (!ok) failed++; };

const login = await fetch(B + '/api/auth/login', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ email: 'teacher@demo.test', password: 'password' }) });
if (!login.ok) throw new Error('login ' + login.status + ' ' + await login.text());
const cookie = login.headers.getSetCookie().map(c => c.split(';')[0]).join('; ');
const api = async (path, method = 'GET', body) => {
  const r = await fetch(B + path, { method, headers: { cookie, 'Content-Type': 'application/json' }, body: body && JSON.stringify(body) });
  const text = await r.text();
  if (!r.ok) throw new Error(`${method} ${path} -> ${r.status} ${text.slice(0, 300)}`);
  return text ? JSON.parse(text) : null;
};

// ---- judge ----
const list = await api('/api/practice?q=Halo%20Dunia');
const slug = (Array.isArray(list) ? list : list.items).find(p => p.title === 'Halo Dunia').slug;
for (const [want, code] of [
  ['Accepted', '#include <stdio.h>\nint main(){puts("Halo Dunia");}'],
  ['WrongAnswer', '#include <stdio.h>\nint main(){puts("salah");}'],
  ['TimeLimit', 'int main(){for(;;);}'],
  // GCC 14 rejects a call to an undeclared function, GCC 13 only warns: fails here if the image drifts from production's compiler.
  ['CompileError', 'int main(){ puts("Halo Dunia"); }'],
]) {
  await sleep(11_000);   // the submit cool-down
  const { submissionId } = await api(`/api/practice/${slug}/submit`, 'POST', { code, language: 'c' });
  let s;
  for (let i = 0; i < 90; i++) { s = await api(`/api/practice/submissions/${submissionId}`); if (s.verdict !== 'None') break; await sleep(1000); }
  check(`judge: ${want}`, s.verdict === want, `got ${s.verdict} (${s.status}) ${s.compilerOutput}`);
}

// ---- IntelliSense ----
async function editor(code, completeAt) {
  const ws = new WebSocket(B.replace('http', 'ws') + '/lsp/cpp?lang=cpp', { headers: { cookie } });
  let uri, root, diags = null; const wait = {};
  await new Promise((res, rej) => {
    ws.onmessage = ev => { const m = JSON.parse(ev.data);
      if (m.beecoding === 'ready') { uri = m.uri; root = m.rootUri; res(); }
      else if (m.method === 'textDocument/publishDiagnostics') diags = m.params.diagnostics;
      else if (m.id != null && wait[m.id]) wait[m.id](m.result);
    };
    ws.onclose = e => rej(new Error(`editor closed: ${e.code} ${e.reason}`)); ws.onerror = () => rej(new Error('editor socket error'));
  });
  const send = o => ws.send(JSON.stringify({ jsonrpc: '2.0', ...o }));
  const req = (id, method, params) => new Promise(r => { wait[id] = r; send({ id, method, params }); setTimeout(() => r(null), 20_000); });
  await req(1, 'initialize', { processId: null, rootUri: root, capabilities: { textDocument: { publishDiagnostics: {}, completion: {} } } });
  send({ method: 'initialized', params: {} });
  send({ method: 'textDocument/didOpen', params: { textDocument: { uri, languageId: 'cpp', version: 1, text: code } } });
  for (let i = 0; i < 150 && diags === null; i++) await sleep(200);
  const items = completeAt ? (await req(2, 'textDocument/completion', { textDocument: { uri }, position: completeAt }))?.items ?? [] : [];
  ws.onclose = null; ws.close(); await sleep(1000);
  return { messages: (diags ?? ['(no diagnostics arrived)']).map(d => d.message ?? d), items };
}

if (process.argv[2] !== 'judge') {
  const rc = await api('/api/admin-ui/runtime-config', 'PUT', { lspEnabled: true, judgeRateLimitMs: 1500, lspShared: true });
  check('admin: shared clangd switched on', rc.lspShared === true, JSON.stringify(rc));
  const a = await editor('#include <vector>\nint main(){ std::vector<int> v; v.\n}\n', { line: 1, character: 34 });
  check('intellisense: diagnostics', a.messages.length > 0 && a.messages[0] !== '(no diagnostics arrived)', a.messages.join(' | '));
  check('intellisense: completion', a.items.some(i => i.label.includes('push_back')), `${a.items.length} items`);
  const b = await editor('#include "/etc/passwd"\nint main(){}\n');
  check('intellisense: /etc/passwd is out of reach', b.messages.some(m => m.includes('file not found')), b.messages.join(' | '));
}
process.exit(failed ? 1 : 0);
