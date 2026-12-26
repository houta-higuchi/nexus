import { textPosition, type ExcerptLimits, EvidenceBook, verifyFileAnswer, type FileQuestion } from '@nexus/assistant-core';
import { searchSelectedText, type openFileProcessing, type parseText } from '@nexus/knowledge-core';
import { createModelSession, type ModelOptions } from '@nexus/model-core';
import type { onlineFileReader, Version } from '@nexus/file-access';

export function isTextSource(item: { type: string }) {
  return item.type === 'text/plain' || item.type === 'text/markdown';
}

export type Processing = ReturnType<typeof openFileProcessing<ReturnType<typeof parseText>>>;
export type Answers = {
  processing: Pick<Processing, 'get'>;
  share?: (actor: string, file: Version) => string | undefined;
  prepare?: Processing['process'];
  model: ModelOptions<string>;
  excerpts?: true | ExcerptLimits;
};

export class AccessDenied extends Error {}
export class NotReady extends Error {}

export type Usage = 'Parse' | 'Retrieve' | 'Expand' | 'Tool' | 'Model' | 'Publish';

export function fileAnswerResource(tenant: string, actor: string, file: Version, share?: Answers['share']) {
  const scope = share?.(actor, file);
  return { fileId: file.fileId, versionId: file.versionId,
    share: JSON.stringify([tenant, scope ? ['shared', scope] : actor, 'qa', 'restricted-v1']) };
}

export function fileAccess(reader: ReturnType<typeof onlineFileReader>, userToken: string,
  actor: string, tenant: string, authorize: (action: Usage) => Promise<string | null>) {
  const job = (item: Version, config: Answers) => fileAnswerResource(tenant, actor, item, config.share);
  async function required(action: Parameters<typeof authorize>[0]) {
    if (await authorize(action) !== actor) throw new AccessDenied();
  }
  async function check(selection: Version[]) {
    const proofs = [];
    for (const item of selection) {
      const proof = await reader.check({ userToken, selection }, item);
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
      if (!isTextSource(item)) continue;
      await required('Parse');
      const signal = AbortSignal.timeout(25_000);
      const result = await config.prepare(job(item, config), async () => {
        const response = await reader.content({ userToken, selection }, { fileId: item.fileId, versionId: item.versionId }, signal);
        if (!response) throw new AccessDenied();
        const chunks = [];
        let size = 0;
        for await (const chunk of response.value) {
          size += chunk.byteLength;
          if (size > 1_048_576) throw new NotReady();
          chunks.push(chunk);
        }
        return { fileId: item.fileId, versionId: item.versionId, type: item.type,
          title: item.fileName, bytes: Buffer.concat(chunks) };
      }, signal);
      if (result.status !== 'ready') throw new NotReady();
    }
  }

  const answer = (config: Answers, runId: string, question: FileQuestion) =>
    answerFile(config, runId, question, { required, check, job });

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

export async function answerFile(config: Answers, runId: string, { text, scope: { files } }: FileQuestion,
    { required, check, job, reserveModel }: {
      required: (action: Usage) => Promise<void>;
      check: (items: Version[]) => Promise<{ callId: string }[]>;
      job: (item: Version, config: Answers) => ReturnType<typeof fileAnswerResource>;
      reserveModel?: () => Promise<void>;
    }) {
    const book = new EvidenceBook(runId, files);
    await required('Tool');
    const proofs = await check(files);
    const parts = [];
    for (const [index, item] of files.entries()) {
      await required('Retrieve');
      const document = await config.processing.get(job(item, config));
      if (!document || document.fileId !== item.fileId || document.versionId !== item.versionId) throw new NotReady();
      let proof = proofs[index]!;
      const { source } = await searchSelectedText(document, text, async () => {
        await required('Expand');
        proof = (await check(files))[index]!;
        return files;
      });
      if (!source) continue;
      const evidence = book.register(proof.callId, {
        ...source, position: textPosition(document.lines, source.line, source.excerpt),
      });
      parts.push({ kind: 'document' as const, level: 'Restricted' as const,
        content: JSON.stringify({ ...item, ...evidence }) });
    }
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
    const verified = verifyFileAnswer(book, draft);
    await required('Publish');
    await check(files);
    return verified;
  }
