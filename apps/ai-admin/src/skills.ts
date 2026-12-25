type Files = Record<string, string>;
export interface Draft {
  files: Files;
  required: string[];
  optional: string[];
  trigger?: string;
  group?: string;
  assistantIds: string[];
}
export type Action = 'save' | 'test' | 'publish' | 'disable' | 'rollback';
interface Target { assistantId: string; tools: { name: string; version: string }[] }
export interface Entry {
  name: string;
  active?: number;
  revision: number;
  draft?: Draft;
  tested?: Target[];
  versions: (Draft & { version: number; bindings: Target[] })[];
  history: { actor: string; action: Action; version?: number; revision: number; at: string }[];
}
export interface Directory {
  builtins: { name: string; files: Files }[];
  targets: Target[];
  entries: Entry[];
}

const path = '/api/ai-admin/skills';
export async function directory(): Promise<Directory | 401 | 403> {
  const result = await fetch(path, { cache: 'no-store' });
  if (result.status === 401 || result.status === 403) return result.status;
  if (!result.ok) throw Error();
  return result.json();
}

export async function changeSkill(name: string, revision: number, action: Action, draft?: Draft, version?: number) {
  const result = await fetch(path, {
    method: 'POST', headers: { 'Content-Type': 'application/json', 'X-Nexus-CSRF': '1' },
    body: JSON.stringify({ name, action, revision, draft, version }),
  });
  return result.status;
}
