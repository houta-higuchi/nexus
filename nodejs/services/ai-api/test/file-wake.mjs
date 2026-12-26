// 隔离浏览器测试通过父进程按任务号触发唤醒。每个命令均在新的执行器进程运行。
import { setTimeout as delay } from 'node:timers/promises';
import { readFileSync, appendFileSync, existsSync } from 'node:fs';
import { join } from 'node:path';
import { openFileJobs } from '@nexus/assistant-core';
import { fileAnswerWorker } from '@nexus/ai-api';
import { answers } from './file-launch.mjs';

const { settings, action, input } = JSON.parse(readFileSync(0, 'utf8'));
const jobs = openFileJobs(settings.database);
const config = await answers(settings);
const worker = fileAnswerWorker(jobs, { tenant: 'isolated', assistantId: 'manual' }, settings, config, async request => {
  const block = action === 'before-model' && request.url.endsWith('/file-qa-decisions') &&
    (await request.clone().json()).entry.api === 'FileQa.Model';
  const response = await fetch(request);
  if (block && response.ok) {
    const directory = settings.launch.modelDirectory;
    appendFileSync(join(directory, 'steps'), 'before-model\n', { mode: 0o600 });
    const signal = AbortSignal.timeout(20000);
    while (!existsSync(join(directory, 'fault'))) await delay(100, null, { signal });
    if (readFileSync(join(directory, 'fault'), 'utf8') !== 'continue') throw Error('取消外发');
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
  const result = action === 'pending' ? pending : await Promise.all(messages.map(message => worker.wake(message)));
  console.log(JSON.stringify(result));
} finally {
  await jobs.close();
  await config.processing.close();
}
