export interface ToolEntry {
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
  return await response.json() as ToolEntry[];
}

export async function signOut() {
  const response = await fetch('/bff/logout', {
    method: 'POST', headers: { 'X-Nexus-CSRF': '1', 'Content-Type': 'application/json' }, body: '{}',
  });
  if (!response.ok) throw Error('退出失败');
}
