// T16 只允许测试父进程控制合成来源和通知。浏览器仍走同源 API。
import { createFileReads } from '@nexus/ai-api';
import { openReadTasks, syntheticLaunches } from '@nexus/assistant-core';
import { createSourceSync, findPageLimit, openFileProcessing, pagePreview } from '@nexus/knowledge-core';
import { pageParser, preparePageSamples } from './page-demo.mjs';

export async function milestone() {
  const { ASSISTANT_TEST_DB: db, ASSISTANT_TASK_SCOPE: share } = process.env;
  if (!process.send || !share || !db || !pageParser) throw Error('需要隔离的里程碑测试进程');
  const readSample = import.meta.main && await preparePageSamples();
  const store = openReadTasks(db);
  const processing = openFileProcessing(db, pageParser);
  await store.migrate();
  await processing.migrate();

  let current = 'v3';
  const versions = ['v2', 'v3'];
  const ready = new Set(['v2']);
  let revoked = false;
  const allowed = (user, fileId, version) =>
    user === 'lin' && fileId === 'pdf' && versions.includes(version) && !(revoked && version === 'v3');
  const launches = syntheticLaunches((user, { fileId, versionId }) =>
    allowed(user, fileId, versionId) ? '图文手册' : undefined);
  const metadata = { type: 'pdf', origin: 'file', tags: [], directories: [] };
  const source = createSourceSync({
    tenant: share, revision: () => versions.length,
    read: async () => ({
      tenant: share, complete: true, revision: versions.length, files: [
        { ...metadata, fileId: 'pdf', current, versions, name: '图文手册' },
        { ...metadata, fileId: 'private', current: 'v3', versions: ['v3'], name: '受限手册' },
      ],
    }),
    bases: () => [{ id: 'line', name: '设备', policy: 'current',
      include: ['pdf', 'private'], exclude: [], rules: [] }],
    access: { allowsBase: user => user === 'lin', allowsVersion: (user, _, id, v) => allowed(user, id, v) },
  });
  await source.reconcile();
  const reads = [];
  const sent = [];
  const { readTasks, reconcile } = createFileReads({
    launches, source, store, processing, share, find: findPageLimit, preview: pagePreview,
    async check({ userId }) { return { subject: userId, allowed: userId === 'lin', remaining: 1 }; },
    async read(task, file, signal) {
      reads.push({ runId: task.runId, ...file });
      const [version] = launches.resolve(task.userId, [file]);
      if (ready.has(file.versionId)) return readSample(version, signal);
    },
    async send(request, _, call) {
      sent.push(request.parts);
      const result = request.parts.find(part => part.kind === 'result');
      const { evidenceId, excerpt } = JSON.parse(JSON.parse(result.content).text);
      call.report({ inputTokens: 300, outputTokens: 32 });
      return JSON.stringify([{ kind: 'fact', text: excerpt, evidenceIds: [evidenceId] }]);
    },
  });
  process.on('message', async action => {
    if (action === 'publish') {
      current = 'v4';
      versions.push(current);
      await source.reconcile();
    } else if (action === 'revoke') {
      revoked = true;
    } else if (import.meta.main && action === 'ready-v4') {
      // 模拟漏发，直到下一轮扫描才发现新版本就绪。
      ready.add('v4');
    } else if (import.meta.main && action === 'complete-v3') {
      ready.add('v3');
      await Promise.all([reconcile(), reconcile()]);
      await reconcile();
    } else if (import.meta.main && action === 'scan') {
      await reconcile();
    } else throw Error('未知测试操作');
    process.send({ reads: reads.splice(0), sent: sent.splice(0) });
  });
  return { launches, readTasks, knowledge: source.directory,
    samples: versions.map(versionId => ({ fileId: 'pdf', versionId, title: '图文手册' })) };
}

if (import.meta.main) await milestone();
