// 隔离浏览器测试通过父进程按任务号触发唤醒。每个命令均在新的执行器进程运行。
import { readFileSync, appendFileSync } from 'node:fs';
import { join } from 'node:path';
import { openFileJobs } from '@nexus/assistant-core';
import { fileAnswerWorker } from '@nexus/ai-api';
import { answers } from './file-launch.mjs';

const { settings, action, input } = JSON.parse(readFileSync(0, 'utf8'));
const jobs = openFileJobs(settings.database);
const config = await answers(settings);
const worker = fileAnswerWorker(jobs, { tenant: 'isolated', assistantId: 'manual' }, settings, config, async request => {
  const response = await fetch(request);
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
