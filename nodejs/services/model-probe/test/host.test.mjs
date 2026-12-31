import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { mkdtempSync, readdirSync, rmSync } from 'node:fs';
import { createServer } from 'node:http';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { resolve } from 'node:path';
import test from 'node:test';
import { ModelUnavailable } from '@nexus/model-contracts';

const cwd = fileURLToPath(new URL('../', import.meta.url));

for (const adapter of ['local', 'loopback']) {
  test('独立构建并复验 ModelSession · ' + adapter, { timeout: 60000 }, async t => {
    const dir = mkdtempSync(resolve(cwd, 'dist/host-'));
    t.after(() => rmSync(dir, { recursive: true, force: true }));
    execFileSync(process.execPath, [fileURLToPath(import.meta.resolve('typescript/bin/tsc')),
      '--strict', '--skipLibCheck', '--module', 'NodeNext', '--target', 'ES2023',
      '--outDir', dir, 'src/' + adapter + '.ts'], { cwd, stdio: 'inherit' });
    assert.deepEqual(readdirSync(dir).sort(), ['host.js', adapter + '.js'].sort());
    const { createHost } = await import(pathToFileURL(resolve(dir, adapter + '.js')));
    const calls = [];
    const started = Promise.withResolvers();
    const cancelled = Promise.withResolvers();
    async function answer(parts, signal) {
      calls.push(parts);
      switch (parts[0].content) {
        case 'fault': throw new Error('private detail');
        case 'invalid': return { text: 45 };
        case 'wait':
          started.resolve();
          return new Promise((_, reject) => signal.addEventListener('abort', () => {
            cancelled.resolve();
            reject(signal.reason);
          }, { once: true }));
        default: return { text: '合成回答' };
      }
    }
    let endpoint = answer;
    if (adapter === 'loopback') {
      const server = createServer(async (req, res) => {
        const abort = new AbortController();
        res.on('close', () => abort.abort());
        try {
          let data = '';
          for await (const chunk of req) data += chunk;
          res.end(JSON.stringify(await answer(JSON.parse(data), abort.signal)));
        } catch {
          res.writeHead(503).end('private detail');
        }
      });
      await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
      t.after(() => { server.close(); server.closeAllConnections(); });
      endpoint = server.address().port;
    }
    let allowed = true;
    const session = createHost(id => allowed && id === 'demo', endpoint);
    const invoke = (content, level = 'Public', signal) =>
      session.invoke({ parts: [{ kind: 'user', content, level }] }, signal);
    assert.deepEqual(await invoke('ok'), { text: '合成回答' });
    await assert.rejects(invoke('private', 'Restricted'), ModelUnavailable);
    allowed = false;
    await assert.rejects(invoke('revoked'), ModelUnavailable);
    allowed = true;
    await assert.rejects(invoke('cancel', 'Public', AbortSignal.abort()), { name: 'AbortError' });
    assert.deepEqual(calls, [[{ kind: 'user', content: 'ok' }]]);
    for (const content of ['fault', 'invalid']) await assert.rejects(invoke(content), ModelUnavailable);
    const abort = new AbortController();
    const request = invoke('wait', 'Public', abort.signal);
    await started.promise;
    abort.abort();
    await assert.rejects(request, { name: 'AbortError' });
    await cancelled.promise;
    assert.equal(calls.length, 4);
  });
}
