import { NotReady, answerSelectedFiles, type FileUse, type ExcerptLimits, type OriginalFileAnswer, type FileQuestion } from '@nexus/assistant-core';
import { readSelectedClause, selectedRevision, findSelectedEvidence, rerankCandidates, type openFileProcessing, type SelectedDocument } from '@nexus/knowledge-core';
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


type Question = Pick<FileQuestion, 'text' | 'scope'>;
type Delivery = {
  signal?: AbortSignal;
  required: (action: Usage) => Promise<void>;
  check: (items: Version[]) => Promise<{ callId: string }[]>;
  rerank?: ModelOptions<unknown>;
  reserveModel?: () => Promise<void>;
};

export type Usage = FileUse;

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

  const answer = (config: Answers, runId: string, question: Question, reserveModel: () => Promise<void>,
    original?: OriginalFileAnswer) => answerFile(config, runId, question, { required, check, job, reserveModel }, original);

  async function ready(config: Answers, selection: Version[]) {
    await required('Retrieve');
    for (const file of selection) {
      const doc = await config.processing.get(job(file, config));
      if (!doc || doc.fileId !== file.fileId || doc.versionId !== file.versionId) return false;
    }
    return true;
  }

  return { check, prepare, answer, ready };
}

export async function answerFile(config: Answers, runId: string, question: Question,
  delivery: Delivery & { job: (item: Version, config: Answers) => ReturnType<typeof fileAnswerResource> },
  original?: OriginalFileAnswer) {
  const { rerank } = delivery;
  function callSignal() {
    const limit = AbortSignal.timeout(30_000);
    return delivery.signal ? AbortSignal.any([delivery.signal, limit]) : limit;
  }
  return answerSelectedFiles(runId, question, {
    required: delivery.required,
    check: delivery.check,
    reserveModel: delivery.reserveModel,
    readSelectedClause,
    async find(item, text, expand) {
      const document = await config.processing.get(delivery.job(item, config));
      if (!document || document.fileId !== item.fileId || document.versionId !== item.versionId) return;
      return findSelectedEvidence(document, text, expand);
    },
    rerank: rerank && (async (text, candidates, authorize) => {
      const session = createModelSession({
        ...rerank, purpose: 'rerank',
        async send(request, signal, call) {
          await authorize();
          if (rerank.authorized(request.deployment) !== true) throw new AccessDenied();
          signal?.throwIfAborted();
          return rerank.send(request, signal, call);
        },
      });
      return rerankCandidates(session, text, candidates, callSignal());
    }),
    async model(text, candidates, authorize) {
      const parts = candidates.map(candidate => ({
        kind: 'document' as const, level: 'Restricted' as const, content: JSON.stringify(candidate),
      }));
      const session = createModelSession({
        ...config.model,
        async send(request, signal, call) {
          if (!config.model.authorized(request.deployment)) throw new AccessDenied();
          await authorize();
          signal?.throwIfAborted();
          return config.model.send(request, signal, call);
        },
      });
      return session.invoke({ parts: [{ kind: 'user', level: 'Restricted', content: text }, ...parts] },
        callSignal());
    },
  }, original);
}
