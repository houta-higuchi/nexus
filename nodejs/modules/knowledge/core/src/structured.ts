import { alarmCode } from './alarm.js';
import { child, officeParts, type Element } from './office.js';
import { createHash } from 'node:crypto';
import { UnsupportedFormat, type FileInput } from './processing.js';

const revision = 'structured-v1';
const office = 'application/vnd.openxmlformats-officedocument.';
type Position = { kind: 'slide'; page: number; objectId: number; objectName: string } |
  { kind: 'lines'; line: number; headings: string[] } |
  { kind: 'section'; headings: string[]; paragraph: number; table?: number; row?: number; column?: number };

interface Block {
  kind: 'text' | 'heading' | 'code' | 'list' | 'cell' | 'object';
  list?: { id: string; level: number };
  position: Position;
  text: string;
}

function shortLabel(value: string) {
  return Array.from(value.trim().slice(0, 256)).slice(0, 128).join('');
}

function updateHeading(path: string[], level: number, title: string) {
  path.length = level - 1;
  path.push(shortLabel(title));
}

export function markdownClassifier() {
  let fence: string | undefined;
  let comment = false;
  return (value: string) => {
    // 混有注释的行不能可靠映射为连续原文，整行排除，保留原行号。
    if (!fence && (comment || value.includes('<!--'))) {
      let offset = 0;
      while (offset < value.length) {
        const token = comment ? '-->' : '<!--';
        const start = value.indexOf(token, offset);
        if (start < 0) break;
        comment = !comment;
        offset = start + token.length;
      }
      return { kind: 'hidden' as const };
    }
    const marker = /^ {0,3}(`{3,}|~{3,})(.*)$/.exec(value);
    if (fence || marker) {
      if (!fence) fence = marker![1];
      else if (marker?.[1]?.startsWith(fence) && !marker[2]?.trim()) fence = undefined;
      return { kind: 'code' as const };
    }
    const heading = /^ {0,3}(#{1,6})[ \t]+(.+)$/.exec(value);
    return heading ? { kind: 'heading' as const, heading } : { kind: 'text' as const };
  };
}

function* textBlocks(bytes: Uint8Array, markdown: boolean): Generator<Block> {
  if (bytes.length > 1_048_576) throw Error('文本过大');
  const text = new TextDecoder('utf-8', { fatal: true }).decode(bytes);
  if (text.includes('\0')) throw Error('文本无效');
  const headings: string[] = [];
  const classify = markdownClassifier();
  for (const [index, value] of text.split(/\r\n?|\n/).entries()) {
    if (!value) continue;
    const { kind, heading } = markdown ? classify(value) : { kind: 'text' as const, heading: undefined };
    if (kind === 'hidden') continue;
    if (heading) updateHeading(headings, heading[1]!.length, heading[2]!);
    yield { kind, text: value, position: { kind: 'lines', line: index + 1, headings: headings.filter(Boolean) } };
  }
}

function invalid(): never { throw Error('文档结构无效'); }

function inline(node: Element, prefix: string): string {
  if (node.name === prefix + 't') return node.text;
  if (node.name === prefix + 'tab') return '\t';
  if (node.name === prefix + 'br') return '\n';
  if (node.name === 'w:drawing' || node.name === 'w:del') return '';
  const text = node.children.map(c => inline(c, prefix)).join('');
  return node.name === 'a:p' ? text + '\n' : text;
}

function* wordBlocks(bytes: Uint8Array, signal: AbortSignal): Generator<Block> {
  const read = officeParts(bytes, signal, /^word\/document\.xml$/);
  const body = child(read('word/document.xml', 'w:document'), 'w:body') ?? invalid();
  const headings: string[] = [];
  let paragraph = 0;
  let table = 0;
  for (const node of body.children) {
    if (node.name === 'w:p') {
      paragraph++;
      const text = inline(node, 'w:');
      if (!text.trim()) continue;
      const props = child(node, 'w:pPr');
      const style = props && child(props, 'w:pStyle')?.attrs['w:val'];
      const outline = props && child(props, 'w:outlineLvl')?.attrs['w:val'];
      const level = outline !== undefined ? Number(outline) + 1 : Number(/^Heading([1-9])$/i.exec(style ?? '')?.[1]);
      const numbering = props && child(props, 'w:numPr');
      const id = numbering && child(numbering, 'w:numId')?.attrs['w:val'];
      const list = numbering && id && id !== '0' ? { id, level: Number(child(numbering, 'w:ilvl')?.attrs['w:val'] ?? 0) } : undefined;
      if (list && (!Number.isInteger(list.level) || list.level < 0 || list.level > 8)) invalid();
      const heading = Number.isInteger(level) && level >= 1 && level <= 9;
      if (heading) updateHeading(headings, level, text);
      const kind = heading ? 'heading' : list || /^List(Bullet|Number)/.test(style ?? '') ? 'list' : 'text';
      yield { kind, list, text, position: { kind: 'section', headings: headings.filter(Boolean), paragraph } };
    } else if (node.name === 'w:tbl') {
      table++;
      let row = 0;
      for (const tr of node.children.filter(c => c.name === 'w:tr')) {
        row++;
        let column = 1;
        for (const cell of tr.children.filter(c => c.name === 'w:tc')) {
          let part = 0;
          for (const p of cell.children.filter(c => c.name === 'w:p')) {
            yield { kind: 'cell', text: inline(p, 'w:'), position: {
              kind: 'section', headings: headings.filter(Boolean), paragraph: ++part, table, row, column,
            } };
          }
          const props = child(cell, 'w:tcPr');
          const span = Number(props && child(props, 'w:gridSpan')?.attrs['w:val'] || 1);
          if (!Number.isInteger(span) || span < 1 || span > 16384) invalid();
          column += span;
        }
      }
    }
  }
}

function* objects(node: Element): Generator<Element> {
  for (const shape of node.children) {
    if (shape.name === 'p:grpSp') yield* objects(shape);
    else if (['p:sp', 'p:pic', 'p:graphicFrame', 'p:cxnSp'].includes(shape.name)) yield shape;
  }
}

function* slideBlocks(bytes: Uint8Array, signal: AbortSignal): Generator<Block> {
  const read = officeParts(bytes, signal, /^ppt\/(presentation\.xml|_rels\/presentation\.xml\.rels|slides\/slide\d+\.xml)$/);
  const list = child(read('ppt/presentation.xml', 'p:presentation'), 'p:sldIdLst') ?? invalid();
  const paths = new Map<string, string>();
  for (const { attrs: { Id, Target, TargetMode } } of read('ppt/_rels/presentation.xml.rels', 'Relationships').children) {
    if (!Id || !Target || paths.has(Id)) invalid();
    if (TargetMode !== 'External') paths.set(Id, Target);
  }
  const visited = new Set<string>();
  let page = 0;
  for (const slide of list.children.filter(c => c.name === 'p:sldId')) {
    const target = paths.get(slide.attrs['r:id'] ?? invalid()) ?? invalid();
    const path = target.startsWith('/') ? target.slice(1) : 'ppt/' + target;
    if (visited.has(path) || !/^ppt\/slides\/slide\d+\.xml$/.test(path)) invalid();
    visited.add(path);
    page++;
    const content = child(read(path, 'p:sld'), 'p:cSld') ?? invalid();
    const ids = new Set<number>();
    for (const shape of objects(child(content, 'p:spTree') ?? invalid())) {
      const properties = shape.children.find(c => c.name.startsWith('p:nv')) ?? invalid();
      const attrs = child(properties, 'p:cNvPr')?.attrs ?? invalid();
      const objectId = Number(attrs.id);
      if (!Number.isSafeInteger(objectId) || objectId < 1 || ids.has(objectId)) invalid();
      ids.add(objectId);
      const objectName = shortLabel(attrs.name ?? '');
      const position = { kind: 'slide' as const, page, objectId, objectName };
      const text = inline(shape, 'a:').trimEnd();
      yield { kind: shape.name === 'p:pic' || !text ? 'object' : 'text', text, position };
    }
  }
}

function split(source: Iterable<Block>, signal: AbortSignal) {
  const blocks: (Block & { blockId: string; offset: number })[] = [];
  let order = 0;
  let remaining = 8 * 1024 * 1024;
  for (const block of source) {
    signal.throwIfAborted();
    order++;
    let offset = 0;
    do {
      let end = Math.min(offset + 768, block.text.length);
      if (end < block.text.length && /[\uD800-\uDBFF]/.test(block.text[end - 1]!)) end--;
      const part = { ...block, text: block.text.slice(offset, end), blockId: order + '-' + offset, offset };
      if ((remaining -= Buffer.byteLength(JSON.stringify(part))) < 0) throw Error('解析结果过大');
      blocks.push(part);
      offset = end;
    } while (offset < block.text.length);
  }
  if (!blocks.length) throw Error('没有可读内容');
  return blocks;
}

export const structuredParser = {
  revision,
  parse({ fileId, versionId, title, type, bytes }: FileInput, signal: AbortSignal) {
    signal.throwIfAborted();
    if (!(bytes instanceof Uint8Array) || !bytes.length || bytes.length > 16 * 1024 * 1024) invalid();
    let source;
    if (type === office + 'wordprocessingml.document') source = wordBlocks(bytes, signal);
    else if (type === office + 'presentationml.presentation') source = slideBlocks(bytes, signal);
    else if (type === 'text/markdown' || type === 'text/plain') source = textBlocks(bytes, type === 'text/markdown');
    else throw new UnsupportedFormat('格式不支持');
    const blocks = split(source, signal);
    return { fileId, versionId, title, parser: revision, blocks,
      parseId: createHash('sha256').update(revision).update(type).update(bytes).digest('hex') };
  },
};

function locate(position: Position) {
  if (position.kind === 'slide') {
    const label = '第 ' + position.page + ' 张幻灯片 · 对象 ' + position.objectId + ' ' + position.objectName;
    return { ...position, label: label.trimEnd() };
  }
  const labels = [position.headings.join(' / ')];
  if (position.kind === 'lines') labels.push('第 ' + position.line + ' 行');
  else {
    if (position.table) labels.push('表 ' + position.table + ' 第 ' + position.row + ' 行第 ' + position.column + ' 列');
    labels.push('第 ' + position.paragraph + ' 段');
  }
  return { ...position, label: labels.filter(Boolean).join(' · ') };
}

// 沿用演示的单一报警阈值句。只拼回同一原始位置，绝不跨行或对象拼接。
export function findStructuredLimit(document: ReturnType<typeof structuredParser.parse>, question: string) {
  const requested = alarmCode(question);
  if (!requested) return;
  const { blocks, ...source } = document;
  let found;
  for (let i = 0; i < blocks.length;) {
    const first = blocks[i]!;
    const start = i++;
    while (blocks[i]?.offset) i++;
    if (['code', 'heading', 'object'].includes(first.kind)) continue;
    const text = blocks.slice(start, i).map(b => b.text).join('');
    for (const match of text.matchAll(/(?<=^|[。！？\n])[ \t]*((E\d{3}) 上限为 \d{1,4}(?:\.\d{1,3})?℃。)/g)) {
      if (match[2] !== requested) continue;
      if (found) return;
      const offset = match.index + match[0].length - match[1]!.length;
      const block = blocks.slice(start, i).findLast(b => b.offset <= offset)!;
      const { position } = first;
      const line = position.kind === 'lines' ? position.line : position.kind === 'slide' ? position.page : position.paragraph;
      found = { ...source, blockId: block.blockId, line, locator: locate(position), excerpt: match[1]! };
    }
  }
  return found;
}
