import type { openFileLaunches } from './file-launch.js';
import { EvidenceBook, type TextSource } from './evidence.js';
import { textPosition, type ExcerptLimits } from './excerpt.js';
import { NotReady, Reanalyze, rebindFileAnswer, verifyFileAnswer, type FileQuestion, type OriginalFileAnswer } from './file-answer.js';

type Question = Pick<FileQuestion, 'text' | 'scope'>;
type Version = Question['scope']['files'][number];
type Candidate = Version & { evidenceId: string; excerpt: string };
type Authorize = () => Promise<void>;
export type FileUse = 'Parse' | 'Retrieve' | 'Expand' | 'Tool' | 'Rerank' | 'Model' | 'Publish';

type Ports = {
  required(use: FileUse): Promise<void>;
  check(items: Version[]): Promise<{ callId: string }[]>;
  find(item: Version, query: string, expand: () => Promise<Version[]>): Promise<{
    source?: TextSource; lines?: readonly string[]; coverage?: string;
  } | undefined>;
  readSelectedClause: NonNullable<Parameters<typeof verifyFileAnswer>[2]>['readSelectedClause'];
  rerank?(text: string, candidates: Candidate[], authorize: Authorize): Promise<Candidate[]>;
  model(text: string, candidates: Candidate[], authorize: Authorize): Promise<string>;
  reserveModel?: Authorize;
};

// 在线执行与后台恢复共用授权、查证及发布顺序。各适配器只接触本次选择。
export async function answerSelectedFiles(runId: string, { text, scope: { files } }: Question, ports: Ports,
  original?: OriginalFileAnswer) {
  const book = new EvidenceBook(runId, files);
  const { check, required, readSelectedClause } = ports;
  async function authorize(use: 'Rerank' | 'Model' | 'Publish') {
    await required(use);
    await check(files);
    if (use === 'Model') await ports.reserveModel?.();
  }
  let candidates: Candidate[] = [];
  if (original) {
    try {
      candidates = rebindFileAnswer(book, files, original);
    } catch {
      throw new Reanalyze();
    }
  } else {
    await required('Tool');
    const proofs = await check(files);
    for (const [index, item] of files.entries()) {
      await required('Retrieve');
      let proof = proofs[index]!;
      const found = await ports.find(item, text, async () => {
        await required('Expand');
        proof = (await check(files))[index]!;
        return files;
      });
      if (!found) throw new NotReady();
      const { source, lines, coverage } = found;
      if (coverage) book.noteCoverage(coverage);
      if (!source) continue;
      if (source.fileId !== item.fileId || source.versionId !== item.versionId) throw new NotReady();
      const evidence = book.register(proof.callId, lines
        ? { ...source, position: textPosition(lines, source.line, source.excerpt) } : source);
      candidates.push({ ...item, ...evidence });
    }
    if (ports.rerank && candidates.length)
      candidates = await ports.rerank(text, candidates, () => authorize('Rerank'));
  }
  const draft = candidates.length ? await ports.model(text, candidates, () => authorize('Model')) : '[]';
  const verified = verifyFileAnswer(book, draft, { files, readSelectedClause });
  await authorize('Publish');
  return verified;
}

type Run = NonNullable<Awaited<ReturnType<ReturnType<typeof openFileLaunches>['run']>>>;
type Delivery = { runId: string; segments: Run['snapshot']['segments'] };

export function selectedEvidence(run: Run, runId: string, evidenceId: string, pdfRevision: string) {
  const { snapshot, sources, items } = run;
  if (snapshot.runId !== runId || snapshot.state !== 'Completed' || !snapshot.segments.some(segment =>
    segment.kind === 'fact' && segment.evidenceIds.includes(evidenceId))) return;
  const source = sources.find(([key, entry]) => key === evidenceId && entry.runId === runId)?.[1].source;
  if (!source || !('fileId' in source)) return;
  const { fileId, versionId, line, parser, locator } = source;
  if (!items.some(item => item.fileId === fileId && item.versionId === versionId)) return;
  const item = { fileId, versionId };
  if (parser === pdfRevision) {
    if (locator?.kind !== 'page' || locator.method !== 'text' || locator.parseId !== source.parseId ||
        locator.line !== line || source.blockId !== 'p' + locator.page + '-' + line ||
        !Number.isSafeInteger(locator.page) || locator.page < 1 || locator.page > 128) return;
    const { page, rect } = locator;
    const region = locator.precision === 'region' && Array.isArray(rect) && rect.length === 4 &&
      rect.every(n => Number.isFinite(n) && n >= 0 && n <= 1) && rect[0] < rect[2] && rect[1] < rect[3];
    return { item, locator: { kind: 'page' as const, page,
      ...region ? { precision: 'region', rect } : { precision: 'page' } } };
  }
  if (parser !== 'text-lines-v1' && parser !== 'markdown-lines-v2') return;
  return { item, excerpt: source.excerpt, locator: { kind: 'lines' as const, first: source.first ?? line, last: line } };
}

export async function prepareDisclosure(store: ReturnType<typeof openFileLaunches>, actor: string,
  turns: Delivery[], limits: true | ExcerptLimits | undefined, permit: (use: 'Evidence' | 'Meter') => Promise<string | null>,
  citation?: string) {
  if (!limits) return;
  const deliveries = turns.map(turn => ({ runId: turn.runId,
    evidenceIds: citation ? [citation] : turn.segments.flatMap(segment => segment.kind === 'fact' ? segment.evidenceIds : []),
  })).filter(turn => turn.evidenceIds.length);
  if (!deliveries.length || !citation && await permit('Evidence') !== actor || await permit('Meter') !== actor) return;
  const delivery = await store.excerpts(actor, deliveries, limits === true ? undefined : limits);
  if (!delivery.quotes.size) return;
  if (!citation) for (const turn of turns) delivery.annotate(turn.segments);
  return { finish: delivery.finish, excerpt: citation ? delivery.quotes.get(citation) : undefined };
}
