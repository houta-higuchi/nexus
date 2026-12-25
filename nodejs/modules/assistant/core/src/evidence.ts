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
  parser: string;
  parseId: string;
  blockId: string;
  line: number;
  locator?: PageLocator | { kind: 'cells'; label: string; line: number; sheet?: string; range: string };
  excerpt: string;
}

export interface VerifiedClaim {
  kind: 'fact' | 'inference' | 'gap';
  text: string;
  evidenceIds: string[];
  citations: { evidenceId: string; number: number }[];
}

export const alarmInference = '超过上限可能触发报警，实际原因仍需现场记录核实。';

const review = 'OCR 识别结果需复核，请对照原图检查报警编号、小数点和单位，暂不能确定上限。';

function needsReview(source: TextSource) {
  return source.locator && 'method' in source.locator && source.locator.method === 'ocr';
}

function gap(hasSource: boolean): VerifiedClaim {
  return {
    kind: 'gap', evidenceIds: [], citations: [],
    text: hasSource ? '证据不足。部分陈述未通过核验，请核对原文或补充依据。' :
      '证据不足。所选手册未提供可核验的答案，请补充对应编号的阈值条款或现场记录。',
  };
}

export class EvidenceBook {
  private readonly entries = new Map<string, {
    runId: string; toolCallId: string; source: TextSource; fingerprint: string;
  }>();

  constructor(private readonly runId: string, private readonly files: FileRef[]) {}

  save(evidenceIds: string[]) {
    const ids = new Set(evidenceIds);
    return [...this.entries].filter(([id]) => ids.has(id));
  }

  // 仅供受信工具适配器登记。给模型的投影不含跳转地址、来源元数据或调用身份。
  register(toolCallId: string, source: TextSource) {
    if (!toolCallId || toolCallId.length > 128 ||
        !this.files.some(f => f.fileId === source.fileId && f.versionId === source.versionId) ||
        !Number.isSafeInteger(source.line) || source.line < 1 ||
        !source.parseId || !source.parser || !source.blockId ||
        !source.excerpt || source.excerpt.length > 1024) throw new Error('来源无效');
    const { locator } = source;
    if (locator && (locator.kind === 'page' || locator.kind === 'image') &&
        (!['ocr', 'text'].includes(locator.method) || locator.parseId !== source.parseId ||
         (locator.kind === 'image' && locator.method !== 'ocr') ||
         !Number.isSafeInteger(locator.page) || locator.page < 1)) throw new Error('页面来源无效');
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
    return { claims, sources };
  }

  restore(sources: ReturnType<EvidenceBook['verifyForStorage']>['sources']) {
    this.entries.clear();
    for (const [id, entry] of sources) {
      if (entry.runId === this.runId && this.files.some(f =>
        f.fileId === entry.source.fileId && f.versionId === entry.source.versionId)) {
        this.entries.set(id, entry);
      }
    }
  }

  locate(evidenceId: string) {
    const entry = this.entries.get(evidenceId);
    if (!entry || entry.runId !== this.runId) return;
    const { fileId, versionId, title, line, excerpt } = entry.source;
    return {
      evidenceId, source: { fileId, versionId }, title, excerpt,
      locator: entry.source.locator ?? { kind: 'lines' as const, line, label: '第 ' + line + ' 行' },
    };
  }

  verify(draft: string): VerifiedClaim[] {
    const rejected = () => gap(this.entries.size > 0);
    if (typeof draft !== 'string' || draft.length > 8192) return [rejected()];
    let claims: unknown;
    try { claims = JSON.parse(draft); } catch { return [rejected()]; }
    if (!Array.isArray(claims) || !claims.length || claims.length > 16) return [rejected()];
    const numbers = new Map<string, number>();
    return claims.map(claim => {
      if (!claim || !Array.isArray(claim.evidenceIds) || claim.evidenceIds.length !== 1 ||
          Object.keys(claim).some(k => !['kind', 'text', 'evidenceIds'].includes(k))) return rejected();
      const [evidenceId] = claim.evidenceIds;
      const entry = this.entries.get(evidenceId);
      if (!entry || entry.runId !== this.runId) return rejected();
      if (needsReview(entry.source)) {
        const number = numbers.get(evidenceId) ?? numbers.size + 1;
        numbers.set(evidenceId, number);
        return { kind: 'gap', text: review, evidenceIds: [evidenceId], citations: [{ evidenceId, number }] };
      }
      // 文本首版只接受整行原文和一条带限制的受控推断，不做自由释义匹配。
      const { excerpt } = entry.source;
      const { kind, text } = claim;
      const supported = kind === 'fact' && text === excerpt ||
        kind === 'inference' && /^E\d{3} 上限为 \d{1,4}(?:\.\d{1,3})?℃。$/.test(excerpt) && text === alarmInference;
      if (!supported) return rejected();
      const number = numbers.get(evidenceId) ?? numbers.size + 1;
      numbers.set(evidenceId, number);
      return { kind, text, evidenceIds: [evidenceId], citations: [{ evidenceId, number }] };
    });
  }
}
