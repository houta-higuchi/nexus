// Only the transport is replaced. The .NET fixture routes each request to a real TestServer.
import { createInterface } from 'node:readline';
import { createIndexReader } from '@nexus/knowledge-core';

const lines = createInterface({ input: process.stdin })[Symbol.asyncIterator]();
const receive = async () => JSON.parse((await lines.next()).value);
const send = frame => process.stdout.write(JSON.stringify(frame) + '\n');
const { config, target } = await receive();
const read = createIndexReader(config, async request => {
  send({
    url: request.url, method: request.method, headers: Object.fromEntries(request.headers),
    body: Buffer.from(await request.arrayBuffer()).toString('base64'),
  });
  const { status, headers, body } = await receive();
  request.signal.throwIfAborted();
  return new Response(Buffer.from(body, 'base64'), { status, headers });
});
const result = await read(target);
if (result.status === 'ok') {
  send({ status: 'ok', metadata: result.value.metadata, content: result.value.content.toString() });
} else send(result);
