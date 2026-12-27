// Isolated Chrome tests only. All decisions and CSV reads use the configured HTTPS services.
import { appendFileSync, existsSync, readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { openDeliveryReceiver } from './delivery-receiver.mjs';
import { setTimeout as delay } from 'node:timers/promises';
import { createStatisticsApp } from '../dist/index.js';

const { settings, key, cert } = JSON.parse(readFileSync(0, 'utf8'));
const { config, site, online, scope, actor, directory } = settings;
const file = name => join(directory, name);
const record = event => appendFileSync(file('events'), JSON.stringify(event) + '\n');

async function pause(step, signal) {
  if (readFileSync(file('fault'), 'utf8') !== step) return;
  writeFileSync(file('paused'), step);
  while (!existsSync(file('resume'))) await delay(10, undefined, { signal });
}

async function send(request) {
  const path = new URL(request.url).pathname;
  const reply = await fetch(request);
  const { status } = reply;
  if (path === '/authorization/v1/statistics-decisions') {
    const decision = status === 200 ? await reply.clone().json() : null;
    const operation = decision?.entry?.operation;
    record({ path, status, operation });
    if (operation === 'Statistics.Deliver') await pause('deliver', request.signal);
  } else if (path === '/authorization/v1/statistics-delegations') {
    const receipt = status === 200 ? await reply.clone().json() : null;
    record({ path, status, chain: receipt?.chainId, call: receipt?.callId });
    if (receipt) await pause('issued', request.signal);
  } else if (path.startsWith('/internal/file/statistics-manifests')) {
    const call = request.headers.get('x-nexus-call-id');
    const data = status === 200 && request.method === 'POST' ? await reply.clone().json() : undefined;
    record({ path, status, call, data });
    if (data?.offset === 0) await pause('page', request.signal);
    if (data?.offset === 1 && readFileSync(file('fault'), 'utf8') === 'missing') {
      // Inject a lost page after File authorized and produced it.
      return Response.json({ ...data, items: [] });
    }
    if (status === 200 && request.method === 'GET') await pause('input', request.signal);
  }
  return reply;
}

const receiver = openDeliveryReceiver(directory);
const app = await createStatisticsApp({
  audit: receiver.audit,
  config, site, online, https: { key: Buffer.from(key), cert: Buffer.from(cert) },
  resolve: async (user, base) => user === actor && base === 'controlled-csv' ? scope : null,
}, send);
app.getHttpServer().once('close', receiver.close);
await app.listen(0, '127.0.0.1');
console.log(app.getHttpServer().address().port);
