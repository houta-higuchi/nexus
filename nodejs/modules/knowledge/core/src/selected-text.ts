import { findPageLimit, pdfCoverage, pdfTextRevision, type SelectedDocument } from './pages.js';
import { limitCode } from './alarm.js';
import { selectedLines, type parseText } from './text.js';
import { readSelectedClause } from './selected-clause.js';

type Document = ReturnType<typeof parseText>;
type Version = Pick<Document, 'fileId' | 'versionId'>;
const words = new Intl.Segmenter('zh-CN', { granularity: 'word' });

function keywords(text: string) {
  const topic = text.replace(/请问|请|核实|手册中|报警|核对|再查|查找|查询|比较|对比|型号|温度|上限|阈值|限值|多少|是|的|[A-Za-z0-9_-]+/g, ' ');
  return [...words.segment(topic)].filter(part => part.isWordLike).map(part => part.segment);
}

export async function searchSelectedText(document: Document, original: string,
  expand: () => Promise<readonly Version[]>) {
  const none = { original, source: undefined };
  if (/事故|原因|图纸/.test(original)) return none;
  const query = original
    .replace(/^(?:请)?(?:更正为|改为|改成)\s*(?=E\d{3}\b)/gim, '')
    .replace(/^(?:请)?(?:仅|只)?(?:列出|显示|给出)条款[。！]?$/gm, '')
    .replace(/(?:和|及)?适用范围|(?:两版|多版|不同版本)手册|所选资料|有何差异|条款|差异|区别/g, ' ');
  const ids = query.toUpperCase().match(/[A-Z0-9_-]+/g) ?? [];
  const terms = keywords(query);
  const { lines, source } = selectedLines(document);
  const direct = [];
  const metric = query.match(/温度|压力|电压|电流|转速|上限|下限|保养周期|检修周期/g) ?? [];
  if (ids.length || terms.length || metric.length || /阈值|限值/.test(query)) {
    for (const [index, excerpt] of lines.entries()) {
      const clause = readSelectedClause(excerpt);
      if (!clause) continue;
      const name = clause.subject + clause.metric;
      if (!ids.every(id => clause.subject.split(' ').includes(id)) ||
          !terms.every(term => name.includes(term)) ||
          !metric.every(word => clause.metric.includes(word)) ||
          (/阈值|限值/.test(query) && !clause.metric.endsWith('上限'))) continue;
      if (direct.length) return none;
      direct.push(source(index + 1));
    }
  }
  if (direct.length || !terms.length && ids.length <= 1) return { original, source: direct[0] };

  // 相邻段落只支持原有的温度上限格式。
  if (metric.some(word => !'温度上限'.includes(word))) return none;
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
  if (!permitted.some(v => v.fileId === document.fileId && v.versionId === document.versionId)) {
    throw new Error('补全权限不可确认');
  }
  const excerpt = lines[match.index + 1];
  if (!excerpt || limitCode(excerpt) !== match.code) return none;
  return { original, source: source(match.index + 2) };
}

// 在同一选版查询内按已验证的解析修订选择定位方式。
export async function findSelectedEvidence(document: SelectedDocument, query: string, expand: () => Promise<Version[]>) {
  if ('pages' in document) {
    if (document.parser !== pdfTextRevision || document.kind !== 'page') return;
    return { source: findPageLimit(document, query), coverage: pdfCoverage(document) };
  }
  const { source } = await searchSelectedText(document, query, expand);
  return { source, lines: document.lines };
}
