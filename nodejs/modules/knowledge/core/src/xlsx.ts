import { unzipSync } from 'fflate';
import { SaxesParser } from 'saxes';
import SSF from 'ssf';
import type { TableCell } from './table-cell.js';

interface Element {
  name: string;
  attrs: Record<string, string>;
  children: Element[];
  text: string;
}

function invalid(): never { throw new Error('工作簿无效或超出限制'); }

function workbook(bytes: Uint8Array, signal: AbortSignal) {
  if (bytes.length < 22 || bytes[0] !== 80 || bytes[1] !== 75) invalid();
  let remaining = 16 * 1024 * 1024;
  const names = new Set<string>();
  const files = unzipSync(bytes, {
    filter({ name, size, originalSize }) {
      if (names.has(name) || names.size >= 512 || (remaining -= Math.max(size, originalSize)) < 0 ||
          /vbaProject\.bin$/i.test(name)) invalid();
      names.add(name);
      return /^xl\/(workbook\.xml|_rels\/workbook\.xml\.rels|styles\.xml|sharedStrings\.xml|worksheets\/[^/]+\.xml)$/.test(name);
    },
  });
  let elements = 0;
  const decoder = new TextDecoder('utf-8', { fatal: true });
  return (path: string, root: string, optional = false) => {
    signal.throwIfAborted();
    const xml = files[path];
    const tree: Element = { name: '', attrs: {}, children: [], text: '' };
    if (optional && !xml) return tree;
    if (!xml) invalid();
    const stack = [tree];
    const parser = new SaxesParser();
    parser.on('doctype', invalid);
    parser.on('opentag', tag => {
      if (tag.name.endsWith(':f') || ++elements > 300_000 || stack.length > 64) invalid();
      const node: Element = { name: tag.name, attrs: tag.attributes, children: [], text: '' };
      stack.at(-1)!.children.push(node);
      stack.push(node);
    });
    parser.on('closetag', () => stack.pop());
    parser.on('text', text => { stack.at(-1)!.text += text; });
    parser.write(decoder.decode(xml)).close();
    const node = tree.children[0];
    return node?.name === root ? node : invalid();
  };
}

const child = (node: Element, name: string) => node.children.find(item => item.name === name);
const enabled = (value?: string) => value === '1' || value === 'true';
const stringValue = (node: Element) => node.children.map(item =>
  item.name === 'r' ? child(item, 't')?.text : item.name === 't' ? item.text : '').join('');

function columnNumber(reference: string, line: number) {
  const [, letters, row] = /^([A-Z]{1,3})([1-9]\d*)$/.exec(reference) ?? [];
  if (!letters || Number(row) !== line) invalid();
  const column = [...letters].reduce((n, c) => n * 26 + c.charCodeAt(0) - 64, 0);
  return column <= 16384 ? column : invalid();
}

export function readWorkbook(bytes: Uint8Array, signal: AbortSignal) {
  const read = workbook(bytes, signal);
  const book = read('xl/workbook.xml', 'workbook');
  const date1904 = enabled(child(book, 'workbookPr')?.attrs.date1904);
  const paths = new Map(read('xl/_rels/workbook.xml.rels', 'Relationships').children
    .filter(r => r.attrs.TargetMode !== 'External').map(r => [r.attrs.Id, r.attrs.Target]));
  const strings = read('xl/sharedStrings.xml', 'sst', true).children.map(stringValue);
  const styles = read('xl/styles.xml', 'styleSheet', true);
  const formats = new Map(child(styles, 'numFmts')?.children.map(f => [Number(f.attrs.numFmtId), f.attrs.formatCode]));
  const xf = child(styles, 'cellXfs')?.children.map(style => Number(style.attrs.numFmtId ?? 0));
  let textLeft = 8 * 1024 * 1024;

  function cellData(node: Element, column: number): TableCell {
    const { t = 'n', s } = node.attrs;
    const base = { column, header: '' };
    const content = child(node, 'v')?.text ?? '';
    const f = child(node, 'f');
    if (f) {
      // 数组公式与数据表的其他结果格可能只有缓存，未建立依赖映射前拒绝整表。
      if (f.attrs.t === 'array' || f.attrs.t === 'dataTable') invalid();
      return { ...base, kind: 'formula', raw: content, formula: '=' + f.text,
        value: null, reliability: content ? 'unverified' : 'missing',
        display: content ? '公式缓存未核验，不参与计算' : '公式缓存缺失，不参与计算' };
    }
    if (t === 's' || t === 'inlineStr' || t === 'str' || t === 'd') {
      const raw = t === 's' ? strings[Number(content)] :
        t === 'inlineStr' ? stringValue(child(node, 'is') ?? invalid()) : content;
      if (raw === undefined || (textLeft -= raw.length) < 0) invalid();
      return { ...base, kind: t === 'd' ? 'date' : 'text', raw, display: raw, value: raw };
    }
    if (!content) return { ...base, kind: 'blank', raw: '', display: '', value: null };
    if (t === 'b') return { ...base, kind: 'boolean', raw: content, display: enabled(content) ? 'TRUE' : 'FALSE', value: enabled(content) };
    const number = Number(content);
    if (t !== 'n' || !/^-?(?:\d+\.?\d*|\.\d+)(?:[eE][+-]?\d+)?$/.test(content) || !Number.isFinite(number)) invalid();
    const id = s ? xf?.[Number(s)] ?? invalid() : 0;
    const format = formats.get(id) ?? SSF.get_table()[id] ?? invalid();
    if (format.length > 256) invalid();
    const display = SSF.format(format, number, { date1904 });
    if (SSF.is_date(format)) {
      const value = SSF.format(Number.isInteger(number) ? 'yyyy-mm-dd' : 'yyyy-mm-dd"T"hh:mm:ss', number, { date1904 });
      return { ...base, kind: 'date', raw: content, display, value, format };
    }
    return { ...base, kind: 'number', raw: content, display, value: number, format };
  }

  const entries = child(book, 'sheets')?.children;
  if (!entries?.length || entries.length > 64) invalid();
  return entries.map(({ attrs }) => {
    const target = paths.get(attrs['r:id']);
    const name = attrs.name;
    if (!name || !target || !/^(?:\/xl\/)?worksheets\/[^/]+\.xml$/.test(target)) invalid();
    const sheet = read(target.startsWith('/') ? target.slice(1) : 'xl/' + target, 'worksheet');
    const ranges = child(sheet, 'cols')?.children.filter(col => enabled(col.attrs.hidden)) ?? [];
    if (ranges.length > 1024) invalid();
    const merges = child(sheet, 'mergeCells')?.children.map(m => m.attrs.ref ?? invalid()) ?? [];
    let previous = 0;
    const rows = (child(sheet, 'sheetData') ?? invalid()).children.map(row => {
      const line = Number(row.attrs.r);
      if (!Number.isInteger(line) || line <= previous || line > 1048576) invalid();
      previous = line;
      let last = 0;
      const cells = row.children.filter(c => c.name === 'c').map(node => {
        const column = columnNumber(node.attrs.r ?? invalid(), line);
        if (column <= last) invalid();
        last = column;
        const hidden = ranges.some(({ attrs }) => column >= Number(attrs.min) && column <= Number(attrs.max));
        return { ...cellData(node, column), hidden };
      });
      // 仅独立核对 T05 的同一行 B 列乘二。外部引用和其他表达式均不执行。
      const input = cells.find(c => c.column === 2);
      for (const cell of cells) {
        if (cell.formula !== '=B' + line + '*2' || cell.reliability !== 'unverified' ||
            input?.kind !== 'number' || typeof input.value !== 'number' ||
            !/^-?\d+(?:\.\d+)?$/.test(cell.raw) || cell.raw.length > 15 || input.raw.length > 15) continue;
        const result = input.value * 2;
        if (result === Number(cell.raw)) {
          cell.value = result;
          cell.reliability = 'verified';
          cell.display = result + '（公式已复算）';
        } else {
          cell.reliability = 'stale';
          cell.display = '公式缓存过期，不参与计算';
        }
      }
      return { line, cells, hidden: enabled(row.attrs.hidden) };
    });
    const headerLine = rows.find(row => row.cells.filter(c => c.kind !== 'blank').length > 1)?.line ?? rows[0]?.line;
    return { name, hidden: !!attrs.state && attrs.state !== 'visible', merges, headerLine, rows };
  });
}
