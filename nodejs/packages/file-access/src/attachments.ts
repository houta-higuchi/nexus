import { isUtf8 } from 'node:buffer';
import { createHash } from 'node:crypto';
import type { Version } from './validation.js';
import { json, type TaskRecord } from './iam.js';
import { bytes, decision, delegation, empty, requireScope, use, uuid, type ScopeTrace, type ScopeConfig, type ScopeService, type Send } from './scope.js';

const processing = {
  'Attachment.Parse': use('parse', ['fileId', 'versionId', 'content']),
  'Attachment.Retrieve': use('retrieve', ['candidates']),
  'Attachment.Rerank': use('rerank', ['candidates']),
  'Attachment.Model': use('model', ['context']),
  'Attachment.Publish': use('publish', [], 'Create', ['answer', 'evidence']),
  'Attachment.Meter': use('meter', [], 'Edit', ['positions', 'count']),
};
const permissions = {
  ...processing,
  'Attachment.Upload': use('upload', ['fileName', 'fileId', 'versionId', 'version', 'expiresAt', 'conversationId'],
    'Create', ['requestId', 'fileName', 'content']),
  'Attachment.Reuse': use('reuse', ['fileId', 'versionId', 'conversationId'], 'Create', ['requestId']),
  'Attachment.Ask': use('qa', ['runId'], 'Create', ['requestId', 'text']),
  'Attachment.History': use('history', ['fileId', 'versionId', 'version', 'fileName', 'expiresAt', 'turns']),
  'Attachment.Result': use('result', ['status', 'answer', 'evidence']),
  'Attachment.Cancel': use('cancel', ['status'], 'Edit', ['requestId']),
  'Attachment.Replay': use('replay', ['sequence', 'event', 'data']),
  'Attachment.Preview': use('preview', ['lines']),
  'Attachment.Download': use('download', ['fileName', 'content']),
};
const group = 'private-attachments';

type Job = TaskRecord & { callId: string };
type Upload = { fileName: string; requestId: string; content: string };
const limit = 1024 ** 2;

function safeName(name: string) {
  return typeof name === 'string' && name.length <= 128 && name.trim() === name &&
    !name.startsWith('.') && /\.txt$/i.test(name) && !/[\p{Cc}\p{Cf}\\/:*?"<>|]/u.test(name);
}
function versionCall(identity: string | Job, source: string, { fileId, versionId }: Version,
  kind: 'Check' | 'Content' | 'Original' | 'Lines') {
  requireScope(uuid(fileId) && uuid(versionId), 404);
  const task = typeof identity === 'string' ? undefined : identity;
  if (task) requireScope(uuid(task.actor) && (kind === 'Check' || kind === 'Content'), 403);
  const purpose = task ? 'qa' : permissions[source as keyof typeof permissions]?.purpose;
  requireScope(task || Object.hasOwn(permissions, source) && !Object.hasOwn(processing, source) &&
    source !== 'Attachment.Upload', 403);
  const suffix = kind === 'Original' ? 'download' : kind.toLowerCase();
  const method: 'POST' | 'GET' = kind === 'Check' || kind === 'Lines' ? 'POST' : 'GET';
  return {
    source: task ? 'Attachment.Run' : source, target: 'FileAttachment.' + kind, purpose, task,
    token: typeof identity === 'string' ? identity : identity.proof, args: { fileId, versionId },
    path: '/' + fileId + '/versions/' + versionId + '/' + suffix, method,
  };
}
const content = (response: Response) => bytes(response, 'application/octet-stream', limit);

export function attachmentSite(config: ScopeConfig, site: string, online: ScopeService, send: Send = fetch, trace?: ScopeTrace) {
  const authorize = decision(group, config, site, permissions, send, undefined, trace);
  const call = delegation(group, config, online, send, trace);
  return {
    authorize: (token: string, api: string, signal?: AbortSignal) => authorize(token, api, signal),
    async create(token: string, input: Upload, signal?: AbortSignal) {
      const { requestId, fileName, content } = input;
      requireScope(Object.keys(input).length === 3 && uuid(requestId) && safeName(fileName) &&
        typeof content === 'string' && content.length <= 1398104, 400);
      const body = Buffer.from(content, 'base64');
      const length = body.length;
      requireScope(length && length <= limit && body.toString('base64') === content &&
        isUtf8(body) && !body.includes(0) && !(length === 3 && body.toString() === '\uFEFF'), 400);
      const sha256 = createHash('sha256').update(body).digest('hex');
      return call({ source: 'Attachment.Upload', target: 'FileAttachment.Create', token, purpose: 'upload',
        path: '', method: 'POST', args: { requestId, fileName, length, sha256 }, body: { requestId, fileName, content } },
      async response => {
        const result = await json(response);
        const { fileId, versionId, expiresAt } = result;
        requireScope(Object.keys(result).length === 5 && uuid(fileId) && uuid(versionId) &&
          result.fileName === fileName && result.version === 1 && Number.isSafeInteger(expiresAt));
        requireScope(expiresAt > Date.now(), 404);
        if (trace) trace.versionId = versionId;
        return { fileId, versionId, fileName, expiresAt: expiresAt as number, version: 1 as const };
      }, signal);
    },
    async check(token: string, api: string, version: Version, signal?: AbortSignal) {
      return call(versionCall(token, api, version, 'Check'), empty, signal);
    },
    async content(token: string, version: Version, signal?: AbortSignal) {
      return call(versionCall(token, 'Attachment.Ask', version, 'Content'), content, signal);
    },
    async lines(token: string, version: Version, first: number, last: number, signal?: AbortSignal) {
      requireScope(Number.isSafeInteger(first) && Number.isSafeInteger(last) && first >= 1 && first <= last &&
        last - first < 100, 400);
      const request = versionCall(token, 'Attachment.Preview', version, 'Lines');
      return call({ ...request, args: { ...request.args, first, last }, body: { first, last } }, async response => {
        const result = await json(response, 6 * 65536 + 1024);
        const { lines } = result;
        requireScope(Object.keys(result).length === 1 && Array.isArray(lines) && lines.length === last - first + 1 &&
          lines.every(line => typeof line === 'string' && !/[\r\n\0]/.test(line)) && Buffer.byteLength(lines.join('')) <= 65536);
        return lines as string[];
      }, signal);
    },
    async original(token: string, version: Version, signal?: AbortSignal) {
      return call(versionCall(token, 'Attachment.Download', version, 'Original'), async response => {
        const match = /^attachment; filename\*=UTF-8''([A-Za-z0-9._~%-]+)$/.exec(response.headers.get('content-disposition') ?? '');
        requireScope(match?.[1]);
        const fileName = decodeURIComponent(match[1]);
        requireScope(safeName(fileName));
        return { fileName, content: await content(response) };
      }, signal);
    },
  };
}

export function attachmentWorker(config: ScopeConfig, taskData: string, worker: ScopeService, send: Send = fetch) {
  const call = delegation(group, config, worker, send);
  const check = decision(group, config, taskData, processing, send);
  return {
    async content(job: Job, version: Version, signal?: AbortSignal) {
      return call(versionCall(job, 'Attachment.Run', version, 'Content'), content, signal);
    },
    async check(job: Job, version: Version, signal?: AbortSignal) {
      return call(versionCall(job, 'Attachment.Run', version, 'Check'), empty, signal);
    },
    async authorize({ actor, proof, taskId }: TaskRecord, api: string, signal?: AbortSignal) {
      requireScope(uuid(taskId) && await check(proof, api, signal, taskId) === actor, 403);
      return actor;
    },
  };
}

export function attachmentVerifier(config: ScopeConfig, credential: string, clientId: string, roleId: string, send: Send = fetch) {
  const api = 'Attachment.VerifyTask';
  requireScope(clientId && uuid(roleId));
  const check = decision(group, config, credential, { [api]: use('verifyTask', []) }, send, { clientId, roleId });
  return async (token: string, signal?: AbortSignal) => { await check(token, api, signal); };
}
