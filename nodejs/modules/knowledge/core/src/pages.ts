import { execFile } from 'node:child_process';
import { createHash } from 'node:crypto';
import type { FileParser, ParsedFile } from './processing.js';

type Rect = [number, number, number, number];
interface Block { text: string; method: 'ocr' | 'text'; rect?: Rect }
interface Page { blocks: Block[]; preview: string }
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

function decode(output: string): Page[] {
  const pages = JSON.parse(output);
  if (!Array.isArray(pages) || !pages.length || pages.length > 128) throw Error('页数无效');
  return pages.map(page => {
    if (!Array.isArray(page?.blocks) || page.blocks.length > 512 ||
        typeof page.preview !== 'string' || !/^iVBOR[a-zA-Z0-9+/]+=*$/.test(page.preview)) {
      throw Error('页面无效');
    }
    const blocks = page.blocks.map((b: Block) => {
      if (!['text','ocr'].includes(b?.method) || typeof b.text !== 'string' ||
          !b.text || b.text.length > 1024 || b.text.includes('\0')) throw Error('提取结果无效');
      return { method: b.method, text: b.text, rect: validRect(b.rect) ? b.rect : undefined };
    });
    return { preview: page.preview, blocks };
  });
}

export function createPageParser(config: { python: string; script: string; tessdata: string }): FileParser<Pages> {
  const revision = 'pages-pymupdf-1.26.5-eng-chi_sim-v1';
  return {
    revision,
    async parse({ fileId, versionId, type, title, bytes }, signal) {
      if (!['application/pdf','image/png','image/jpeg'].includes(type) ||
          !(bytes instanceof Uint8Array) || !bytes.length || bytes.length > 16 * 1024 ** 2) {
        throw Error('文件类型或大小无效');
      }
      signal.throwIfAborted();
      const parseId = createHash('sha256').update(revision).update(type).update(bytes).digest('hex');
      const output = await new Promise<string>((resolve, reject) => {
        const child = execFile(config.python, ['-I', config.script, type], {
          env: { TESSDATA_PREFIX: config.tessdata, OMP_THREAD_LIMIT: '1' },
          signal, timeout: 20000, killSignal: 'SIGKILL', maxBuffer: 16 * 1024 ** 2,
        }, (error, stdout) => error ? reject(Error('页面解析失败')) : resolve(stdout));
        child.stdin!.on('error', reject).end(bytes);
      });
      const pages = decode(output);
      const kind = type === 'application/pdf' ? 'page' : 'image';
      if (kind === 'image' && pages.length !== 1) throw Error('图片解析失败');
      return { fileId, versionId, title, parser: revision, parseId, kind, pages };
    },
  };
}

export function pagePreview(document: Pages, page: number) {
  return document.pages[page - 1]?.preview;
}

export function findPageLimit(document: Pages, question: string) {
  const codes = question.toUpperCase().match(/\bE\d{3}\b/g);
  if (codes?.length !== 1 || !(/上限|阈值|限值/.test(question) || /^E\d{3}[?？]?$/i.test(question.trim()))) return;
  const { pages, kind, ...file } = document;
  const matches = pages.flatMap(({ blocks }, index) => blocks.flatMap(({ method, text, rect }, i) => {
    if (method === 'text') {
      if (!/^E\d{3} 上限为 \d{1,4}(?:\.\d{1,3})?℃。$/.test(text) || !text.startsWith(codes[0]!)) return [];
    } else if (method === 'ocr') {
      // 常见编号混淆只用于找到待复核区域，禁止修正原始识别内容。
      const candidate = text.toUpperCase().match(/^E[0-9OIL]{3}(?![A-Z0-9])/)?.[0];
      if (candidate?.replace(/O/g,'0').replace(/[IL]/g,'1') !== codes[0]) return [];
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
