import type { FileInput } from './processing.js';
import { createHash } from 'node:crypto';

interface TextFile {
  fileId: string;
  versionId: string;
  title: string;
}

// 仅处理小型、已解码的文本。保留空行和换行前的原文，位置从 1 开始。
export function parseText(file: TextFile, text: string) {
  if (!text || Buffer.byteLength(text) > 1_048_576 || text.includes('\0')) {
    throw new Error('文本不可用或超出限制');
  }
  const parser = 'text-lines-v1';
  const parseId = createHash('sha256').update(parser).update(text).digest('hex');
  return Object.freeze({ ...file, parseId, parser, lines: Object.freeze(text.split(/\r\n?|\n/)) });
}

export function findAlarmLimit(document: ReturnType<typeof parseText>, question: string) {
  const codes = question.toUpperCase().match(/\bE\d{3}\b/g);
  if (codes?.length !== 1) return;
  if (!/上限|阈值|限值/.test(question) && !/^E\d{3}[?？]?$/i.test(question.trim())) return;
  const { lines, ...file } = document;
  const matches = lines.flatMap((excerpt, index) => {
    const code = /^(E\d{3}) 上限为 \d{1,4}(?:\.\d{1,3})?℃。$/.exec(excerpt)?.[1];
    return code === codes[0] ? [{ ...file, line: index + 1, blockId: 'line-' + (index + 1), excerpt }] : [];
  });
  if (matches.length === 1) return matches[0];
}

export const sampleManual = parseText(
  { fileId: 'sample-manual', versionId: 'v3', title: '合成设备手册' },
  '温度报警阈值\nE002 上限为 85℃。\nE001 上限为 75℃。',
);
export * from './membership.js';
export * from './processing.js';

export const textParser = {
  revision: 'text-lines-v1',
  parse({ fileId, versionId, title, type, bytes }: FileInput) {
    if (type !== 'text/plain' || !(bytes instanceof Uint8Array) || bytes.length > 1_048_576) {
      throw new Error('文本格式或大小不符合要求');
    }
    return parseText({ fileId, versionId, title }, new TextDecoder('utf-8', { fatal: true }).decode(bytes));
  },
};
