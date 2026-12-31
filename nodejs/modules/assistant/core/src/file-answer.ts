import type { Version } from './file-selection.js';
import { isDeepStrictEqual } from 'node:util';
import { EvidenceBook, type VerifiedClaim } from './evidence.js';

type Clause = { subject: string; scope?: string | undefined; metric: string; value: string; unit: string };
type Selection = { files: Version[]; readSelectedClause: (line: string) => Clause | undefined };

function alarmLimit(line: string): Clause | undefined {
  const match = /^(E\d{3}) 上限为 (\d{1,4}(?:\.\d{1,3})?)℃。$/.exec(line);
  if (match) return { subject: match[1]!, metric: '温度上限', value: match[2]!, unit: '℃' };
}

// 只使用证据簿中已经逐项核验的事实。比较顺序、引用编号和差异均由服务端确定。
export function verifyFileAnswer(book: EvidenceBook, draft: string, selection?: Selection) {
  const facts = new Map<number, { id: string; clause: Clause }>();
  const { claims } = book.verifyForStorage(draft);
  for (const claim of claims) {
    const [id] = claim.evidenceIds;
    if (claim.kind !== 'fact' || !id || claim.evidenceIds.length !== 1) continue;
    const entry = book.locate(id);
    if (!entry?.source.fileId) continue;
    const index = selection ? selection.files.findIndex(f =>
      f.fileId === entry.source.fileId && f.versionId === entry.source.versionId) : claim.citations[0]!.number;
    const clause = (selection?.readSelectedClause ?? alarmLimit)(entry.excerpt);
    if (clause && index >= 0) facts.set(index, { id, clause });
  }
  const ordered = [...facts].sort(([a], [b]) => a - b);
  const multiple = (selection?.files.length ?? 1) > 1;
  const segments: VerifiedClaim[] = ordered.map(([, { id, clause }], i) => {
    const { subject, scope, metric, value, unit } = clause;
    const applies = scope ? '适用范围为' + scope + '。' : multiple ? '适用范围未明确。' : '';
    return { kind: 'fact', text: (subject && subject + ' 的') + metric + '是 ' + value + unit + '。' + applies,
      evidenceIds: [id], citations: [{ evidenceId: id, number: i + 1 }] };
  });
  const ids = segments.flatMap(s => s.evidenceIds);
  const missing = selection?.files.flatMap((_, index) => facts.has(index) ? [] : [index + 1]);
  if (multiple && missing?.length) {
    segments.push({ kind: 'gap', text: '所选资料第 ' + missing.join('、') + ' 项证据不足，无法完成整组比较。',
      evidenceIds: [], citations: [] });
  } else if (multiple) {
    const clauses = ordered.map(([, fact]) => fact.clause);
    const first = clauses[0]!;
    if (clauses.every(c => c.subject === first.subject && c.metric === first.metric && c.unit === first.unit)) {
      const difference = clauses.some(c => Number(c.value) !== Number(first.value));
      const text = difference ? '各条款的数值不同，无法确定应采用哪一项。请先核对适用范围。' : '已核验条款的数值一致。';
      segments.push({ kind: 'inference', text, evidenceIds: ids, citations: segments.flatMap(s => s.citations) });
    } else {
      segments.push({ kind: 'gap', text: '条款对象、指标或单位不同，无法直接比较。', evidenceIds: [], citations: [] });
    }
  }
  if (!segments.length) segments.push(...book.verify('[]'));
  else if (book.hasCoverageGaps) segments.push(...claims.filter(c => c.kind === 'gap'));
  return { segments, sources: book.save(ids) };
}

export type FileQuestion = {
  requestId: string; intent: 'ask'; text: string;
  parentMessageId?: string; editMessageId?: string;
  scope: { mode: 'selectedOnly'; files: Version[] };
};
type View = {
  launchFiles: Version[];
  turns: { inputMessageId: string; outputMessageId?: string; parentMessageId?: string }[];
};

export function acceptsFileQuestion(value: unknown, view: View): value is FileQuestion {
  const data = value as FileQuestion;
  if (!data || data.intent !== 'ask' || !field(data.requestId, 128) || !field(data.text, 8000) ||
      !Object.keys(data).every(k => ['requestId', 'intent', 'text', 'scope', 'parentMessageId', 'editMessageId'].includes(k)) ||
      !isDeepStrictEqual(data.scope, { mode: 'selectedOnly',
        files: view.launchFiles.map(({ fileId, versionId }) => ({ fileId, versionId })) })) return false;
  if ('parentMessageId' in data && (!field(data.parentMessageId, 128) ||
      !view.turns.some(turn => turn.outputMessageId === data.parentMessageId))) return false;
  return !('editMessageId' in data) || view.turns.some(turn =>
    turn.inputMessageId === data.editMessageId && turn.parentMessageId === data.parentMessageId);
}

function field(value: unknown, size: number) {
  return typeof value === 'string' && value.length <= size && !!value.trim() && !value.includes('\0');
}

export type OriginalFileAnswer = { runId: string } & ReturnType<typeof verifyFileAnswer>;

export function rebindFileAnswer(book: EvidenceBook, files: Version[], original: OriginalFileAnswer) {
  const ids = original.segments.filter(s => s.kind === 'fact').flatMap(s => s.evidenceIds);
  if (!ids.length || ids.length !== original.sources.length || new Set(ids).size !== ids.length ||
      original.sources.some(([, entry]) => !('fileId' in entry.source))) throw Error('原依据无效');
  const previous = new EvidenceBook(original.runId, files);
  previous.restore(original.sources);
  return book.rebind(previous, ids).map(item => {
    const location = book.locate(item.evidenceId);
    if (!location || !location.source.fileId || !location.source.versionId) throw Error('原依据无效');
    return { fileId: location.source.fileId, versionId: location.source.versionId, ...item };
  });
}

export type DerivedQuestion = Pick<FileQuestion, 'requestId' | 'text' | 'scope' | 'parentMessageId'> & {
  intent: 'regenerate' | 'reanalyze';
  derivedFrom: string; inputMessageId: string;
};

type CompletedView = {
  launchFiles: Version[];
  turns: (View['turns'][number] & Pick<FileQuestion, 'text' | 'scope'> & { runId: string; state: string })[];
};

export function deriveFileQuestion(value: unknown, view: CompletedView): DerivedQuestion | null {
  const data = value as Pick<DerivedQuestion, 'requestId' | 'intent' | 'parentMessageId'>;
  if (!data || (data.intent !== 'regenerate' && data.intent !== 'reanalyze') ||
      !field(data.requestId, 128) || !field(data.parentMessageId, 128) || Object.keys(data).length !== 3) return null;
  const original = view.turns.find(turn => turn.state === 'Completed' && turn.outputMessageId === data.parentMessageId);
  if (!original) return null;
  const { text, scope, parentMessageId, runId } = original;
  const question = { requestId: data.requestId, text, scope, ...parentMessageId && { parentMessageId } };
  if (!acceptsFileQuestion({ ...question, intent: 'ask' }, view)) return null;
  return { ...question, intent: data.intent, derivedFrom: runId, inputMessageId: original.inputMessageId };
}

export class InvalidFileQuestion extends Error {}
export class NotReady extends Error {}
export class Reanalyze extends Error {}

type Question = FileQuestion | DerivedQuestion;
type Answer = ReturnType<typeof verifyFileAnswer>;
type Receipt = Promise<{ runId: string; inputMessageId: string } | null>;

export async function submitFileQuestion(body: unknown, view: CompletedView, ports: {
  check(files: Version[]): Promise<unknown>;
  ready(files: Version[]): Promise<boolean>;
  supported(): boolean;
  wait?: (question: Question) => Receipt;
  original(run: string): Promise<{ snapshot: { runId: string; state: string; outputMessageId?: string; segments: Answer['segments'] };
    items: Version[]; sources: Answer['sources'] } | undefined>;
  answer(question: Question, original?: () => Promise<OriginalFileAnswer>): Receipt;
}) {
  const question = acceptsFileQuestion(body, view) ? body : deriveFileQuestion(body, view);
  if (!question) throw new InvalidFileQuestion();
  const { files } = question.scope;
  await ports.check(files);
  if (question.intent === 'regenerate') {
    const { derivedFrom } = question;
    return ports.answer(question, async () => {
      const prior = await ports.original(derivedFrom);
      if (!prior || prior.snapshot.runId !== derivedFrom || prior.snapshot.state !== 'Completed' ||
          prior.snapshot.outputMessageId !== (body as { parentMessageId: string }).parentMessageId ||
          !isDeepStrictEqual(prior.items, files)) throw new Reanalyze();
      return { runId: derivedFrom, segments: prior.snapshot.segments, sources: prior.sources };
    });
  }
  if (ports.wait && !await ports.ready(files)) {
    if (!ports.supported()) throw new NotReady();
    return ports.wait(question);
  }
  return ports.answer(question);
}
