import type { ModelOptions } from '@nexus/model-core';
import { isDeepStrictEqual } from 'node:util';
import { fileUuid, type openFileJobs } from '@nexus/assistant-core';
import { machineToken, taskExecutor, workerFileReader, type TaskRecord, type Version } from '@nexus/file-access';
import { answerFile, AccessDenied, fileAnswerResource, isTextSource, type Answers, type Processing, type Usage } from './file-answer.js';
import { contracts, parse } from './file-launch.js';

type Jobs = ReturnType<typeof openFileJobs>;
type Config = {
  authority: string; issuer: string; file: string; sourceRevision: string; targetRevision: string;
  worker: string; data: string; issue: { credential: string; clientId: string; secret: string };
};
type Send = (request: Request) => Promise<Response>;

async function taskUse(config: Config, task: TaskRecord, use: Usage, send: Send, signal: AbortSignal) {
  const api = 'FileQa.' + use;
  const expected = {
    schemaVersion: '1.0', stage: 'task', mode: 'onBehalfTask', taskId: task.taskId,
    entry: { application: 'Assistant', api, operation: api, revision: config.sourceRevision },
  };
  const response = await send(new Request(new URL('/authorization/v1/file-qa-decisions', config.authority), {
    method: 'POST', redirect: 'error', cache: 'no-store', credentials: 'omit',
    signal: AbortSignal.any([signal, AbortSignal.timeout(5000)]),
    headers: { 'Content-Type': 'application/json', authorization: 'Bearer ' + config.data, 'X-Nexus-Subject-Proof': task.proof },
    body: JSON.stringify({ ...expected, capabilities: ['fileQaAssignment'] }),
  }));
  if (response.status !== 200 || !response.body) {
    await response.body?.cancel();
    if ([401, 403].includes(response.status)) throw new AccessDenied();
    throw Error('IAM 不可用');
  }
  const chunks = [];
  let size = 0;
  for await (const chunk of response.body) {
    size += chunk.byteLength;
    if (size > 65536) throw Error('响应过大');
    chunks.push(chunk);
  }
  const body = parse(Buffer.concat(chunks).toString('utf8'));
  const { subject, decisionId, snapshot } = body;
  const seen = new Set<string>();
  const assignments = subject.assignments.map(({ roleId, sourceId }: { roleId: string; sourceId: string }) => {
    if (!fileUuid(roleId) || typeof sourceId !== 'string' || !sourceId.trim() || seen.has(sourceId)) throw new AccessDenied();
    seen.add(sourceId);
    return { roleId, sourceId, organizationId: null, feature: api, source: 'global', boundary: 'self',
      mandatory: { type: 'all' }, ...contracts[use] };
  });
  if (!assignments.length || typeof decisionId !== 'string' || !decisionId.trim() || typeof snapshot !== 'string' ||
      !snapshot.trim() || !isDeepStrictEqual(body, { ...expected, decisionId, snapshot,
        subject: { kind: 'user', subjectId: task.actor, assignments } })) throw new AccessDenied();
}

export function fileAnswerWorker(jobs: Jobs, realm: { tenant: string; assistantId: string }, config: Config,
  answers: Answers & { processing: Processing; rerank?: ModelOptions<unknown> }, send: Send = fetch) {
  if (answers.rerank && realm.tenant !== 'isolated') throw Error('仅限隔离重排');
  const { issue, worker, data, targetRevision } = config;
  if (!data || data.length < 32 || new Set([worker, data, issue.credential]).size !== 3) throw Error('执行器配置无效');
  const admit = taskExecutor({ application: 'Assistant', api: 'FileQa.Run', operation: 'FileQa.Run',
    origin: config.authority, revision: config.sourceRevision, credential: worker }, send);
  const reader = workerFileReader({ ...config, credential: issue.credential },
    machineToken({ ...issue, origin: config.issuer, targetApplication: 'File' }, send), send);
  const wake = (message: { taskId: string }, signal?: AbortSignal) => jobs.wake(realm, message, {
    admit, clientId: issue.clientId, targetRevision,
    async execute(task) {
      const { question, actor, runId, call, signal, active, reserveModel } = task;
      const files = question.scope.files;
      const job = (item: Version) => fileAnswerResource(realm.tenant, actor, item, answers.share);
      async function required(use: Usage) {
        await taskUse(config, task, use, send, signal);
        await active();
      }
      async function check(items: Version[]) {
        const proofs = [];
        for (const item of items) {
          const proof = await call('Check', item, c => reader.check(c, item, signal));
          if (!proof) throw new AccessDenied();
          proofs.push(proof);
        }
        return proofs;
      }
      try {
        await required('Parse');
        await check(files);
        for (const item of files) {
          let denied = false;
          const state = await answers.processing.process(job(item), async () => {
            const meta = await call('Metadata', item, c => reader.metadata(c, item, signal));
            if (!meta) { denied = true; return; }
            const { type, fileName: title } = meta.value;
            if (!isTextSource(meta.value, answers)) return { ...item, type, title, bytes: Buffer.alloc(0) };
            return call('Content', item, async c => {
              const response = await reader.content(c, item, signal);
              if (!response) { denied = true; return; }
              const chunks = [];
              let size = 0;
              for await (const chunk of response.value) {
                size += chunk.byteLength;
                if (size > (type === 'application/pdf' ? 16 * 1024 ** 2 : 1_048_576)) return { ...item, type, title, bytes: Buffer.alloc(0) };
                chunks.push(chunk);
              }
              return { ...item, type, title, bytes: Buffer.concat(chunks) };
            });
          }, signal);
          if (denied) return 'revoked';
          if (state.status === 'pending') return null;
          if (state.status !== 'ready') return state.status === 'version' ? 'unavailable' : state.status;
        }
        return await answerFile(answers, runId, question, { required, check, job, reserveModel, rerank: answers.rerank });
      } catch (error) {
        return error instanceof AccessDenied ? 'revoked' : 'unavailable';
      }
    },
  }, signal);
  return { pending: () => jobs.pendingAnswers(realm), wake };
}
