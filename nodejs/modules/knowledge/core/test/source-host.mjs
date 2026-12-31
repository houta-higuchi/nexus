// Only HTTP crosses the anonymous pipe. PostgreSQL and RabbitMQ use real isolated connections.
import { createInterface } from 'node:readline';
import { openSourceConsumer } from '@nexus/knowledge-core';

const lines = createInterface({ input: process.stdin })[Symbol.asyncIterator]();
const receive = async () => JSON.parse((await lines.next()).value);
const send = frame => process.stdout.write(JSON.stringify(frame) + '\n');
const { database, config, command } = await receive();
const consumer = openSourceConsumer(database, config, async request => {
  send({
    url: request.url, method: request.method, headers: Object.fromEntries(request.headers),
    body: Buffer.from(await request.arrayBuffer()).toString('base64'),
  });
  const { status, headers, body } = await receive();
  request.signal.throwIfAborted();
  return new Response(Buffer.from(body, 'base64'), { status, headers });
});
try {
  await consumer.migrate();
  if (command === 'resolve') {
    const versions = await consumer.resolve('history', {
      allowsBase: async id => id === 'history',
      async allowsVersion(fileId, versionId) {
        send({ fileId, versionId });
        return (await receive()).allowed;
      },
    });
    send({ result: versions ? { status: 'ready', versions } : { status: 'paused' } });
  } else if (command === 'periodic') {
    const result = await new Promise((resolve, reject) => {
      const stop = consumer.schedule(10, value => {
        stop();
        if (value) resolve(value);
        else reject(Error('periodic'));
      });
    });
    send({ result });
  } else {
    send({ result: command === 'start' ? await consumer.start() : await consumer.consume() });
  }
} catch (failure) {
  // Only stage and code, never token-bearing requests, connection strings or response bodies.
  const position = failure.stack?.split('\n').slice(1).find(line => line.includes('/knowledge/core/'));
  const location = position?.match(/([a-z-]+\.m?js:\d+:\d+)/)?.[1];
  process.stderr.write(JSON.stringify({ type: failure.name, code: failure.code, location }) + '\n');
  send({ result: { status: 'failed' } });
} finally {
  await consumer.close();
  process.stdin.destroy();
}
