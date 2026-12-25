export type Mode = 'auto' | 'fast' | 'deep' | 'sample-pro';
export interface Draft {
  name: string;
  prompt: string;
  audience: 'all' | 'repair';
  models: (Exclude<Mode, 'sample-pro'> | { model: 'sample-pro' })[];
}
export type Action = 'save' | 'test' | 'publish' | 'rollback' | 'disable';
export interface AssistantRelease {
  assistantId: string;
  revision: number;
  active: number | null;
  draft?: Draft;
  preview?: string;
  versions: (Draft & { version: number })[];
  history: { revision: number; actor: string; action: Action; active: number | null; at: string }[];
}

const url = '/api/ai-admin/assistants';
export async function getAssistants(): Promise<AssistantRelease[] | 401 | 403> {
  const response = await fetch(url, { cache: 'no-store' });
  if (response.status === 401 || response.status === 403) return response.status;
  if (!response.ok) throw Error('暂时无法读取助手');
  return response.json();
}

export async function changeAssistant(command: {
  assistantId: string; revision: number; action: Action; draft?: Draft; version?: number;
}) {
  const response = await fetch(url, {
    method: 'POST', headers: { 'X-Nexus-CSRF': '1', 'Content-Type': 'application/json' },
    body: JSON.stringify(command),
  });
  return response.status;
}
