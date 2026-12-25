// 只接受测试父进程提供的固定样本。文件和私有范围均只属于本次测试的合成用户。
import { randomUUID } from 'node:crypto';
import { createFileReads } from '@nexus/ai-api';
import { openReadTasks, syntheticLaunches } from '@nexus/assistant-core';
import { createKnowledgeDirectory, findAlarmLimit, openFileProcessing, textParser } from '@nexus/knowledge-core';

export async function attachments() {
  const { ASSISTANT_TEST_DB: db, ASSISTANT_TASK_SCOPE: scope } = process.env;
  if (!process.send || !db || !scope) throw Error('需要独立测试进程和隔离数据库');
  const store = openReadTasks(db);
  const processing = openFileProcessing(db, textParser);
  await store.migrate();
  await processing.migrate();
  const owner = 'lin';
  const share = 'private:' + scope + ':' + owner;
  const originals = new Map();
  function lookup(sub, { fileId, versionId }) {
    const file = originals.get(fileId);
    if (sub === owner && file?.versionId === versionId) return file;
  }
  const launches = syntheticLaunches((sub, version) => lookup(sub, version)?.title);
  const { readTasks, reconcile } = createFileReads({
    store, processing, launches, share, find: findAlarmLimit,
    async check({ userId }) {
      return { subject: userId, allowed: userId === owner, remaining: 1 };
    },
    async read(task, version) { return lookup(task.userId, version); },
    async send(request, _, call) {
      const result = request.parts.find(part => part.kind === 'result');
      const { evidenceId, excerpt } = JSON.parse(JSON.parse(result.content).text);
      call.report({ inputTokens: 300, outputTokens: 32 });
      return JSON.stringify([{ kind: 'fact', text: excerpt, evidenceIds: [evidenceId] }]);
    },
  });
  // 即使规则匹配全部文本并允许两个用户访问，临时来源也不能进入企业候选。
  const knowledge = createKnowledgeDirectory(() => {
    const metadata = { type: 'txt', current: 'v1', versions: ['v1'], tags: [], directories: [] };
    return {
      files: [{ ...metadata, fileId: 'public', origin: 'file' },
        ...Array.from(originals.keys(), fileId => ({ ...metadata, fileId, origin: 'temporary' }))],
      bases: [{ id: 'all', name: '全部文本', include: [], exclude: [], policy: 'current',
        rules: [{ id: 'texts', revision: 1, types: ['txt'] }] }],
    };
  }, { allowsBase: () => true, allowsVersion: () => true });
  const issue = version => launches.issue({ sub: owner, source: 'File', target: 'Assistant', files: [version] });
  process.on('message', async action => {
    if (action.create === '合成附件\nE001 上限为 69℃。') {
      const version = { fileId: randomUUID(), versionId: 'v1' };
      originals.set(version.fileId, { ...version, title: 'private.txt', type: 'text/plain', bytes: Buffer.from(action.create) });
      process.send(issue(version));
    } else if (action.reuse) {
      process.send(issue(action.reuse));
    } else if (action.download) {
      process.send(lookup(action.user, action.download)?.bytes.toString() ?? null);
    } else if (action === 'membership') {
      process.send(knowledge.resolve('chen', 'general', ['all']));
    } else if (action.expire) {
      const version = action.expire;
      if (!lookup(owner, version)) throw Error('未登记的合成附件');
      originals.delete(version.fileId);
      await processing.forget({ ...version, share });
      process.send('expired');
    } else if (action === 'process') {
      await reconcile();
      process.send('ready');
    } else throw Error('未知附件样本');
  });
  return { launches, readTasks, knowledge };
}
