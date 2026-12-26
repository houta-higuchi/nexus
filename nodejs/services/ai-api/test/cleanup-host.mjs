// TestServer transports HTTPS through the fixture pipe. The ledger and both authorities run their own code.
import { createInterface } from 'node:readline';
import { randomUUID } from 'node:crypto';
import { openFileLaunches } from '@nexus/assistant-core';
import { fileDisclosureWorker } from '@nexus/ai-api';

const lines = createInterface({ input: process.stdin })[Symbol.asyncIterator]();
const receive = async () => JSON.parse((await lines.next()).value);
const send = frame => process.stdout.write(JSON.stringify(frame) + '\n');
const { database, config: { config, seed, item, other } } = await receive();
const ledger = openFileLaunches(database, { tenant: config.tenant, assistantId: 'manual' });
const run = fileDisclosureWorker(database, config, async request => {
  send({
    url: request.url, method: request.method, headers: Object.fromEntries(request.headers),
    body: Buffer.from(await request.arrayBuffer()).toString('base64'),
  });
  const { status, headers, body } = await receive();
  request.signal.throwIfAborted();
  return new Response(Buffer.from(body, 'base64'), { status, headers });
});
try {
  if (seed) {
    await ledger.migrate();
    const groups = [item, other].map(version => [{ ...version, start: 0, visible: 10, mapping: 'txt', text: '甲' }]);
    await (await ledger.reserve(randomUUID(), groups)).finish('sent');
  }
  const removed = await run();
  send({ result: { status: 'done', removed } });
} catch (error) {
  const location = error.stack?.split('\n').slice(1).join('').match(/([a-z-]+\.m?js:\d+:\d+)/)?.[1];
  process.stderr.write(JSON.stringify({ type: error.name, location }) + '\n');
  send({ result: { status: 'failed' } });
} finally {
  await ledger.close();
  process.stdin.destroy();
}
