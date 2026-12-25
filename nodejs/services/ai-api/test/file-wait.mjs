// 显式的隔离样本。无任何外部身份或文件连接。
import { readFile } from 'node:fs/promises';
import { createFileReads } from '@nexus/ai-api';
import { openReadTasks, syntheticLaunches } from '@nexus/assistant-core';
import { findStructuredLimit, findTableRow, openFileProcessing, tableParser, structuredParser, findPageLimit, pagePreview } from '@nexus/knowledge-core';
import { pageParser, pageSamples, preparePageSamples } from './page-demo.mjs';

const parser = {
  revision: structuredParser.revision + '+' + tableParser.revision + (pageParser ? '+' + pageParser.revision : ''),
  parse(input, signal) {
    if (pageParser && ['application/pdf', 'image/png', 'image/jpeg'].includes(input.type)) {
      return pageParser.parse(input, signal);
    }
    if (input.type.startsWith('text/csv') || input.type === 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet') {
      return tableParser.parse(input, signal);
    }
    return structuredParser.parse(input, signal);
  },
};
export const samples = [
  ...pageSamples,
  { fileId: 'word', versionId: 'v4', title: '温控 Word' },
  { fileId: 'slides', versionId: 'v6', title: '温控 PPTX' },
  { fileId: 'markdown', versionId: 'v8', title: '温控 Markdown' },
  { fileId: 'manual', versionId: 'v3', title: '设备手册' },
  { fileId: 'log', versionId: 'v1', title: '维修记录' },
  { fileId: 'pressure', versionId: 'v2', title: '压力表' },
  { fileId: 'readings', versionId: 'v7', title: '测量明细' },
];
export const sampleLaunches = syntheticLaunches((sub, file) => {
  if (sub !== 'lin') return;
  return samples.find(s => s.fileId === file.fileId && s.versionId === file.versionId)?.title;
});

export async function openFileDemo(readPageSample) {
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
      return document.parser === tableParser.revision ? findTableRow(document, question) : findStructuredLimit(document, question);
    },
    async check({ userId }) {
      return { subject: userId, allowed: userId === 'lin', remaining: 1 };
    },
    async read(task, file, signal) {
      const [version] = sampleLaunches.resolve(task.userId, [file]);
      if (process.argv[2] === 'pending') return;
      const sample = readPageSample?.(version, signal);
      if (sample) return sample;
      if (file.fileId === 'word') return {
        ...version, type: 'application/vnd.openxmlformats-officedocument.wordprocessingml.document',
        bytes: await readFile(new URL('./limits.docx', import.meta.url)),
      };
      if (file.fileId === 'slides') return {
        ...version, type: 'application/vnd.openxmlformats-officedocument.presentationml.presentation',
        bytes: await readFile(new URL('./limits.pptx', import.meta.url)),
      };
      if (file.fileId === 'markdown') return {
        ...version, type: 'text/markdown',
        bytes: Buffer.from('# 设备\n' + '示例。\n'.repeat(500) + '\n## 温控\n\nE001 上限为 79℃。'),
      };
      if (file.fileId === 'pressure') return {
        ...version, type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',
        bytes: await readFile(new URL('./pressure.xlsx', import.meta.url)),
      };
      if (file.fileId === 'readings') return {
        ...version, type: 'text/csv', bytes: Buffer.from('编号,读数,单位\nE002,70,"跨\n行"\nE001,76.2,kPa'),
      };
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
  const demo = await openFileDemo(await preparePageSamples());
  try {
    await demo.reconcile();
    await demo.reconcile();
  } finally {
    await demo.close();
  }
}
