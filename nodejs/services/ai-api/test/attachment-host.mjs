// Isolated SSO tests. The worker receives a separate set of credentials on stdin.
import { appendFileSync, existsSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { openDeliveryReceiver } from './delivery-receiver.mjs';
import { setTimeout as delay } from 'node:timers/promises';
import Fastify from 'fastify';
import { machineToken } from '@nexus/file-access';
import { createIndexReader, computeMembership } from '@nexus/knowledge-core';
import { openAttachments, purgeAttachments, createAttachmentApp, attachmentAnswerWorker, registerAttachmentVerification } from '../dist/index.js';

const { settings, key, cert, action, input } = JSON.parse(readFileSync(0, 'utf8'));
const { directory, database, config } = settings;
const path = name => join(directory, name);
const record = event => appendFileSync(path('steps'), event + '\n');
if (action === 'sources') {
  const { issuer, clientId, secret, origin, scope } = settings;
  const read = createIndexReader({ issuer, clientId, secret, origin, maxBytes: 1048576 });
  const token = await machineToken({ origin: issuer, clientId, secret, targetApplication: 'File' })();
  const url = new URL('/internal/file/index-scopes/' + scope + '/', origin);
  const headers = { authorization: 'Bearer ' + token };
  const expected = await (await fetch(new URL('revision', url), { headers })).json();
  const page = await (await fetch(new URL('members', url), {
    headers: { ...headers, 'content-type': 'application/json' }, method: 'POST', body: JSON.stringify({ expected }),
  })).json();
  if (!page.complete || page.actual.revision !== expected.revision ||
    page.actual.authorizationVersion !== expected.authorizationVersion) throw Error('Source snapshot unavailable');
  const members = computeMembership({
    id: 'default', name: '默认文本库', policy: 'current', include: [], exclude: [],
    rules: [{ id: 'txt', revision: 1, types: ['text/plain'] }],
  }, page.items);
  const directories = input.directories.filter(id => {
    const entries = computeMembership({
      id, name: '资料目录', policy: 'current', include: [], exclude: [],
      rules: [{ id, revision: 1, directory: { id, subtree: true } }],
    }, page.items);
    return entries.length === 1 && entries[0].versionId === input.control.versionId;
  });
  const control = await read(input.control);
  console.log(JSON.stringify({
    directories, source: page.items.map(file => file.fileId), members: members.map(item => item.versionId),
    control: control.status === 'ok' && control.value.content.toString() === '普通资料' ? 'ok' : 'failed',
    attachment: (await read(input.attachment)).status,
  }));
} else await run();

async function run() {
  const store = openAttachments(database, () => existsSync(path('time')) ? Number(readFileSync(path('time'))) : Date.now());

  async function send(request) {
    const { pathname } = new URL(request.url);
    if (pathname.endsWith('/download') && existsSync(path('fault')) && readFileSync(path('fault'), 'utf8') === 'hold') {
      record('issued');
      while (readFileSync(path('fault'), 'utf8') !== 'continue') await delay(20, null, { signal: request.signal });
    }
    const response = await fetch(request);
    record(`${pathname} ${response.status}`);
    return response;
  }

  if (action === 'purge') {
    const purge = () => purgeAttachments({ ...settings, store }, send);
    if (input === 'interrupt') settings.secret = 'x'.repeat(64);
    console.log(JSON.stringify(await (input ? purge().catch(() => false) : purge())));
    await store.close();
  } else if (action === 'wake') {
    const model = {
      revision: 'isolated', purpose: 'inference', selection: 'auto', notify() {}, authorized: () => true,
      deployments: [{ id: 'isolated', zone: 'dedicated', provider: 'local', model: 'fixture', levels: ['Restricted'], capabilities: ['text'], maxInputBytes: 65536 }],
      routes: [{ purpose: 'inference', selection: 'auto', deployments: ['isolated'] }],
      async send(req) {
        record('model');
        const doc = JSON.parse(req.parts[1].content);
        return JSON.stringify([{ kind: 'fact', text: doc.excerpt, evidenceIds: [doc.evidenceId] }]);
      },
    };
    const rerank = {
      ...model, purpose: 'rerank', deployments: [{ ...model.deployments[0], capabilities: ['rerank'] }],
      routes: [{ purpose: 'rerank', selection: 'auto', deployments: ['isolated'] }],
      async send() { record('rerank'); return [0]; },
    };
    const worker = attachmentAnswerWorker({ ...settings, store, model, rerank }, send);
    const messages = await worker.pending();
    if (messages.length !== 1) throw Error('Expected a single pending attachment');
    console.log(JSON.stringify(await worker.wake(messages[0])));
    await store.close();
  } else {
    await store.migrate();
    const https = { key: Buffer.from(key), cert: Buffer.from(cert) };
    const verification = Fastify({ https });
    verification.addHook('onResponse', async (_, reply) => record('verify ' + reply.statusCode));
    registerAttachmentVerification(verification, { store, config, ...settings.verify }, send);
    await verification.listen({ port: settings.verificationPort, host: '127.0.0.1' });
    const receiver = openDeliveryReceiver(directory);
    const app = await createAttachmentApp({ ...settings, store, https, audit: receiver.audit }, send);
    app.getHttpServer().once('close', receiver.close);
    await app.listen(0, '127.0.0.1');
    console.log(app.getHttpServer().address().port);
  }
}
