// 仅由隔离的 .NET TestServer 夹具通过匿名管道启动。每个进程只处理一次操作。
import { createInterface } from 'node:readline';
import { onlineFileReader, delegatedRead, machineToken, taskExecutor, taskSubmitter } from '@nexus/file-access';

const pipe = createInterface({ input: process.stdin });
const lines = pipe[Symbol.asyncIterator]();

async function read() {
  const { value, done } = await lines.next();
  if (done) throw Error('TestServer disconnected');
  return JSON.parse(value);
}

function write(frame) {
  process.stdout.write(JSON.stringify(frame) + '\n');
}

async function send(request) {
  write({
    url: request.url, method: request.method, headers: Object.fromEntries(request.headers),
    body: Buffer.from(await request.arrayBuffer()).toString('base64'),
  });
  const { status, headers, body } = await read();
  request.signal.throwIfAborted();
  return new Response(Buffer.from(body, 'base64'), { status, headers });
}

async function invoke({ origin, operation, config, input }) {
  const settings = { ...config, origin };
  switch (operation) {
    case 'onlineContent': {
      const reader = onlineFileReader({ ...config, authority: origin }, async () => input.machine, send);
      const result = await reader.content({ userToken: input.userToken, selection: [input.version] }, input.version);
      return result && { callId: result.callId, chainId: result.chainId, content: await new Response(result.value).text() };
    }
    case 'machineToken': return machineToken(settings, send)();
    case 'delegatedRead': return delegatedRead(settings, send)(input);
    case 'taskSubmitter': return taskSubmitter(settings, send)(input.taskId, input.userToken);
    case 'taskExecutor': return taskExecutor(settings, send)(input, AbortSignal.timeout(5000));
    default: throw Error('Unknown operation');
  }
}

try {
  write({ value: await invoke(await read()) });
} catch (error) {
  if (error.message !== 'IAM unavailable') throw error;
  write({ value: 'unavailable' });
}
