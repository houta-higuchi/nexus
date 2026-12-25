import { isDeepStrictEqual } from 'node:util';
import type { Grant, ToolDefinition, ToolRef } from './types.js';

export interface Binding {
  id: string;
  label: string;
  grants: Grant[];
}

export interface Manager {
  sub: string;
  permissions: readonly string[];
}

export type ReleaseCommand = ToolRef & {
  revision: number;
  action: 'test' | 'review' | 'publish' | 'rollback' | 'disable';
  binding?: string;
};

export interface Policy {
  revision: number;
  tested: string[];
  history: (ReleaseCommand & { actor: string; at: string })[];
  approved?: { version: string; binding: Binding };
  active?: { version: string; grants: Grant[] };
}

export interface ToolRegistry {
  register(ref: string, definition: ToolDefinition): void;
  heartbeat(ref: string, now: number, healthy: boolean): void;
  others(ref: string, now: number): number;
  read(name: string): Policy | undefined;
  commit(name: string, state: Policy): boolean;
}

export function canManage(actor: Manager) {
  return !!actor.sub && ['AiAdmin.Access', 'AiAdmin.Tools.Read', 'AiAdmin.Tools.Manage']
    .every(permission => actor.permissions.includes(permission));
}

export function isReleaseCommand(body: unknown): body is ReleaseCommand {
  if (!body || typeof body !== 'object' || Array.isArray(body)) return false;
  const data = body as Record<string, unknown>;
  const keys = ['action', 'name', 'version', 'revision'];
  if (data.action === 'review') keys.push('binding');
  return Object.keys(data).length === keys.length &&
    keys.every(key => key === 'revision'
      ? Number.isSafeInteger(data.revision) && Number(data.revision) >= 0
      : typeof data[key] === 'string' && /^[a-zA-Z0-9_.-]{1,128}$/.test(data[key])) &&
    ['test', 'review', 'publish', 'rollback', 'disable'].includes(String(data.action));
}

export function eligible(grant: Grant, definition: ToolDefinition) {
  return grant.tenantId && grant.subjectId && grant.assistantId &&
    grant.maxRisk >= definition.risk && grant.maxRisk <= 2;
}

function previousRelease(state: Policy, version: string) {
  return state.history.some(item => item.version === version && item.action === 'publish');
}

export function releaseView(state: Policy, definition: ToolDefinition, bindings: Binding[]) {
  const { name, version, permission } = definition;
  const candidates = bindings.filter(binding =>
    binding.grants.length && binding.grants.every(grant => eligible(grant, definition)));
  return {
    name, version, permission, revision: state.revision, tested: state.tested.includes(version),
    reviewed: state.approved?.version === version ? state.approved.binding.id : null,
    rollback: state.active?.version !== version && previousRelease(state, version),
    history: state.history.filter(item => item.version === version),
    bindings: candidates.map(({ id, label, grants }) => ({
      id, label, assistants: [...new Set(grants.map(grant => grant.assistantId))],
      maxRisk: Math.max(...grants.map(grant => grant.maxRisk)),
    })),
  };
}

export function transition(state: Policy, command: ReleaseCommand, definition: ToolDefinition,
  bindings: Binding[], actor: string, at: string) {
  const { action, version } = command;
  if (state.revision !== command.revision) return false;
  if (action === 'disable') {
    if (state.active && state.active.version !== version) return false;
    state.active = { version, grants: [] };
    delete state.approved;
  } else if (action === 'test') {
    if (!state.tested.includes(version)) state.tested.push(version);
    if (state.approved?.version === version) delete state.approved;
  } else if (action === 'review') {
    const binding = bindings.find(item => item.id === command.binding);
    if (!state.tested.includes(version) || !binding?.grants.length ||
        !binding.grants.every(grant => eligible(grant, definition))) return false;
    state.approved = { version, binding };
  } else {
    if (action === 'rollback' && (state.active?.version === version || !previousRelease(state, version))) return false;
    if (state.approved?.version !== version ||
        !bindings.some(item => isDeepStrictEqual(item, state.approved?.binding))) return false;
    state.active = { version, grants: state.approved.binding.grants };
    delete state.approved;
  }
  state.revision++;
  state.history.push({ ...command, actor, at, revision: state.revision });
  return true;
}
