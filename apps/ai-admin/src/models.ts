export type Action = 'save' | 'test' | 'publish' | 'rollback' | 'disable' | 'enable';
interface Capacity { id: string; concurrency: number; tokens: number }
export interface Config {
  pools: Capacity[];
  deployments: (Capacity & { inputMicros: number; outputMicros: number; pool: string })[];
  routes: { selection: string | { model: string }; purpose: string; deployments: string[]; priority: string }[];
}

export interface Directory {
  revision: number;
  active: number;
  tested: boolean;
  disabled: string[];
  config: Config;
  draft?: Config;
  versions: Config[];
  targets: { id: string; model: string; provider: string; zone: string; levels: string[]; capabilities: string[] }[];
  history: { actor: string; at: string; action: Action; revision: number; active: number; deployment?: string }[];
  usage: {
    id: string; runId: string; turn: number; attempt: number; purpose: string; deployment: string;
    provider: string; model: string; revision: string; outcome: string; queueMs: number; durationMs?: number;
    price?: { revision: string }; costSource: string; costMicros?: number;
    usage?: { inputTokens: number; outputTokens: number };
  }[];
}

const path = '/api/ai-admin/models';
export async function getModels() {
  const response = await fetch(path, { cache: 'no-store' });
  if (response.status === 401 || response.status === 403) return response.status;
  if (!response.ok) throw Error();
  return response.json() as Promise<Directory>;
}

export async function changeModels(command: {
  action: Action; revision: number; config?: Config; version?: number; deployment?: string;
}) {
  return (await fetch(path, {
    method: 'POST', headers: { 'X-Nexus-CSRF': '1', 'Content-Type': 'application/json' },
    body: JSON.stringify(command),
  })).status;
}
