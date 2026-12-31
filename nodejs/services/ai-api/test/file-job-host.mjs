// Private TestServer pipe. Only the test transport sees bearer credentials.
import { createInterface } from 'node:readline';
import { openFileJobs } from '@nexus/assistant-core';
import { registerFileJobVerification, fileJobSite, fileJobWorker } from '@nexus/ai-api';
import fastify from 'fastify';

const pipe = createInterface({ input: process.stdin });
const lines = pipe[Symbol.asyncIterator]();
const read = async () => JSON.parse((await lines.next()).value);
const write = frame => process.stdout.write(JSON.stringify(frame) + '\n');
const settings = await read();
const { db, authority, issuer, file, submit, worker, issue, online, verifier, sourceRevision, targetRevision } = settings;
const jobs = openFileJobs(db);
const api = fastify({ trustProxy: true });
registerFileJobVerification(api, { authority, revision: sourceRevision, ...verifier }, jobs.verify, send);
await api.ready();
const config = { authority, issuer, file, sourceRevision, targetRevision };
const site = fileJobSite(jobs, config, submit, online, send);
const run = fileJobWorker(jobs, config, worker, issue, async (_, stream) => {
  if (await new Response(stream).text() !== 'manual 2') throw Error('wrong version');
  return 'processed V3';
}, send);

async function send(request) {
  write({ url: request.url, method: request.method, headers: Object.fromEntries(request.headers),
    body: Buffer.from(await request.arrayBuffer()).toString('base64') });
  let reply = await read();
  while (reply.command) {
    await dispatch(reply);
    reply = await read();
  }
  request.signal.throwIfAborted();
  return new Response(reply.status === 204 ? null : Buffer.from(reply.body, 'base64'), reply);
}

async function invoke({ command, input }) {
  switch (command) {
    case 'submit':
      await jobs.migrate();
      return site.submit({ runId: input.runId, selection: [input.version] }, input.token);
    case 'pending': return jobs.pending();
    case 'cancel': return jobs.cancel(input.taskId, input.actor);
    case 'verify': {
      const reply = await api.inject({ method: 'POST', url: input.path, payload: input.body,
        headers: { 'content-type': 'application/json', 'x-forwarded-proto': 'https', authorization: input.authorization } });
      return reply.statusCode;
    }
    case 'run': return run(input);
    case 'result': return site.result(input.taskId, input.token);
    case 'close': return true;
    default: throw Error();
  }
}

async function dispatch(frame) {
  try { write({ value: await invoke(frame) }); }
  catch (error) {
    if (frame.command === 'run' && error.message === 'File unavailable') write({ value: 'unavailable' });
    else write({ failure: frame.command });
  }
}

write({ value: true });
for (;;) {
  const next = await read();
  await dispatch(next);
  if (next.command === 'close') break;
}
await api.close();
await jobs.close();
pipe.close();
