export type ReleaseAction = 'test' | 'review' | 'publish' | 'rollback' | 'disable';

export interface Release {
  name: string;
  version: string;
  permission: string;
  revision: number;
  tested: boolean;
  reviewed: string | null;
  rollback: boolean;
  history: { actor: string; revision: number; action: ReleaseAction; at: string; binding?: string }[];
  bindings: { id: string; label: string; assistants: string[]; maxRisk: number }[];
}

export interface ToolEntry {
  release?: Release;
  name: string;
  displayName: string;
  version: string;
  source: string;
  risk: 0 | 1 | 2;
  registeredAt: string;
  healthyInstances: number;
  assistants: string[];
  enabled: boolean;
  availability: 'pending' | 'disabled' | 'offline' | 'available';
}

export async function getToolDirectory() {
  const response = await fetch('/api/ai-admin/tools', { cache: 'no-store' });
  if (response.status === 401 || response.status === 403) return response.status;
  if (!response.ok) throw Error('目录读取失败');
  const tools = await response.json() as ToolEntry[];
  const policy = await fetch('/api/ai-admin/tools/releases', { cache: 'no-store' });
  if (policy.status === 403) return { tools, manage: false };
  if (policy.status === 401) return policy.status;
  if (!policy.ok) throw Error('发布状态读取失败');
  const releases = await policy.json() as Release[];
  for (const tool of tools) {
    tool.release = releases.find(item => item.name === tool.name && item.version === tool.version);
  }
  return { tools, manage: true };
}

export async function changeToolRelease({ name, version, revision }: Release, action: ReleaseAction, binding?: string) {
  const response = await fetch('/api/ai-admin/tools/releases', {
    method: 'POST', headers: { 'X-Nexus-CSRF': '1', 'Content-Type': 'application/json' },
    body: JSON.stringify({ name, version, revision, action, binding }),
  });
  return response.status;
}

export async function signOut() {
  const response = await fetch('/bff/logout', {
    method: 'POST', headers: { 'X-Nexus-CSRF': '1', 'Content-Type': 'application/json' }, body: '{}',
  });
  if (!response.ok) throw Error('退出失败');
}

interface ImportSelection {
  operationId: string;
  version: string;
  count: number;
  credential: string;
  fields: string[];
  schema: string;
}

export interface Operation {
  operationId: string;
  available: boolean;
  changedVersions: string[];
  resource: string;
  limit: string;
  minimum: number;
  maximum: number;
  credentials: string[];
  fields: string[];
  schema: string;
}

const httpServices = '/api/ai-admin/tools/http';

async function importRequest<T>(path: string, body?: ImportSelection): Promise<T> {
  const response = await fetch(path, body ? {
    method: 'POST', headers: { 'X-Nexus-CSRF': '1', 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  } : { cache: 'no-store' });
  if (response.status === 401) location.replace('/bff/login');
  if (!response.ok) throw Error('请重新读取接口，核对版本、字段和权限。');
  return response.json();
}

export function listServices() {
  return importRequest<string[]>(httpServices);
}

export function previewService(service: string) {
  return importRequest<Operation[]>(httpServices + '/' + encodeURIComponent(service));
}

export function registerOperation(service: string, selection: ImportSelection) {
  return importRequest(httpServices + '/' + encodeURIComponent(service), selection);
}
