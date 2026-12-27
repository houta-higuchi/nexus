import { randomUUID } from 'node:crypto';
import { deliveryAudit, type AuditSink } from './delivery-audit.js';
import { Module } from '@nestjs/common';
import { NestFactory } from '@nestjs/core';
import { FastifyAdapter, type NestFastifyApplication } from '@nestjs/platform-fastify';
import type { FastifyInstance, FastifyReply, FastifyRequest } from 'fastify';
import { AttachmentFailure, fileUuid } from '@nexus/assistant-core';
import { attachmentSite, attachmentVerifier, decodeFileJson, ScopeError, taskSubmitter, type ScopeService } from '@nexus/file-access';
import { admission, type Options, type Send } from './attachment-worker.js';

const root = '/api/ai/private-attachments';
const chat = root + '/conversations/:conversationId';
const run = root + '/runs/:runId';
const evidence = run + '/evidence/:evidenceId';
const routes = [
  ['POST', root, 'Upload'], ['POST', chat + '/reuse', 'Reuse'], ['POST', chat + '/messages', 'Ask'],
  ['GET', chat, 'History'], ['GET', run, 'Result'], ['POST', run + '/cancel', 'Cancel'],
  ['GET', run + '/events', 'Replay'], ['GET', evidence + '/preview', 'Preview'], ['GET', evidence + '/download', 'Download'],
] as const;

function fail(reply: FastifyReply, error: unknown) {
  const status = error instanceof ScopeError || error instanceof AttachmentFailure ? error.status : 503;
  const code = { 400: 'Request', 401: 'Subject', 403: 'Operation', 404: 'NotFound', 409: 'Conflict', 422: 'InvalidInput', 503: 'Unavailable' }[status];
  return reply.header('cache-control', 'no-store').code(status).send({ code, correlationId: reply.request.id });
}

function parse(app: FastifyInstance, bodyLimit: number) {
  app.removeAllContentTypeParsers();
  app.addContentTypeParser<Buffer>('application/json', { parseAs: 'buffer', bodyLimit }, (_, bytes, done) => {
    try { done(null, decodeFileJson(bytes)); } catch { done(Error('Request')); }
  });
  app.setErrorHandler((_, req, reply) => fail(reply, new ScopeError(400)));
}

function identity(req: FastifyRequest, operation?: string) {
  const token = /^Bearer ([^\s,]+)$/.exec(req.headers.authorization ?? '')?.[1];
  if (!token || req.protocol !== 'https' || req.headers.cookie !== undefined ||
    req.raw.rawHeaders.filter((h, i) => i % 2 === 0 && h.toLowerCase() === 'authorization').length !== 1 ||
    Object.keys(req.headers).some(h => h.startsWith('x-nexus-') &&
      !(operation && h === 'x-nexus-csrf' && req.headers[h] === '1') &&
      !(h === 'x-nexus-operation' && operation && req.headers[h] === operation))) throw new ScopeError(401);
  return token;
}

function verifyShape(value: unknown) {
  function fields(data: unknown, names: string[]): data is Record<string, unknown> {
    return !!data && typeof data === 'object' && Object.keys(data).length === names.length &&
      names.every(key => Object.hasOwn(data, key));
  }
  if (!fields(value, ['actorId', 'clientId', 'target', 'call'])) return false;
  const { actorId, clientId, target, call } = value;
  return fileUuid(actorId) && typeof clientId === 'string' && !!clientId.trim() &&
    fields(target, ['application', 'api', 'operation', 'revision']) &&
    target.application === 'File' && typeof target.revision === 'string' &&
    target.api === target.operation && (target.api === 'FileAttachment.Check' || target.api === 'FileAttachment.Content') &&
    fields(call, ['taskId', 'callId', 'purpose', 'fileId', 'versionId']) && call.purpose === 'qa' &&
    [call.taskId, call.callId, call.fileId, call.versionId].every(fileUuid);
}

export function registerAttachmentVerification(app: FastifyInstance, options: Options & {
  credential: string; clientId: string; roleId: string;
}, send: Send = fetch) {
  const { store, config, credential, clientId, roleId } = options;
  const authorize = attachmentVerifier(config, credential, clientId, roleId, send);
  app.register(async internal => {
    parse(internal, 8192);
    const path = '/internal/ai/private-attachment-tasks/';
    internal.post<{ Params: { taskId: string } }>(path + ':taskId/verify', async (req, reply) => {
      try {
        const token = identity(req);
        const { taskId } = req.params;
        if (!fileUuid(taskId) || req.url !== path + taskId + '/verify' || !verifyShape(req.body)) throw new ScopeError(400);
        await authorize(token);
        if (!await store.verify(taskId, req.body)) throw new ScopeError(404);
        return reply.header('cache-control', 'no-store').code(204).send();
      } catch (error) { return fail(reply, error); }
    });
  });
}

type Site = Options & {
  audit: AuditSink; site: string; online: ScopeService; submit: string; https?: { key: Buffer; cert: Buffer };
};
type Body = { requestId: string; fileName: string; content: string; text: string };

function validate(req: FastifyRequest, path: string, action: string) {
  const { conversationId, runId, evidenceId } = req.params as Record<string, string>;
  const url = path.replace(':conversationId', conversationId ?? '').replace(':runId', runId ?? '')
    .replace(':evidenceId', evidenceId ?? '');
  if (url !== req.url || conversationId && !fileUuid(conversationId) || runId && !fileUuid(runId) ||
    evidenceId && (!evidenceId.startsWith('ev_') || !fileUuid(evidenceId.slice(3)))) throw new ScopeError(400);
  const body = req.body as Body;
  if (req.method === 'GET') {
    if (body !== undefined) throw new ScopeError(400);
  } else {
    const count = action === 'Upload' ? 3 : action === 'Ask' ? 2 : 1;
    if (!fileUuid(body?.requestId) || Object.keys(body).length !== count ||
      action === 'Ask' && (typeof body.text !== 'string' || !body.text.trim() || body.text.length > 8000 || body.text.includes('\0')) ||
      action === 'Upload' && (typeof body.content !== 'string' || typeof body.fileName !== 'string')) throw new ScopeError(400);
  }
  const cursor = req.headers['last-event-id'];
  if (cursor !== undefined && (action !== 'Replay' || cursor !== '0' && cursor !== '1')) throw new ScopeError(400);
  return { conversationId, runId, evidenceId, body, cursor };
}

@Module({})
class PrivateAttachments { }

export async function createAttachmentApp(options: Site, send: Send = fetch) {
  const { store, site, online, config, https, submit } = options;
  if (new Set([site, online.credential, submit]).size !== 3) throw Error('执行器不可复用');
  const audit = deliveryAudit(options.audit);
  const accept = taskSubmitter(admission(config, submit), send);
  const adapter = new FastifyAdapter({ requestIdHeader: false, genReqId: () => randomUUID(), bodyLimit: 1500000, ...https && { https } });
  adapter.getInstance().register(async app => {
    parse(app, 1500000);
    for (const [method, url, action] of routes) {
      app.route({
        method, url, exposeHeadRoute: false,
        async onRequest(_, reply) {
          if (!audit.start(reply, 'Attachment.' + action)) return fail(reply, new ScopeError(503));
        },
        async handler(req, reply) {
          reply.header('cache-control', 'no-store');
          const abort = new AbortController();
          reply.raw.once('close', () => abort.abort());
          const signal = AbortSignal.any([abort.signal, AbortSignal.timeout(60000)]);
          try {
            const trace = audit.trace(reply);
            const file = attachmentSite(config, site, online, send, trace);
            const api = 'Attachment.' + action;
            const token = identity(req, api);
            const { conversationId, runId, evidenceId, body, cursor } = validate(req, url, action);
            const actor = await file.authorize(token, api, signal);
            async function permit(use: string) {
              if (await file.authorize(token, 'Attachment.' + use, signal) !== actor) throw new ScopeError(403);
            }
            if (action === 'Upload') {
              const created = await file.create(token, body, signal);
              await permit(action);
              const id = await store.bind(actor, body.requestId, created, Buffer.from(body.content, 'base64'));
              store.fresh(created);
              return { conversationId: id, ...created };
            }
            const item = conversationId ? await store.selection(actor, conversationId) : await store.runFile(actor, runId!);
            trace.versionId = item.versionId;
            async function check(use: string) {
              store.fresh(item);
              await permit(use);
              await file.check(token, 'Attachment.' + use, item, signal);
              store.fresh(item);
            }
            await check(action);
            if (action === 'History') {
              const turns = await store.history(actor, conversationId!);
              const allowed = await store.actions(check, error =>
                error instanceof ScopeError && [403, 404].includes(error.status));
              reply.header('X-Nexus-Actions', allowed.join(','));
              return { ...item, turns };
            }
            if (action === 'Reuse') {
              const id = await store.reuse(actor, conversationId!, body.requestId);
              await check(action);
              return { conversationId: id };
            }
            if (action === 'Ask') {
              const id = await store.ask(actor, conversationId!, body.requestId, body.text, async taskId => {
                const relation = await accept(taskId, token, signal);
                if (!relation || relation.proof === token) throw new ScopeError(403);
                await check(action);
                return relation;
              });
              await check(action);
              return { runId: id };
            }
            if (action === 'Cancel') {
              const status = await store.cancel(actor, runId!, body.requestId);
              await check(action);
              return { status };
            }
            if (action === 'Preview' || action === 'Download') {
              const location = await store.citation(actor, runId!, evidenceId!);
              if (action === 'Preview') {
                const lines = await file.lines(token, item, location.first, location.last, signal);
                if (lines[0] !== location.excerpt) throw new ScopeError(503);
                await check(action);
                return { lines };
              }
              const original = await file.original(token, item, signal);
              await store.verifyBytes(actor, item, original.content);
              if (original.fileName !== item.fileName) throw new ScopeError(503);
              await check(action);
              const name = encodeURIComponent(item.fileName).replace(/[!'()*]/g, c => '%' + c.charCodeAt(0).toString(16));
              return reply.header('content-disposition', "attachment; filename*=UTF-8''" + name)
                .type('application/octet-stream').send(original.content);
            }
            const delivery = await store.deliver(actor, runId!, action, cursor === '1', check, permit,
              error => error instanceof ScopeError && error.status === 403);
            if (action === 'Replay') reply.type('text/event-stream; charset=utf-8');
            if (!delivery) return reply.send('');
            if (delivery.finish) {
              const finish = delivery.finish;
              reply.raw.once('finish', () => { void finish(reply.statusCode === 200 ? 'sent' : 'unsent').catch(() => req.log.warn('附件披露预占待核实')); });
            }
            return action === 'Replay' ? reply.send('id: 1\nevent: result\ndata: ' + JSON.stringify(delivery.body) + '\n\n') :
              delivery.body;
          } catch (error) { return fail(reply.type('application/json'), error); }
        },
      });
    }
  });
  return NestFactory.create<NestFastifyApplication>(PrivateAttachments, adapter, { logger: false, abortOnError: false });
}
