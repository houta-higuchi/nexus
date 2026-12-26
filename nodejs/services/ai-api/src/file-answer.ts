import { textPosition, type ExcerptLimits, EvidenceBook, verifyFileAnswer, rebindFileAnswer, type OriginalFileAnswer, type FileQuestion } from '@nexus/assistant-core';
import { readSelectedClause, findPageLimit, pdfCoverage, pdfTextRevision, selectedRevision, searchSelectedText, rerankCandidates, type openFileProcessing, type SelectedDocument } from '@nexus/knowledge-core';
import { createModelSession, type ModelOptions } from '@nexus/model-core';
import type { onlineFileReader, Version } from '@nexus/file-access';

export function isTextSource(item: { type: string }, config: Answers) {
  return item.type === 'text/plain' || item.type === 'text/markdown' ||
    item.type === 'application/pdf' && config.processing.revision === selectedRevision;
}

export type Processing = ReturnType<typeof openFileProcessing<SelectedDocument>>;
export type Answers = {
  processing: Pick<Processing, 'get' | 'revision'>;
  share?: (actor: string, file: Version) => string | undefined;
  prepare?: Processing['process'];
  model: ModelOptions<string>;
  excerpts?: true | ExcerptLimits;
};

export class AccessDenied extends Error {}
export class Recheck extends Error {}
export class HiddenVersion extends Error {}
export class NotReady extends Error {}
export class Reanalyze extends Error {}

type Question = Pick<FileQuestion, 'text' | 'scope'>;
type Candidate = Version & { evidenceId: string; excerpt: string };
type Delivery = {
  required: (action: Usage) => Promise<void>;
  check: (items: Version[]) => Promise<{ callId: string }[]>;
  rerank?: ModelOptions<unknown>;
  reserveModel?: () => Promise<void>;
};

export type Usage = 'Parse' | 'Retrieve' | 'Expand' | 'Tool' | 'Rerank' | 'Model' | 'Publish';

export function fileAnswerResource(tenant: string, actor: string, file: Version, share?: Answers['share']) {
  const scope = share?.(actor, file);
  return { fileId: file.fileId, versionId: file.versionId,
    share: JSON.stringify([tenant, scope ? ['shared', scope] : actor, 'qa', 'restricted-v1']) };
}

export function fileAccess(reader: ReturnType<typeof onlineFileReader>, userToken: string,
  actor: string, tenant: string, authorize: (action: Usage | 'Latest') => Promise<string | null>, requireCurrent = false) {
  const job = (item: Version, config: Answers) => fileAnswerResource(tenant, actor, item, config.share);
  async function required(action: Parameters<typeof authorize>[0]) {
    if (await authorize(action) !== actor) throw new AccessDenied();
  }
  async function check(selection: Version[]) {
    const proofs = [];
    for (const item of selection) {
      const proof = await reader.check({ userToken, selection, requireCurrent }, item);
      if (!proof && requireCurrent) {
        // Never infer a new revision from a rejection alone. Authorize both the original and the actual current version.
        if (await authorize('Latest') !== actor || !await reader.check({ userToken, selection }, item))
          throw new HiddenVersion();
        const visible = await reader.current({ userToken, selection }, item.fileId);
        if (visible && visible.value.versionId !== item.versionId) throw new Recheck();
        throw new HiddenVersion();
      }
      if (!proof) throw new AccessDenied();
      proofs.push(proof);
    }
    return proofs;
  }

  // Isolated fixture enrols this work with the Knowledge processor before asking.
  // The question path itself can only read a completed job.
  async function prepare(config: Answers, selection: (Version & { type: string; fileName: string })[]) {
    if (!config.prepare) return;
    for (const item of selection) {
      if (!isTextSource(item, config)) continue;
      await required('Parse');
      const signal = AbortSignal.timeout(25_000);
      const result = await config.prepare(job(item, config), async () => {
        const response = await reader.content({ userToken, selection }, { fileId: item.fileId, versionId: item.versionId }, signal);
        if (!response) throw new AccessDenied();
        const chunks = [];
        let size = 0;
        for await (const chunk of response.value) {
          size += chunk.byteLength;
          if (size > (item.type === 'application/pdf' ? 16 * 1024 ** 2 : 1_048_576)) throw new NotReady();
          chunks.push(chunk);
        }
        return { fileId: item.fileId, versionId: item.versionId, type: item.type,
          title: item.fileName, bytes: Buffer.concat(chunks) };
      }, signal);
      if (result.status !== 'ready') throw new NotReady();
    }
  }

  async function regenerate(config: Answers, runId: string, question: Question, original: OriginalFileAnswer) {
    const files = question.scope.files;
    const book = new EvidenceBook(runId, files);
    let candidates;
    try {
      candidates = rebindFileAnswer(book, files, original);
    } catch {
      throw new Reanalyze();
    }
    return publish(config, question, book, candidates, { required, check });
  }

  const answer = (config: Answers, runId: string, question: Question) =>
    answerFile(config, runId, question, { required, check, job });

  async function ready(config: Answers, selection: Version[]) {
    await required('Retrieve');
    for (const file of selection) {
      const doc = await config.processing.get(job(file, config));
      if (!doc || doc.fileId !== file.fileId || doc.versionId !== file.versionId) return false;
    }
    return true;
  }

  return { check, prepare, answer, ready, regenerate };
}

export async function answerFile(config: Answers, runId: string, question: Question,
    delivery: Delivery & { job: (item: Version, config: Answers) => ReturnType<typeof fileAnswerResource> }) {
    const { required, check, job } = delivery;
    const { text, scope: { files } } = question;
    const book = new EvidenceBook(runId, files);
    await required('Tool');
    const proofs = await check(files);
    const candidates = [];
    for (const [index, item] of files.entries()) {
      await required('Retrieve');
      const document = await config.processing.get(job(item, config));
      if (!document || document.fileId !== item.fileId || document.versionId !== item.versionId) throw new NotReady();
      let proof = proofs[index]!;
      if ('pages' in document) {
        if (document.parser !== pdfTextRevision || document.kind !== 'page') throw new NotReady();
        const note = pdfCoverage(document);
        if (note) book.noteCoverage(note);
        const source = findPageLimit(document, text);
        if (source) candidates.push({ ...item, ...book.register(proof.callId, source) });
        continue;
      }
      const { source } = await searchSelectedText(document, text, async () => {
        await required('Expand');
        proof = (await check(files))[index]!;
        return files;
      });
      if (!source) continue;
      const evidence = book.register(proof.callId, {
        ...source, position: textPosition(document.lines, source.line, source.excerpt),
      });
      candidates.push({ ...item, ...evidence });
    }
    const { rerank } = delivery;
    if (!rerank || !candidates.length) return publish(config, question, book, candidates, delivery);
    // The isolated Worker alone supplies this deployment. An authorization failure cannot fall back to inference.
    const session = createModelSession({
      ...rerank, purpose: 'rerank',
      async send(request, signal, call) {
        await required('Rerank');
        await check(files);
        if (rerank.authorized(request.deployment) !== true) throw new AccessDenied();
        signal?.throwIfAborted();
        return rerank.send(request, signal, call);
      },
    });
    const ordered = await rerankCandidates(session, text, candidates, AbortSignal.timeout(30_000));
    return publish(config, question, book, ordered, delivery);
  }

async function publish(config: Answers, { text, scope: { files } }: Question, book: EvidenceBook, candidates: Candidate[],
    { required, check, reserveModel }: Delivery) {
    const parts = candidates.map(candidate => ({
      kind: 'document' as const, level: 'Restricted' as const, content: JSON.stringify(candidate),
    }));
    let draft = '[]';
    if (parts.length) {
      const session = createModelSession({
        ...config.model,
        async send(request, signal, call) {
          await required('Model');
          await check(files);
          if (!config.model.authorized(request.deployment)) throw new AccessDenied();
          signal?.throwIfAborted();
          await reserveModel?.();
          return config.model.send(request, signal, call);
        },
      });
      draft = await session.invoke({ parts: [{ kind: 'user', level: 'Restricted', content: text }, ...parts] },
        AbortSignal.timeout(30_000));
    }
    const verified = verifyFileAnswer(book, draft, { files, readSelectedClause });
    await required('Publish');
    await check(files);
    return verified;
  }
