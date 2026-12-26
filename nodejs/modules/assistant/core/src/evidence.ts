import { isDeepStrictEqual } from 'node:util';
import { createHash, randomUUID } from 'node:crypto';

interface FileRef { fileId: string; versionId: string }
export interface PageLocator {
  kind: 'page' | 'image';
  page: number;
  line: number;
  parseId: string;
  label: string;
  method: 'text' | 'ocr';
  precision: 'region' | 'page';
  rect?: [number, number, number, number];
}

export interface TextSource extends FileRef {
  title: string;
  first?: number;
  position?: { start: number; visible: number; mapping: string };
  parser: string;
  parseId: string;
  blockId: string;
  line: number;
  locator?: PageLocator |
    { kind: 'section'; label: string; headings: string[]; paragraph: number; table?: number; row?: number; column?: number } |
    { kind: 'slide'; label: string; page: number; objectId: number; objectName: string } |
    { kind: 'lines'; label: string; line: number; headings: string[] } |
    { kind: 'cells'; label: string; line: number; sheet?: string; range: string };
  excerpt: string;
}

export interface Measurements {
  deviceId: string;
  from: string;
  to: string;
  records: { at: string; celsius: number }[];
  excerpt: string;
}

type Source = TextSource | Measurements;

export interface VerifiedClaim {
  kind: 'fact' | 'inference' | 'gap';
  text: string;
  evidenceIds: string[];
  citations: { evidenceId: string; number: number }[];
}

export const alarmInference = '超过上限可能触发报警，实际原因仍需现场记录核实。';

const review = 'OCR 识别结果需复核，请对照原图检查报警编号、小数点和单位，暂不能确定上限。';

function needsReview(source: Source) {
  return 'fileId' in source && source.locator && 'method' in source.locator && source.locator.method === 'ocr';
}

export const versionConflict = '两版手册的适用范围和温度上限不同，无法确认哪一版更权威。请先核对机组。';

export const measurementInference = '有实测值高于该版上限，可能与报警有关。手册是否适用以及故障原因仍需现场核实。';

function clause(source: TextSource) {
  const match = /^(E\d{3}) 适用于([\p{Script=Han}]{1,32})，上限为 (\d{1,4}(?:\.\d{1,3})?)℃。$/u.exec(source.excerpt);
  if (match) return { code: match[1], scope: match[2], limit: Number(match[3]) };
}

function supportsInference(text: string, sources: Source[]) {
  const [first, second] = sources;
  if (!first || !('fileId' in first)) return false;
  if (text === measurementInference) {
    const limit = clause(first);
    return limit && sources.length === 2 && second && 'deviceId' in second &&
      limit.code === second.deviceId && second.records.some(r => r.celsius > limit.limit);
  }
  if (text === alarmInference) {
    return !second && /^E\d{3} 上限为 \d{1,4}(?:\.\d{1,3})?℃。$/.test(first.excerpt);
  }
  if (text !== versionConflict || !second || !('fileId' in second) || sources.length !== 2 ||
      first.fileId !== second.fileId || first.versionId === second.versionId) return false;
  const left = clause(first);
  const right = clause(second);
  return left && right && left.code === right.code && left.scope !== right.scope && left.limit !== right.limit;
}

function gap(hasSource: boolean): VerifiedClaim {
  return {
    kind: 'gap', evidenceIds: [], citations: [],
    text: hasSource ? '证据不足。部分陈述未通过核验，请核对原文或补充依据。' :
      '证据不足。所选手册未提供可核验的答案，请补充对应编号的阈值条款或现场记录。',
  };
}

export class EvidenceBook {
  private readonly coverage = new Set<string>();

  // 只接受受信读取端的覆盖说明，不从模型草稿接收。
  noteCoverage(note: string) {
    this.coverage.add(note);
  }

  get hasCoverageGaps() {
    return this.coverage.size > 0;
  }

  private readonly entries = new Map<string, {
    coverage?: string[];
    origin?: { runId: string; evidenceId: string };
    runId: string; toolCallId: string; source: Source; fingerprint: string;
  }>();

  constructor(private readonly runId: string, private readonly files: FileRef[]) {}

  save(evidenceIds: string[]) {
    const ids = new Set(evidenceIds);
    return [...this.entries].filter(([id]) => ids.has(id));
  }

  // 调用方已复核原执行权限。逐条验证实际发布的引用，再为本轮分配独立标识。
  rebind(original: EvidenceBook, ids: string[]) {
    return [...new Set(ids)].map(evidenceId => {
      const prior = original.entries.get(evidenceId);
      if (!prior || prior.runId !== original.runId ||
          createHash('sha256').update(prior.source.excerpt).digest('hex') !== prior.fingerprint) {
        throw new Error('原依据无效');
      }
      for (const note of prior.coverage ?? []) this.noteCoverage(note);
      const item = 'deviceId' in prior.source
        ? this.registerMeasurements(prior.toolCallId, prior.source)
        : this.register(prior.toolCallId, prior.source);
      const entry = this.entries.get(item.evidenceId)!;
      entry.origin = { runId: prior.runId, evidenceId };
      if (prior.coverage) entry.coverage = [...prior.coverage];
      return item;
    });
  }

  // 仅供受信工具适配器登记。给模型的投影不含跳转地址、来源元数据或调用身份。
  register(toolCallId: string, source: TextSource) {
    if (!toolCallId || toolCallId.length > 128 ||
        !this.files.some(f => f.fileId === source.fileId && f.versionId === source.versionId) ||
        !Number.isSafeInteger(source.line) || source.line < 1 ||
        source.first !== undefined && (!Number.isSafeInteger(source.first) || source.first < 1 ||
          source.first > source.line || source.line - source.first >= 100) ||
        !source.parseId || !source.parser || !source.blockId ||
        !source.excerpt || source.excerpt.length > 1024) throw new Error('来源无效');
    const { locator } = source;
    if (locator && (locator.kind === 'page' || locator.kind === 'image') &&
        (!['ocr', 'text'].includes(locator.method) || locator.parseId !== source.parseId ||
         (locator.kind === 'image' && locator.method !== 'ocr') ||
         !Number.isSafeInteger(locator.page) || locator.page < 1)) throw new Error('页面来源无效');
    if (locator?.kind === 'section') {
      const coordinates = [locator.table, locator.row, locator.column];
      if ('page' in locator || locator.paragraph !== source.line ||
          coordinates.some(n => n !== undefined) && !coordinates.every(n => Number.isSafeInteger(n) && n! > 0)) {
        throw new Error('段落来源无效');
      }
    }
    if (locator?.kind === 'slide' && (locator.page !== source.line ||
        !Number.isSafeInteger(locator.objectId) || locator.objectId < 1)) throw new Error('对象来源无效');
    if (locator?.kind === 'lines' && locator.line !== source.line) throw new Error('行号来源无效');
    return this.add(toolCallId, source);
  }

  registerMeasurements(toolCallId: string, source: Measurements) {
    if (!toolCallId || toolCallId.length > 128 || !/^E\d{3}$/.test(source.deviceId) ||
        !source.excerpt || source.excerpt.length > 1024 || !source.records.length ||
        source.records.length > 5 || source.records.some(r => !Number.isFinite(r.celsius) ||
          !(source.from <= r.at && r.at < source.to) || !source.excerpt.includes(r.at + ' ' + r.celsius + '℃'))) {
      throw new Error('无效测量记录');
    }
    return this.add(toolCallId, source);
  }

  devices() {
    return [...this.entries.values()].flatMap(({ source }) => 'deviceId' in source ? [source.deviceId] : []);
  }

  private add(toolCallId: string, source: Source) {
    for (const [evidenceId, { source: prior }] of this.entries) {
      if (isDeepStrictEqual(prior, source)) {
        return { evidenceId, excerpt: needsReview(prior) ? review : prior.excerpt };
      }
      if ('fileId' in source && 'fileId' in prior &&
          prior.fileId === source.fileId && prior.versionId === source.versionId &&
          prior.parseId === source.parseId && prior.blockId === source.blockId) throw new Error('来源内容不一致');
    }
    const evidenceId = 'ev_' + randomUUID();
    this.entries.set(evidenceId, {
      runId: this.runId, toolCallId, source: structuredClone(source),
      fingerprint: createHash('sha256').update(source.excerpt).digest('hex'),
    });
    return { evidenceId, excerpt: needsReview(source) ? review : source.excerpt };
  }

  verifyForStorage(draft: string) {
    const claims = this.verify(draft);
    const ids = new Set(claims.flatMap(c => c.evidenceIds));
    const sources = [...this.entries].filter(([id]) => ids.has(id));
    if (this.coverage.size) {
      for (const [, entry] of sources) entry.coverage = [...this.coverage];
    }
    return { claims, sources };
  }

  restore(sources: ReturnType<EvidenceBook['verifyForStorage']>['sources']) {
    this.entries.clear();
    this.coverage.clear();
    for (const [id, entry] of sources) {
      const { source } = entry;
      if (entry.runId === this.runId && ('deviceId' in source || this.files.some(f =>
        f.fileId === source.fileId && f.versionId === source.versionId))) {
        for (const note of entry.coverage ?? []) this.noteCoverage(note);
        this.entries.set(id, entry);
      }
    }
  }

  locate(evidenceId: string) {
    const entry = this.entries.get(evidenceId);
    if (!entry || entry.runId !== this.runId) return;
    if ('deviceId' in entry.source) {
      const { deviceId, from, to, excerpt } = entry.source;
      return {
        evidenceId, source: { deviceId }, title: '合成设备上报', excerpt,
        locator: { kind: 'measurements' as const, from, to, label: from + ' 至 ' + to + '（不含终点）' },
      };
    }
    const { fileId, versionId, title, line, excerpt } = entry.source;
    return {
      evidenceId, source: { fileId, versionId }, title, excerpt,
      locator: entry.source.locator ?? { kind: 'lines' as const, line, label: '第 ' + line + ' 行' },
    };
  }

  verify(draft: string): VerifiedClaim[] {
    const noEvidence = this.hasCoverageGaps && !this.entries.size;
    const verified = noEvidence ? [] : this.verifyClaims(draft);
    for (const text of this.coverage) {
      verified.push({ kind: 'gap', text: noEvidence ? text + '仅凭现有文字无法判断。' : text,
        evidenceIds: [], citations: [] });
    }
    return verified;
  }

  private verifyClaims(draft: string): VerifiedClaim[] {
    const rejected = () => gap(this.entries.size > 0);
    if (typeof draft !== 'string' || draft.length > 8192) return [rejected()];
    let claims: unknown;
    try { claims = JSON.parse(draft); } catch { return [rejected()]; }
    if (!Array.isArray(claims) || !claims.length || claims.length > 16) return [rejected()];
    const numbers = new Map<string, number>();
    return claims.map(claim => {
      if (!claim || !Array.isArray(claim.evidenceIds) || !claim.evidenceIds.length || claim.evidenceIds.length > 16 ||
          Object.keys(claim).some(k => !['kind', 'text', 'evidenceIds'].includes(k))) return rejected();
      const evidenceIds = [...new Set<string>(claim.evidenceIds)];
      const sources: Source[] = [];
      for (const id of evidenceIds) {
        const entry = this.entries.get(id);
        if (!entry || entry.runId !== this.runId) return rejected();
        sources.push(entry.source);
      }
      const { kind, text } = claim;
      const requiresReview = sources.some(needsReview);
      if (!requiresReview && !(kind === 'fact' && sources.every(source => source.excerpt === text) ||
            kind === 'inference' && supportsInference(text, sources))) return rejected();
      const citations = evidenceIds.map(evidenceId => {
        const number = numbers.get(evidenceId) ?? numbers.size + 1;
        numbers.set(evidenceId, number);
        return { evidenceId, number };
      });
      if (requiresReview) return { kind: 'gap', text: review, evidenceIds, citations };
      const file = sources[0]!;
      const showVersion = kind === 'fact' && sources.length === 1 || text === measurementInference;
      const label = showVersion && 'fileId' in file && clause(file) ? file.versionId + ' · ' : '';
      return { kind, text: label + text, evidenceIds, citations };
    });
  }
}
