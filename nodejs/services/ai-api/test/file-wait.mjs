// 显式的隔离样本。无任何外部身份或文件连接。
import { createFileReads } from '@nexus/ai-api';
import { openReadTasks, syntheticLaunches } from '@nexus/assistant-core';
import { findAlarmLimit, openFileProcessing, textParser } from '@nexus/knowledge-core';

import { findPageLimit, pagePreview } from '@nexus/knowledge-core';
import { pageParser, pageSamples, readPageSample } from './page-demo.mjs';

const parser = {
  revision: textParser.revision + (pageParser ? '+' + pageParser.revision : ''),
  parse(input, signal) {
    if (pageParser && ['application/pdf', 'image/png', 'image/jpeg'].includes(input.type)) {
      return pageParser.parse(input, signal);
    }
    return textParser.parse(input);
  },
};
export const samples = [
  ...pageSamples,
  { fileId: 'manual', versionId: 'v3', title: '设备手册' },
  { fileId: 'log', versionId: 'v1', title: '维修记录' },
];
export const sampleLaunches = syntheticLaunches((sub, file) => {
  if (sub !== 'lin') return;
  return samples.find(s => s.fileId === file.fileId && s.versionId === file.versionId)?.title;
});

export async function openFileDemo() {
  const db = process.env.ASSISTANT_TEST_DB;
  if (!db) throw Error('请提供隔离合成数据库 ASSISTANT_TEST_DB');
  const store = openReadTasks(db);
  const processing = openFileProcessing(db, parser);
  await store.migrate();
  await processing.migrate();
  const reads = createFileReads({
    store, processing, launches: sampleLaunches, share: process.env.ASSISTANT_TASK_SCOPE ?? 'file-demo:v1',
    preview: pagePreview,
    find(document, question) {
      if (pageParser && document.parser === pageParser.revision) return findPageLimit(document, question);
      return findAlarmLimit(document, question);
    },
    async check({ userId }) {
      return { subject: userId, allowed: userId === 'lin', remaining: 1 };
    },
    async read(task, file, signal) {
      const [version] = sampleLaunches.resolve(task.userId, [file]);
      if (process.argv[2] === 'pending') return;
      const sample = await readPageSample(version, signal);
      if (sample) return sample;
      const text = file.fileId === 'manual' ? '手册\nE002 上限为 85℃。\nE001 上限为 75℃。' : '合成维修记录';
      return { ...version, bytes: Buffer.from(text), type: 'text/plain' };
    },
    async send(request, _signal, call) {
      const claims = request.parts.filter(p => p.kind === 'result')
        .map(p => JSON.parse(JSON.parse(p.content).text)).filter(Boolean)
        .map(item => ({ kind: 'fact', text: item.excerpt, evidenceIds: [item.evidenceId] }));
      const response = JSON.stringify(claims);
      call.report({ inputTokens: Buffer.byteLength(JSON.stringify(request.parts)), outputTokens: Buffer.byteLength(response) });
      return response;
    },
  });
  return { ...reads, close: async () => { await store.close(); await processing.close(); } };
}

if (import.meta.main) {
  const demo = await openFileDemo();
  try {
    await demo.reconcile();
    await demo.reconcile();
  } finally {
    await demo.close();
  }
}
