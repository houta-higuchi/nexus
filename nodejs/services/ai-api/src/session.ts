import type { FastifyRequest } from 'fastify';
import { ForbiddenException, UnauthorizedException } from '@nestjs/common';
import type { Principal } from '@nexus/assistant-core';

interface SessionRequest {
  method: string;
  path: string;
  forwarded: string | string[] | undefined;
  body: unknown;
}

export type Session<T = Principal> = (token: string, request: SessionRequest) => Promise<T | null>;

export function bindSession<T>(session: Session<T>, request: FastifyRequest) {
  const token = /^Bearer ([^\s]+)$/i.exec(request.headers.authorization ?? '')?.[1];
  if (!token) throw new UnauthorizedException();
  const path = request.routeOptions.url;
  if (!path) throw new ForbiddenException();
  return session.bind(null, token, {
    method: request.method, path, forwarded: request.headers['x-nexus-operation'], body: request.body,
  });
}

export function assistantSession(issuer: string, request = fetch) {
  const lookup = siteSession('Assistant', issuer, request);
  return async (token: string, route?: SessionRequest) => {
    // A profile lookup alone cannot authorize a guarded HTTP operation.
    if (route !== undefined) throw new ForbiddenException();
    return lookup(token);
  };
}

type Site = 'Assistant' | 'AiAdmin';

// Count decoded bytes, including responses without a Content-Length header.
// Leaving the stream iterator early cancels the response body.
async function iamJson(response: Response): Promise<Record<string, unknown>> {
  if (!response.body) throw Error('IAM 响应为空');
  const chunks = [];
  let size = 0;
  for await (const chunk of response.body) {
    size += chunk.byteLength;
    if (size > 65_536) throw Error('IAM 响应过大');
    chunks.push(chunk);
  }
  const data = JSON.parse(new TextDecoder('utf-8', { fatal: true }).decode(Buffer.concat(chunks)));
  if (!data || typeof data !== 'object' || Array.isArray(data)) throw Error('IAM 响应格式无效');
  return data;
}

function siteSession(application: Site, issuer: string, request: typeof fetch): (token: string) => Promise<Principal | null> {
  const origin = new URL(issuer);
  if (origin.protocol !== 'https:' || origin.href !== origin.origin + '/') {
    throw new Error('需要受信 HTTPS Issuer 根地址');
  }
  const url = new URL('/auth/session?application=' + application, origin);
  return async token => {
    const response = await request(url, {
      headers: { authorization: 'Bearer ' + token },
      redirect: 'error', signal: AbortSignal.timeout(5000),
    });
    if (response.status !== 200) await response.body?.cancel();
    if (response.status === 401) return null;
    if (response.status === 403) throw new ForbiddenException();
    if (response.status !== 200) throw new Error('无法确认会话');
    const { sub, permissions } = await iamJson(response);
    if (typeof sub !== 'string' || !sub.trim() || !Array.isArray(permissions) ||
        permissions.some(item => typeof item !== 'string')) throw new Error('会话格式无效');
    return { sub, permissions };
  };
}

export interface IamOptions {
  application: Site;
  issuer: string;
  authority: string;
  credential: string;
  revision: string;
  routes: Readonly<Record<string, { operation: string; permission: string; allows?: (body: unknown) => boolean }>>;
}

export function iamSession(options: IamOptions, request = fetch): Session {
  const { application, issuer, authority, credential, revision } = options;
  const session = siteSession(application, issuer, request);
  const root = new URL(authority);
  if (!['Assistant', 'AiAdmin'].includes(application) || root.protocol !== 'https:' ||
      root.href !== root.origin + '/' || !revision.trim() || credential.trim().length < 32) {
    throw Error('无效的 IAM 服务配置');
  }
  const decisions = new URL('/authorization/v1/decisions', root);
  const routes = new Map(Object.entries(options.routes));
  return async (token, { method, path, forwarded, body }) => {
    const route = routes.get(method + ' ' + path);
    if (!route?.operation || forwarded !== undefined && forwarded !== route.operation ||
        !route.permission.startsWith(application + '.')) throw new ForbiddenException();
    const user = await session(token);
    if (!user) return null;
    const access = application + '.Access';
    if (!user.permissions.includes(access)) throw new ForbiddenException();
    const { operation, permission } = route;
    const response = await request(decisions, {
      method: 'POST', redirect: 'error', signal: AbortSignal.timeout(5000),
      headers: {
        authorization: 'Bearer ' + credential, 'content-type': 'application/json',
        'x-nexus-subject-proof': token,
      },
      body: JSON.stringify({
        schemaVersion: '1.0', stage: 'service', application, mode: 'user',
        api: operation, operation, revision, capabilities: [],
      }),
    });
    const decision = await iamJson(response);
    if (response.status === 401 && decision.code === 'Subject') return null;
    if (response.status === 403 && (decision.code === 'Subject' || decision.code === 'Operation')) throw new ForbiddenException();
    if (response.status !== 200 || decision.schemaVersion !== '1.0' || decision.stage !== 'service' ||
        decision.revision !== revision || decision.api !== operation || decision.operation !== operation ||
        typeof decision.decisionId !== 'string' || !decision.decisionId.trim() ||
        typeof decision.snapshot !== 'string' || !decision.snapshot.trim() ||
        !Array.isArray(decision.plans) || decision.plans.length ||
        !onlyFields(decision, ['schemaVersion', 'stage', 'revision', 'api', 'operation', 'decisionId', 'snapshot', 'plans'])) {
      throw Error('IAM 决策不可用');
    }
    if (route.allows && !route.allows(body)) throw new ForbiddenException();
    return { sub: user.sub, permissions: [access, permission] };
  };
}

function onlyFields(value: unknown, keys: string[]): value is Record<string, unknown> {
  return !!value && typeof value === 'object' && !Array.isArray(value) &&
    Object.keys(value).every(key => keys.includes(key));
}

function ordinaryQuestion(body: unknown) {
  return onlyFields(body, ['requestId', 'text', 'model', 'parentMessageId', 'intent', 'scope']) &&
    body.intent === 'ask' && onlyFields(body.scope, ['mode']) && body.scope.mode === 'auto';
}

// This service uses its own registered Fastify routes, independent of the gateway.
export function personalSession(options: Omit<IamOptions, 'application' | 'routes'>, request = fetch): Session {
  const permission = 'Assistant.Personal';
  return iamSession({
    ...options, application: 'Assistant',
    routes: {
      'GET /api/ai/assistants': { operation: 'Personal.List', permission },
      'POST /api/ai/conversations': {
        operation: 'Personal.Create', permission,
        allows: body => onlyFields(body, ['requestId', 'assistantId', 'temporary']),
      },
      'GET /api/ai/conversations/:id': { operation: 'Personal.Read', permission },
      'POST /api/ai/conversations/:id/messages': { operation: 'Personal.Ask', permission, allows: ordinaryQuestion },
      'GET /api/ai/runs/:id/events': { operation: 'Personal.Events', permission },
    },
  }, request);
}
