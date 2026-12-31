import { markdownClassifier } from './structured.js';
import { alarmCode, limitCode } from './alarm.js';
import type { FileInput } from './processing.js';
import { createHash } from 'node:crypto';

interface TextFile {
  fileId: string;
  versionId: string;
  title: string;
}

// 仅处理小型、已解码的文本。保留空行和换行前的原文，位置从 1 开始。
export function parseText(file: TextFile, text: string, markdown = false) {
  if (!text || Buffer.byteLength(text) > 1_048_576 || text.includes('\0')) {
    throw new Error('文本不可用或超出限制');
  }
  const parser = markdown ? 'markdown-lines-v2' : 'text-lines-v1';
  const parseId = createHash('sha256').update(parser).update(text).digest('hex');
  const raw = text.split(/\r\n?|\n/);
  const classify = markdownClassifier();
  const lines = Object.freeze(markdown ? raw.map(value => classify(value).kind === 'hidden' ? '' : value) : raw);
  return Object.freeze({ ...file, parseId, parser, lines });
}

// Keep the original lines for disclosure accounting. Only an adjacent ATX heading may extend a citation.
export function selectedLines(document: ReturnType<typeof parseText>) {
  const { lines: raw, ...file } = document;
  const classify = markdownClassifier();
  const headings = new Map<number, number>();
  let heading = 0;
  let size = 0;
  const lines = file.parser !== 'markdown-lines-v2' ? raw : raw.map((value, index) => {
    const { kind } = classify(value);
    if (kind === 'heading') {
      heading = index + 1;
      size = 0;
    }
    size += Buffer.byteLength(value);
    if (kind === 'text' && value.trim() && heading && index - heading < 99 && size <= 65536)
      headings.set(index + 1, heading);
    if (kind === 'code' || kind === 'text' && value.trim()) heading = 0;
    return kind === 'text' ? value : '';
  });
  function source(line: number) {
    return { ...file, first: headings.get(line) ?? line, line, blockId: 'line-' + line, excerpt: lines[line - 1]! };
  }
  return { lines, source };
}

export function findAlarmLimit(document: ReturnType<typeof parseText>, question: string) {
  const requested = alarmCode(question);
  if (!requested) return;
  const { lines, source } = selectedLines(document);
  const matches = lines.flatMap((value, index) => limitCode(value) === requested ? [index + 1] : []);
  if (matches.length === 1) return source(matches[0]!);
}

export const sampleManual = parseText(
  { fileId: 'sample-manual', versionId: 'v3', title: '合成设备手册' },
  '温度报警阈值\nE002 上限为 85℃。\nE001 上限为 75℃。',
);

export const textParser = {
  revision: 'text-lines-v1+markdown-lines-v2',
  parse({ fileId, versionId, title, type, bytes }: FileInput) {
    if (type !== 'text/plain' && type !== 'text/markdown' || !(bytes instanceof Uint8Array) || bytes.length > 1_048_576) {
      throw new Error('文本格式或大小不符合要求');
    }
    return parseText({ fileId, versionId, title }, new TextDecoder('utf-8', { fatal: true }).decode(bytes), type === 'text/markdown');
  },
};
