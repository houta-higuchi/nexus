import { ForbiddenException } from '@nestjs/common';
import type { Principal } from '@nexus/assistant-core';

export type Session = (token: string, method?: string, path?: string, forwarded?: string | string[]) => Promise<Principal | null>;

export function assistantSession(issuer: string, request = fetch): Session {
  const lookup = siteSession('Assistant', issuer, request);
  return async (token, method) => {
    // A profile lookup alone cannot authorize a guarded HTTP operation.
    if (method !== undefined) throw new ForbiddenException();
    return lookup(token);
  };
}

type Site = 'Assistant' | 'AiAdmin';

function siteSession(application: Site, issuer: string, request: typeof fetch): Session {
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
    if (response.status === 401) return null;
    if (response.status === 403) throw new ForbiddenException();
    if (response.status !== 200) throw new Error('无法确认会话');
    const { sub, permissions } = await response.json() as Partial<Principal>;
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
  routes: Readonly<Record<string, { operation: string; permission: string }>>;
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
  return async (token, method, path, forwarded) => {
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
    const decision = await response.json();
    if (response.status === 401 && decision.code === 'Subject') return null;
    if (response.status === 403 && ['Subject', 'Operation'].includes(decision.code)) throw new ForbiddenException();
    if (response.status !== 200 || decision.schemaVersion !== '1.0' || decision.stage !== 'service' ||
        decision.revision !== revision || decision.api !== operation || decision.operation !== operation ||
        typeof decision.decisionId !== 'string' || !decision.decisionId.trim() ||
        typeof decision.snapshot !== 'string' || !decision.snapshot.trim() ||
        !Array.isArray(decision.plans) || decision.plans.length || 'previews' in decision) {
      throw Error('IAM 决策不可用');
    }
    return { sub: user.sub, permissions: [access, permission] };
  };
}

// This service uses its own registered Fastify routes, independent of the gateway.
export function personalSession(options: Omit<IamOptions, 'application' | 'routes'>, request = fetch): Session {
  const permission = 'Assistant.Personal';
  return iamSession({
    ...options, application: 'Assistant',
    routes: {
      'GET /api/ai/assistants': { operation: 'Personal.List', permission },
      'POST /api/ai/conversations': { operation: 'Personal.Create', permission },
      'GET /api/ai/conversations/:id': { operation: 'Personal.Read', permission },
      'POST /api/ai/conversations/:id/messages': { operation: 'Personal.Ask', permission },
      'GET /api/ai/runs/:id/events': { operation: 'Personal.Events', permission },
    },
  }, request);
}
