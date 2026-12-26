import { createSsoLoginUrl } from '#/utils/sso';

export function adminApi<T>(path: string): Promise<T>;
export function adminApi<T = void>(path: string, method: string, data?: unknown): Promise<T>;
export async function adminApi(
  path: string,
  method = 'GET',
  data?: unknown,
): Promise<unknown> {
  const response = await fetch(`/api/iam/${path}`, {
    body: data === undefined ? undefined : JSON.stringify(data),
    cache: 'no-store',
    headers: { 'Content-Type': 'application/json', 'X-Nexus-CSRF': '1' },
    method,
  });
  if (response.status === 401) {
    window.location.replace(createSsoLoginUrl());
    throw new Error('登录已过期');
  }
  if (response.status === 403) throw new Error('无权执行该操作');
  if (!response.ok) {
    const error = await response.json().catch(() => null);
    throw new Error(typeof error === 'string' ? error : error?.message ?? '操作失败，请重试');
  }
  return response.status === 204 ? undefined : response.json();
}

export async function listAll<T>(path: string): Promise<T[]> {
  const items: T[] = [];
  for (let page = 1; ; page++) {
    const batch = await adminApi<T[]>(`${path}?page=${page}`);
    items.push(...batch);
    if (batch.length < 50) return items;
  }
}

export async function listPages<T>(path: string): Promise<T[]> {
  const items: T[] = [];
  for (let page = 1; ; page++) {
    const batch = await adminApi<{ items: T[]; total: number }>(`${path}?page=${page}&pageSize=50`);
    items.push(...batch.items);
    if (!batch.items.length || items.length >= batch.total) return items;
  }
}
