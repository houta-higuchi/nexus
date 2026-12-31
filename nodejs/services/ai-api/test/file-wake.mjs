// 隔离浏览器测试通过父进程按任务号触发唤醒。每个命令均在新的执行器进程运行。
import { AsyncLocalStorage } from 'node:async_hooks';
import { setTimeout as delay } from 'node:timers/promises';
import { writeSync, readFileSync, appendFileSync, existsSync } from 'node:fs';
import { join } from 'node:path';
import { openFileJobs } from '@nexus/assistant-core';
import { fileAnswerWorker } from '@nexus/ai-api';
import { answers } from './file-launch.mjs';

const { settings, action, input } = JSON.parse(readFileSync(0, 'utf8'));
const jobs = openFileJobs(settings.database);
const task = new AsyncLocalStorage();
const directory = settings.launch.modelDirectory;
const config = await answers(settings, action === 'interrupt-parse' ? async document => {
  // 真实 PDF 解析器已经产生原版文字，尚未写入 Knowledge。强制退出以保留实际租约。
  appendFileSync(join(directory, 'steps'), action + '\n', { mode: 0o600 });
  const signal = AbortSignal.timeout(20000);
  while (!existsSync(join(directory, 'fault')) || readFileSync(join(directory, 'fault'), 'utf8') !== 'continue')
    await delay(100, null, { signal });
  writeSync(1, JSON.stringify({ taskId: task.getStore(), versionId: document.versionId }));
  process.exit(0);
} : undefined);
const record = (name, data) => appendFileSync(join(directory, name), JSON.stringify(data) + '\n', { mode: 0o600 });
// Link the isolated receiver's evidence to the actual wake, without sending task identity to the model.
const receive = config.model.send;
config.model.send = async (request, ...args) => {
  record('worker-model', {
    taskId: task.getStore(),
    evidenceIds: request.parts.filter(p => p.kind === 'document').map(p => JSON.parse(p.content).evidenceId),
  });
  return receive(request, ...args);
};
const probe = action.startsWith('probe:') && action.slice(6);
if (probe) {
  // Only this isolated receiver accepts rerank requests. The ordinary file Q&A path stays disabled.
  config.rerank = {
    ...config.model, purpose: 'rerank',
    deployments: [{ ...config.model.deployments[0], capabilities: ['rerank'] }],
    routes: [{ purpose: 'rerank', selection: 'auto', deployments: ['isolated'] }],
    async send(request) {
      record('rerank', { purpose: request.purpose, parts: request.parts });
      return request.parts.slice(1).map((_, i) => i);
    },
  };
}
let admissionInterrupted = false;
const worker = fileAnswerWorker(jobs, { tenant: 'isolated', assistantId: 'manual' }, settings, config, async request => {
  const operation = request.url.endsWith('/file-qa-decisions') && (await request.clone().json()).entry.api;
  const block = action === 'before-model' && operation === 'FileQa.Model';
  const response = await fetch(request);
  if (action === 'lose-admission' && request.url.endsWith('/v1/decisions') && response.ok) {
    await response.body?.cancel();
    admissionInterrupted = true;
    throw Error('admission response lost');
  }
  if (probe && operation) record('operations', { operation, status: response.status,
    requestId: response.headers.get('x-correlation-id') });
  if (request.headers.has('X-Nexus-Call-Id')) record('worker-calls', {
    method: request.method, path: new URL(request.url).pathname,
    taskId: request.headers.get('X-Nexus-Task-Id'), callId: request.headers.get('X-Nexus-Call-Id'), status: response.status,
  });
  if ((block || probe && operation === 'FileQa.' + probe) && response.ok) {
    // Drain the response before pausing so the network deadline does not race the administrative request.
    const result = new Response(await response.arrayBuffer(), { headers: response.headers, status: response.status });
    appendFileSync(join(directory, 'steps'), action + '\n', { mode: 0o600 });
    const signal = AbortSignal.timeout(20000);
    while (!existsSync(join(directory, 'fault')) || readFileSync(join(directory, 'fault'), 'utf8') !== 'continue')
      await delay(100, null, { signal });
    return result;
  }
  const path = new URL(request.url).pathname;
  appendFileSync(join(settings.launch.modelDirectory, 'steps'), path.split('/').pop() + ' ' + response.status + '\n', { mode: 0o600 });
  if (/\/qa\/content$/.test(path) || path.includes('/index/'))
    appendFileSync(join(settings.launch.modelDirectory, 'reads'), path + ' ' + response.status + '\n', { mode: 0o600 });
  return response;
});
try {
  const pending = await worker.pending();
  const messages = action === 'reconcile' ? pending : input;
  let notification;
  const publish = action === 'notify-ready' ? async message => { notification = message; } : undefined;
  const result = action === 'pending' ? pending : await Promise.all(messages.map(message =>
    task.run(message.taskId, () => worker.wake(message, undefined, publish))));
  if (publish && (!notification || result.some(Boolean))) throw Error('未能独立通知解析完成');
  console.log(JSON.stringify(notification ?? result));
} catch (error) {
  if (!admissionInterrupted || error.message !== 'IAM unavailable') throw error;
  console.log(JSON.stringify('unavailable'));
} finally {
  await jobs.close();
  await config.processing.close();
}
