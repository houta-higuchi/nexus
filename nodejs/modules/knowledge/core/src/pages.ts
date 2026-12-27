import { textParser } from './text.js';
import { alarmCode } from './alarm.js';
import { execFile } from 'node:child_process';
import { createHash } from 'node:crypto';
import { UnsupportedFormat, type FileParser, type ParsedFile } from './processing.js';

type Rect = [number, number, number, number];
interface Block { text: string; method: 'ocr' | 'text'; rect?: Rect }
const coverageKinds = ['none', 'graphics', 'scan', 'unreliable'] as const;
interface Page { blocks: Block[]; preview?: string; coverage: typeof coverageKinds[number] }
interface Pages extends ParsedFile {
  title: string;
  parser: string;
  kind: 'page' | 'image';
  pages: Page[];
}

function validRect(rect: unknown): rect is Rect {
  return Array.isArray(rect) && rect.length === 4 &&
    rect.every(c => Number.isFinite(c) && c >= 0 && c <= 1) && rect[0] < rect[2] && rect[1] < rect[3];
}

function decode(output: string, pdf: boolean, textOnly: boolean): Page[] {
  const pages = JSON.parse(output);
  if (!Array.isArray(pages) || !pages.length || pages.length > 128) throw Error('页数无效');
  return pages.map(page => {
    if (!Array.isArray(page?.blocks) || page.blocks.length > 512 ||
        (textOnly ? 'preview' in page : typeof page.preview !== 'string' || !/^iVBOR[a-zA-Z0-9+/]+=*$/.test(page.preview))) {
      throw Error('页面无效');
    }
    if (pdf && !coverageKinds.includes(page.coverage)) throw Error('缺少页面覆盖信息');
    const blocks = page.blocks.map((b: Block) => {
      if (!['text','ocr'].includes(b?.method) || typeof b.text !== 'string' ||
          !b.text || b.text.length > 1024 || b.text.includes('\0')) throw Error('提取结果无效');
      if (pdf && (b.method !== 'text' || !validRect(b.rect) || page.coverage === 'scan')) {
        throw Error('文字层无效');
      }
      return { method: b.method, text: b.text, rect: validRect(b.rect) ? b.rect : undefined };
    });
    return { ...!textOnly && { preview: page.preview }, coverage: page.coverage, blocks };
  });
}

const revision = 'pages-pymupdf-1.26.5-pdf-text-eng-chi_sim-v2';

export function createPageParser(config: { python: string; script: string; tessdata: string }): FileParser<Pages> {
  return pageParser(config, false);
}

export const pdfTextRevision = 'pdf-text-pymupdf-1.26.5-v1';

export const selectedRevision = textParser.revision + '+' + pdfTextRevision;
export type SelectedDocument = Pages | ReturnType<typeof textParser.parse>;

export function selectedParser(config: { python: string; script: string }): FileParser<SelectedDocument> {
  const pdf = pageParser({ ...config, tessdata: '' }, true);
  return {
    revision: selectedRevision,
    async parse(input, signal) {
      if (input.type === 'application/pdf') return pdf.parse(input, signal);
      if (input.type !== 'text/plain' && input.type !== 'text/markdown') throw new UnsupportedFormat();
      return textParser.parse(input);
    },
  };
}

function pageParser(config: { python: string; script: string; tessdata: string }, textOnly: boolean): FileParser<Pages> {
  const parser = textOnly ? pdfTextRevision : revision;
  return {
    revision: parser,
    async parse({ fileId, versionId, type, title, bytes }, signal) {
      if (!['application/pdf','image/png','image/jpeg'].includes(type) ||
          !(bytes instanceof Uint8Array) || !bytes.length || bytes.length > 16 * 1024 ** 2) {
        throw Error('文件类型或大小无效');
      }
      signal.throwIfAborted();
      const parseId = createHash('sha256').update(parser).update(type).update(bytes).digest('hex');
      const output = await new Promise<string>((resolve, reject) => {
        const child = execFile(config.python, ['-I', config.script, textOnly ? 'pdf-text' : type], {
          env: { TESSDATA_PREFIX: config.tessdata, OMP_THREAD_LIMIT: '1' },
          signal, timeout: 20000, killSignal: 'SIGKILL', maxBuffer: 16 * 1024 ** 2,
        }, (error, stdout) => error ? reject(Error('页面解析失败')) : resolve(stdout));
        child.stdin!.on('error', reject).end(bytes);
      });
      const pages = decode(output, type === 'application/pdf', textOnly);
      const kind = type === 'application/pdf' ? 'page' : 'image';
      if (kind === 'page' && !pages.some(page => page.blocks.length)) {
        throw new UnsupportedFormat('没有可定位的文字层');
      }
      if (kind === 'image' && pages.length !== 1) throw Error('图片解析失败');
      return { fileId, versionId, title, parser, parseId, kind, pages };
    },
  };
}

export function pdfCoverage(document: ParsedFile) {
  if (!('parser' in document) || document.parser !== revision && document.parser !== pdfTextRevision) return;
  const pdf = document as Pages;
  if (pdf.kind !== 'page') return;
  const notes = [];
  for (const [kind, content] of [
    ['graphics', '图片或图纸'], ['scan', '扫描页或纯图片'], ['unreliable', '定位不可靠的文字'],
  ] as const) {
    const pages = pdf.pages.flatMap((page, i) => page.coverage === kind ? [i + 1] : []);
    if (pages.length) notes.push('第 ' + pages.join('、') + ' 页的' + content + '未分析');
  }
  if (notes.length) return pdf.title + ' · ' + pdf.versionId + ' 仅分析可定位的文字。' + notes.join('，') + '。';
}

export function pagePreview(document: Pages, page: number) {
  if (document.pages[page - 1] && pdfCoverage(document)) return null;
  return document.pages[page - 1]?.preview;
}

export function findPageLimit(document: Pages, question: string) {
  const requested = alarmCode(question);
  if (!requested) return;
  // 只有独立文字温度条款可供核验。型号、其他指标和图示信息均不可由编号代替。
  if (document.kind === 'page') {
    const identifiers = question.toUpperCase().match(/[A-Z0-9_-]+/g);
    if (identifiers?.length !== 1 || identifiers[0] !== requested) return;
    const rest = question.replace(/E\d{3}|请问|请|核实|核对|查询|手册中|手册|最新|报警|的|温度|上限|阈值|限值|是|为|多少度?|什么|简短回答|仅列出条款|[\s,，?？。！!]/gi, '');
    if (rest) return;
  }
  const { pages, kind, ...file } = document;
  const matches = pages.flatMap(({ blocks, coverage }, index) => blocks.flatMap(({ method, text, rect }, i) => {
    if (method === 'text') {
      if (!coverageKinds.includes(coverage) || coverage === 'scan' || !validRect(rect)) return [];
      if (!/^E\d{3} 上限为 \d{1,4}(?:\.\d{1,3})?℃。$/.test(text) || !text.startsWith(requested)) return [];
    } else if (method === 'ocr' && (kind === 'image' || coverage === undefined)) {
      // 常见编号混淆只用于找到待复核区域，禁止修正原始识别内容。
      const candidate = text.toUpperCase().match(/^E[0-9OIL]{3}(?![A-Z0-9])/)?.[0];
      if (candidate?.replace(/O/g,'0').replace(/[IL]/g,'1') !== requested) return [];
    } else return [];
    const page = index + 1;
    const line = i + 1;
    const location = kind === 'page' ? '第 ' + page + ' 页' : '原图';
    const precision = validRect(rect) ? 'region' as const : 'page' as const;
    const label = location + (precision === 'region' ? ' · 区域' : ' · 仅整页，区域定位不可靠') +
      (method === 'ocr' ? ' · OCR 识别，需复核' : ' · 原文');
    const locator = { kind, page, line, method, precision, label, parseId: file.parseId,
      ...(precision === 'region' && { rect }) };
    return [{ ...file, line, blockId: 'p' + page + '-' + line, excerpt: text, locator }];
  }));
  return matches.length === 1 ? matches[0] : undefined;
}
