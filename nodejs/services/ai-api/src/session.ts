import { ForbiddenException } from '@nestjs/common';
import type { Principal } from '@nexus/assistant-core';

export type Session = (token: string) => Promise<Principal | null>;

export function assistantSession(issuer: string, request = fetch): Session {
  const origin = new URL(issuer);
  if (origin.protocol !== 'https:' || origin.href !== origin.origin + '/') {
    throw new Error('需要受信 HTTPS Issuer 根地址');
  }
  const url = new URL('/auth/session?application=Assistant', origin);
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
