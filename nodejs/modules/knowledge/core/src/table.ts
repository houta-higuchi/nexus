import type { TableCell } from './table-cell.js';
import { createHash } from 'node:crypto';
import { parse } from 'csv-parse/sync';
import { readWorkbook } from './xlsx.js';
import type { FileInput } from './processing.js';

const revision = 'tables-v1';
const maxBytes = 16 * 1024 * 1024;

export type { TableCell } from './table-cell.js';

function csv(bytes: Uint8Array, charset?: string) {
  const bom = bytes[0] === 255 && bytes[1] === 254 ? 'utf-16le' :
    bytes[0] === 254 && bytes[1] === 255 ? 'utf-16be' : undefined;
  const encoding = charset ?? bom ?? 'utf-8';
  if (!['utf-8','utf-16le','utf-16be','gb18030','gbk'].includes(encoding) || bom && encoding !== bom) {
    throw new Error('CSV 编码不支持');
  }
  const text = new TextDecoder(encoding, { fatal: true }).decode(bytes);
  if (text.includes('\0')) throw new Error('CSV 文本无效');
  let count = 0;
  let width = 0;
  const records: string[][] = parse(text, {
    max_record_size: 65536, relax_column_count: true, record_delimiter: ['\r\n','\r','\n'],
    on_record(record: string[]) {
      count += record.length;
      if (!width) width = record.length;
      if (count > 2_100_000 || width > 1024 || record.length !== width && !(record.length === 1 && record[0] === '')) {
        throw new Error('CSV 列数不一致或表格过大');
      }
      return record;
    },
  });
  if (!records.length) throw new Error('CSV 缺少表头');
  return { encoding, records };
}

function csvCell(raw: string, header: string, column: number): TableCell {
  const unit = /[（(]([^()（）]{1,24})[）)]$/.exec(header)?.[1];
  const base = { raw, display: raw, header, column, unit };
  if (!raw) return { ...base, kind: 'blank', value: null };
  if (/^-?(?:0|[1-9]\d*)(?:\.\d+)?$/.test(raw) && raw.replace(/\D/g, '').length <= 15) {
    return { ...base, kind: 'number', value: Number(raw) };
  }
  if (/^\d{4}-\d{2}-\d{2}$/.test(raw) && Number.isFinite(Date.parse(raw)) &&
      new Date(raw).toISOString().startsWith(raw)) return { ...base, kind: 'date', value: raw };
  return { ...base, kind: 'text', value: raw };
}

export const tableParser = {
  revision,
  parse({ fileId, versionId, title, type, bytes }: FileInput, signal: AbortSignal) {
    signal.throwIfAborted();
    if (!(bytes instanceof Uint8Array) || !bytes.length || bytes.length > maxBytes) throw new Error('表格大小无效');
    const source = { fileId, versionId, title, parser: revision,
      parseId: createHash('sha256').update(revision).update(type).update(bytes).digest('hex') };
    if (type === 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet') {
      return { ...source, sheets: readWorkbook(bytes, signal) };
    }
    const mime = /^text\/csv(?:;\s*charset=([\w-]+))?$/.exec(type.toLowerCase());
    if (!mime) throw new Error('不支持的表格格式');
    return { ...source, ...csv(bytes, mime[1]) };
  },
};

export type TableDocument = ReturnType<typeof tableParser.parse>;

export interface TableRow {
  fileId: string;
  versionId: string;
  parseId: string;
  sheet?: string;
  line: number;
  endLine: number;
  hidden?: boolean;
  cells: TableCell[];
}

// CSV 保存紧凑字段，按需转换。引号内的 CRLF 只占一个物理换行。
export function* tableRows(document: TableDocument): Generator<TableRow> {
  const { fileId, versionId, parseId } = document;
  if ('sheets' in document) {
    for (const sheet of document.sheets) {
      const headers = sheet.rows.find(row => row.line === sheet.headerLine);
      if (!headers) continue;
      const labels = new Map(headers.cells.map(c => [c.column, c.display]));
      for (const row of sheet.rows) {
        if (row.line <= headers.line || !row.cells.length) continue;
        const cells = row.cells.map(cell => {
          const header = labels.get(cell.column) ?? '';
          // 原缓存仅留在受控的解析结果中，计算和引用均从此处投影。
          if (cell.reliability && cell.reliability !== 'verified') return { ...cell, header, raw: '' };
          return { ...cell, header, unit: /[（(]([^()（）]{1,24})[）)]$/.exec(header)?.[1] };
        });
        yield { fileId, versionId, parseId, sheet: sheet.name, line: row.line, endLine: row.line,
          hidden: sheet.hidden || row.hidden, cells };
      }
    }
    return;
  }
  const records = document.records;
  let next = 1;
  for (const fields of records) {
    const line = next++;
    for (const field of fields) next += field.match(/\r\n?|\n/g)?.length ?? 0;
    if (line === 1 || fields.length === 1 && fields[0] === '') continue;
    yield { fileId, versionId, parseId, line, endLine: next - 1,
      cells: fields.map((field, i) => csvCell(field, records[0]![i]!, i + 1)) };
  }
}

function letter(column: number) {
  let text = '';
  while (column > 0) {
    column--;
    text = String.fromCharCode(65 + column % 26) + text;
    column = Math.floor(column / 26);
  }
  return text;
}

// 隔离问答只允许单个明确的编号查询。找不到唯一记录时不生成来源。
export function findTableRow(document: TableDocument, question: string) {
  const code = /^(E\d{3})\s*(?:读数|记录|数据)?[?？]?$/i.exec(question.trim())?.[1]?.toUpperCase();
  if (!code) return;
  let match: TableRow | undefined;
  for (const row of tableRows(document)) {
    if (row.hidden || !row.cells.some(c => !c.hidden && c.value === code)) continue;
    if (match) return;
    match = row;
  }
  if (!match) return;
  const { sheet, line, endLine } = match;
  const cells = match.cells.filter(cell => !cell.hidden);
  const first = cells[0]!.column;
  const last = cells.at(-1)!.column;
  const range = letter(first) + line + ':' + letter(last) + endLine;
  const lines = line === endLine ? String(line) : line + '–' + endLine;
  const label = sheet ? sheet + ' · ' + range : 'CSV 第 ' + lines + ' 行 · 第 ' + first + '–' + last + ' 列';
  const excerpt = cells.map(cell => (cell.header || letter(cell.column)) + ' ' + cell.display).join(' · ');
  if (excerpt.length > 1024) return;
  const { fileId, versionId, title, parser, parseId } = document;
  return { fileId, versionId, title, parser, parseId, line, excerpt, blockId: (sheet ?? 'csv') + '!' + range,
    locator: { kind: 'cells' as const, label, line, range, ...(sheet && { sheet }) } };
}
