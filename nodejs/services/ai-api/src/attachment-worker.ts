import { isDeepStrictEqual } from 'node:util';
import { randomUUID } from 'node:crypto';
import { AttachmentFailure, fileUuid, type openAttachments } from '@nexus/assistant-core';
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

  async function wake(message: { taskId: string }, abort?: AbortSignal) {
    if (!fileUuid(message?.taskId) || Object.keys(message).length !== 1) return false;
    const claimed = await store.claim(message.taskId);
    if (!claimed) return false;
    const lease = claimed;
    const { task, file, version } = lease;
    const timeout = AbortSignal.timeout(50000);
    const signal = abort ? AbortSignal.any([timeout, abort]) : timeout;
    let sent = lease.sent;

    async function required(use: string) {
      // 在本次选中的单个 TXT 内查找和补全相邻行，均只使用 Retrieve。
      const api = use === 'Tool' || use === 'Expand' ? 'Retrieve' : use;
      await access.authorize(task, 'Attachment.' + api, signal);
      await lease.clear();
    }
    async function call(target: 'Check' | 'Content') {
      const callId = randomUUID();
      await lease.register(target, issue.clientId, config.targetRevision, callId);
      const job = { ...task, callId };
      try {
        if (target === 'Content') return await access.content(job, version, signal);
        await access.check(job, version, signal);
        return callId;
      } finally {
        await lease.clear();
      }
    }
    async function check() {
      const callId = await call('Check');
      if (typeof callId !== 'string') throw Error();
      return [{ callId }];
    }

    try {
      if (!await admit(task, signal) || sent || lease.attempt > 3) {
        await lease.finish();
        return false;
      }
      await required('Parse');
      await check();
      const bytes = await call('Content');
      if (!Buffer.isBuffer(bytes)) throw Error();
      await store.verifyBytes(task.actor, version, bytes);
      await required('Parse');
      await check();
      const doc = parseText({ ...version, title: file.fileName }, new TextDecoder('utf-8', { fatal: true }).decode(bytes));
      const processing = { revision: doc.parser, get: async () => doc };
      const answer = await answerFile({ model, processing }, task.taskId,
        { text: lease.question, scope: { mode: 'selectedOnly', files: [version] } }, {
        required, check, rerank, job: () => fileAnswerResource('private-attachments', task.actor, version),
        async reserveModel() {
          await lease.reserveModel();
          sent = true;
          signal.throwIfAborted();
        },
      });
      signal.throwIfAborted();
      await lease.finish(answer);
      return true;
    } catch (error) {
      if (error instanceof AttachmentFailure) return false;
      const retry = !sent && lease.attempt < 3 && (!(error instanceof ScopeError) || error.status === 503);
      try {
        if (retry) await lease.retry();
        else await lease.finish();
      } catch (failure) {
        if (!(failure instanceof AttachmentFailure)) throw failure;
      }
      return false;
    }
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
