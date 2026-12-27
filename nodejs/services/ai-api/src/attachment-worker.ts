import { isDeepStrictEqual } from 'node:util';
import { randomUUID } from 'node:crypto';
import { fileUuid, type openAttachments } from '@nexus/assistant-core';
import { attachmentWorker, machineToken, readFileJson, ScopeError, taskExecutor, type ScopeConfig, type ScopeService } from '@nexus/file-access';
import { parseText } from '@nexus/knowledge-core';
import type { ModelOptions } from '@nexus/model-core';
import { answerFile, fileAnswerResource } from './file-answer.js';

export type Options = { store: ReturnType<typeof openAttachments>; config: ScopeConfig };
export type Send = (request: Request) => Promise<Response>;

export function admission(config: ScopeConfig, credential: string) {
  return {
    application: 'Assistant', api: 'Attachment.Run', operation: 'Attachment.Run',
    origin: config.authority, revision: config.sourceRevision, credential
  };
}

type Worker = Options & {
  worker: string; data: string; issue: ScopeService; model: ModelOptions<string>; rerank?: ModelOptions<unknown>;
};

export function attachmentAnswerWorker(options: Worker, send: Send = fetch) {
  const { store, config, worker, data, issue, model, rerank } = options;
  if (new Set([worker, data, issue.credential]).size !== 3) throw Error('执行器不可复用');
  const admit = taskExecutor(admission(config, worker), send);
  const access = attachmentWorker(config, data, issue, send);

  function wake(message: { taskId: string }, abort?: AbortSignal) {
    return store.wake(message, {
      ...access, admit, clientId: issue.clientId, revision: config.targetRevision,
      transient: error => !(error instanceof ScopeError) || error.status === 503,
      async answer({ task, version, file, bytes, question, signal, required, check, reserveModel }) {
        const doc = parseText({ ...version, title: file.fileName }, new TextDecoder('utf-8', { fatal: true }).decode(bytes));
        const processing = { revision: doc.parser, get: async () => doc };
        return answerFile({ model, processing }, task.taskId, {
          text: question, scope: { mode: 'selectedOnly', files: [version] },
        }, { required, check, reserveModel, rerank, signal,
          job: () => fileAnswerResource('private-attachments', task.actor, version) });
      },
    }, abort);
  }
  return { pending: store.pending, wake };
}

export async function purgeAttachments(options: Options & ScopeService, send: Send = fetch) {
  const { store, config, credential, clientId, secret } = options;
  const origin = new URL(config.authority);
  if (origin.protocol !== 'https:' || origin.href !== origin.origin + '/' || !config.sourceRevision ||
    credential.length < 32 || credential === secret) throw Error('清理配置无效');
  const taskId = randomUUID();
  const token = await machineToken({ origin: config.issuer, clientId, secret, targetApplication: 'Assistant' }, send)();
  const api = 'Attachment.Purge';
  const operation = { schemaVersion: '1.0', stage: 'task', api, operation: api, revision: config.sourceRevision };
  const response = await send(new Request(new URL('/authorization/v1/decisions', origin), {
    method: 'POST', redirect: 'error', credentials: 'omit', cache: 'no-store', signal: AbortSignal.timeout(5000),
    headers: {
      'content-type': 'application/json', authorization: 'Bearer ' + credential,
      'X-Nexus-Subject-Proof': token, 'X-Nexus-Task-Id': taskId
    },
    body: JSON.stringify({ ...operation, application: 'Assistant', mode: 'machine', capabilities: [] }),
  }));
  const body = await readFileJson(response);
  const { decisionId, snapshot } = body;
  if (response.headers.get('X-Nexus-Task-Id') !== taskId || !fileUuid(response.headers.get('X-Nexus-Task-Actor')) ||
    ![decisionId, snapshot].every(v => typeof v === 'string' && v.trim()) ||
    !isDeepStrictEqual(body, { ...operation, decisionId, snapshot, plans: [] })) throw Error('清理未获准');
  return store.purge();
}
