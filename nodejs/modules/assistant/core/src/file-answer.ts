import { isDeepStrictEqual } from 'node:util';
import { EvidenceBook, type VerifiedClaim } from './evidence.js';

// 只将独立可验证的结构化事实交付给用户。原文和指纹仅留在受限证据簿。
export function verifyFileAnswer(book: EvidenceBook, draft: string) {
  const segments: VerifiedClaim[] = [];
  const seen = new Set<string>();
  for (const claim of book.verify(draft)) {
    const match = claim.kind === 'fact' && /^(E\d{3}) 上限为 (\d{1,4}(?:\.\d{1,3})?)℃。$/.exec(claim.text);
    const id = claim.evidenceIds[0];
    if (!match || !id || claim.evidenceIds.length !== 1 || seen.has(id)) continue;
    seen.add(id);
    segments.push({ ...claim, text: match[1] + ' 的温度上限是 ' + match[2] + '℃。',
      citations: [{ evidenceId: id, number: segments.length + 1 }] });
  }
  if (!segments.length) segments.push(...book.verify('[]'));
  return { segments, sources: book.save([...seen]) };
}

type Version = { fileId: string; versionId: string };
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
  const ids = original.segments.flatMap(segment => segment.evidenceIds);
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
