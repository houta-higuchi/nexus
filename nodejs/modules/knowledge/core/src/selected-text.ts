import { limitCode } from './alarm.js';
import { findAlarmLimit, type parseText } from './text.js';

type Document = ReturnType<typeof parseText>;
type Version = Pick<Document, 'fileId' | 'versionId'>;
const words = new Intl.Segmenter('zh-CN', { granularity: 'word' });

function keywords(text: string) {
  const topic = text.replace(/请问|请|核实|手册中|报警|核对|再查|查找|查询|比较|对比|型号|温度|上限|阈值|限值|多少|是|的|[A-Za-z0-9_-]+/g, ' ');
  return [...words.segment(topic)].filter(part => part.isWordLike).map(part => part.segment);
}

export async function searchSelectedText(document: Document, original: string,
  expand: () => Promise<readonly Version[]>) {
  const ids = original.toUpperCase().match(/[A-Z0-9_-]+/g) ?? [];
  const terms = keywords(original);
  if (!terms.length && ids.length === 1 && /^E\d{3}$/.test(ids[0]!)) {
    return { original, source: findAlarmLimit(document, original) };
  }

  const none = { original, source: undefined };
  if (/事故|原因|图纸/.test(original)) return none;
  const { lines, ...file } = document;
  if (!terms.length && !ids.length) {
    if (!/上限|阈值|限值/.test(original)) return none;
    let line = 0;
    for (const [index, text] of lines.entries()) {
      if (!limitCode(text)) continue;
      if (line) return none;
      line = index + 1;
    }
    return line ? { original, source: { ...file, line, blockId: 'line-' + line, excerpt: lines[line - 1]! } } : none;
  }

  let match: { index: number; code: string } | undefined;
  for (const [index, line] of lines.entries()) {
    const header = /^(?:([A-Z0-9]+(?:-[A-Z0-9]+)*) )?(E\d{3}) ([\p{Script=Han} ]{2,64})$/u.exec(line);
    if (!header) continue;
    const [, model, code, label] = header;
    if (model && (/^E\d+$/.test(model) || !/[A-Z]/.test(model) || !/\d/.test(model))) continue;
    if (!ids.every(id => id === model || id === code) || !terms.every(term => label!.includes(term))) continue;
    if (match) return none;
    match = { index, code: code! };
  }
  if (!match) return none;
  const permitted = await expand();
  if (!permitted.some(v => v.fileId === file.fileId && v.versionId === file.versionId)) {
    throw new Error('补全权限不可确认');
  }
  const excerpt = lines[match.index + 1];
  if (!excerpt || limitCode(excerpt) !== match.code) return none;
  const line = match.index + 2;
  return { original, source: { ...file, line, blockId: 'line-' + line, excerpt } };
}
