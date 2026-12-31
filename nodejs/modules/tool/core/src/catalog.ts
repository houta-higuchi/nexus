import { isDeepStrictEqual } from 'node:util';
import { randomUUID } from 'node:crypto';
import { canManage, eligible, releaseView, transition, type Binding, type Manager, type ToolRegistry, type Policy, type ReleaseCommand } from './release.js';
import { Ajv, type ValidateFunction } from 'ajv';
import type { RuntimeTool } from '@nexus/agent-runtime';

import type { Grant, ToolDefinition, ToolRef, LocalTool, RunContext, ToolResult, Failure } from './types.js';

function key({ name, version }: ToolRef) {
  return JSON.stringify([name, version]);
}

function isHealthy(check: () => boolean) {
  try {
    return check() === true;
  } catch {
    return false;
  }
}

export function createToolCatalog(now = Date.now, options: { bindings?: Binding[]; registry?: ToolRegistry } = {}) {
  const { registry } = options;
  const bindings = structuredClone(options.bindings ?? []);
  const states = new Map<string, Policy>();
  function policy({ name }: ToolRef): Policy {
    const state = registry ? registry.read(name) : states.get(name);
    return structuredClone(state ?? { revision: 0, tested: [], history: [] });
  }
  function grantsFor(ref: ToolRef) {
    let active;
    try {
      active = policy(ref).active;
    } catch {
      // 无法读取当前开关时禁止回落到部署授权。
      return [];
    }
    if (active?.grants.length === 0) return [];
    if (active) return active.version === ref.version ? active.grants : undefined;
    return policies.get(key(ref));
  }
  const ajv = new Ajv({ ownProperties: true });
  const tools = new Map<string, LocalTool & { validate: ValidateFunction; registeredAt: string; healthy(): boolean }>();
  const policies = new Map<string, Grant[]>();
  return {
    deploy({ definition, check, execute, sample }: LocalTool, healthy = () => true) {
      const existing = tools.get(key(definition));
      if (existing && !isDeepStrictEqual(existing.definition, definition)) throw new Error('工具版本冲突');
      const snapshot = structuredClone(definition);
      const validate = existing?.validate ?? ajv.compile(snapshot.parameters);
      const registeredAt = new Date(now()).toISOString();
      registry?.register(key(snapshot), snapshot);
      registry?.heartbeat(key(snapshot), now(), isHealthy(healthy));
      tools.set(key(definition), { definition: snapshot, validate, check, execute, sample, registeredAt, healthy });
    },
    heartbeat() {
      for (const [ref, tool] of tools) registry?.heartbeat(ref, now(), isHealthy(tool.healthy));
    },
    list: () => structuredClone([...tools.values()].map(tool => tool.definition)),
    directory(reader: { sub: string; permissions: readonly string[] }) {
      if (!reader.sub || !reader.permissions.includes('AiAdmin.Tools.Read')) return null;
      return [...tools.values()].map(({ definition, registeredAt, healthy }) => {
        const { name, version, source, displayName, risk } = definition;
        const grants = grantsFor(definition);
        const assistants = new Set(grants?.filter(grant => eligible(grant, definition)).map(grant => grant.assistantId));
        const enabled = assistants.size > 0;
        const healthyInstances = Number(isHealthy(healthy)) + (registry?.others(key(definition), now()) ?? 0);
        return {
          name, version, source, displayName, risk, registeredAt, healthyInstances,
          enabled, assistants: [...assistants],
          availability: enabled
            ? healthyInstances ? 'available' : 'offline'
            : grants ? 'disabled' : 'pending',
        };
      });
    },
    releases(actor: Manager) {
      if (!canManage(actor)) return null;
      return [...tools.values()].map(({ definition }) => releaseView(policy(definition), definition, bindings));
    },
    async release(actor: Manager, command: ReleaseCommand): Promise<'forbidden' | 'conflict' | 'ok'> {
      if (!canManage(actor)) return 'forbidden';
      const tool = tools.get(key(command));
      if (!tool || (command.action !== 'disable' && !isHealthy(tool.healthy)) || command.revision !== policy(command).revision) return 'conflict';
      if (command.action === 'test') {
        if (!tool.sample) return 'conflict';
        // 通过相同执行入口在独立的合成授权范围测试，不临时开放目录。
        const probe = createToolCatalog();
        const grant = { tenantId: 'test', assistantId: 'test', subjectId: 'test', maxRisk: tool.definition.risk };
        probe.deploy(tool, tool.healthy);
        probe.configure(command, [grant]);
        const run = probe.beginRun({
          ...grant, runId: randomUUID(), maxCalls: 1,
          scope: () => ({ permissions: [tool.definition.permission], resources: tool.sample!.resources }),
        });
        const result = await run.invoke(command, structuredClone(tool.sample.input), 'test');
        if (result.status !== 'success' || tools.get(key(command)) !== tool || !isHealthy(tool.healthy)) return 'conflict';
      }
      const state = policy(command);
      if (!transition(state, command, tool.definition, bindings, actor.sub, new Date(now()).toISOString())) return 'conflict';
      if (registry) return registry.commit(command.name, state) ? 'ok' : 'conflict';
      states.set(command.name, state);
      return 'ok';
    },
    configure(ref: ToolRef, grants: Grant[]) {
      if (!tools.has(key(ref))) throw new Error('工具未登记');
      if (grants.length) {
        for (const { definition } of tools.values()) {
          if (definition.name === ref.name) policies.delete(key(definition));
        }
      }
      policies.set(key(ref), structuredClone(grants));
    },
    beginRun({ tenantId, subjectId, assistantId, runId, scope, maxCalls }: RunContext) {
      const subject = { tenantId, subjectId, assistantId };
      const attempted = new Set<string>();
      const hasBudget = () => Number.isSafeInteger(maxCalls) && attempted.size < maxCalls;
      function authorized({ definition }: LocalTool) {
        const allowed = grantsFor(definition)?.some(grant =>
          grant.tenantId === tenantId && grant.subjectId === subjectId && grant.assistantId === assistantId &&
          eligible(grant, definition));
        if (!allowed || !tenantId || !subjectId || !assistantId) return null;
        try {
          const current = scope();
          return current?.permissions.includes(definition.permission) && current.resources.length
            ? [...current.resources] : null;
        } catch {
          return null;
        }
      }
      async function invoke(ref: ToolRef, input: unknown, callId: string, signal?: AbortSignal): Promise<ToolResult> {
        const tool = tools.get(key(ref));
        if (!tool || !isHealthy(tool.healthy)) return { status: 'failed', code: 'unavailable' };
        const resources = authorized(tool);
        if (!resources) return { status: 'failed', code: 'denied' };
        if (!tool.validate(input)) return { status: 'failed', code: 'invalid_input' };
        const code = tool.check(input, resources);
        if (code) return { status: 'failed', code };
        if (attempted.has(callId)) return { status: 'failed', code: 'duplicate' };
        if (!hasBudget()) return { status: 'failed', code: 'budget_exceeded' };
        if (signal?.aborted) return { status: 'failed', code: 'cancelled' };
        attempted.add(callId);
        const controller = new AbortController();
        const stopped = new Promise<Failure>(resolve => {
          controller.signal.addEventListener('abort', () => {
            resolve({ status: 'failed', code: signal?.aborted ? 'cancelled' : 'timeout' });
          }, { once: true });
        });
        const cancel = () => controller.abort();
        const timeout = setTimeout(cancel, tool.definition.timeoutMs);
        signal?.addEventListener('abort', cancel, { once: true });
        try {
          const pending = tool.execute(input, {
            ...subject, runId, callId, resources, version: ref.version, signal: controller.signal,
            executionKey: JSON.stringify([tenantId, runId, callId]),
          });
          return await Promise.race([pending, stopped]);
        } catch {
          return { status: 'failed', code: 'unknown' };
        } finally {
          clearTimeout(timeout);
          signal?.removeEventListener('abort', cancel);
        }
      }
      return {
        invoke,
        permitsResult(ref: ToolRef, input: unknown, active: boolean) {
          const tool = tools.get(key(ref));
          if (!tool || !tool.validate(input)) return false;
          const current = scope();
          const resources = active ? authorized(tool) :
            current?.permissions.includes(tool.definition.permission) ? current.resources : null;
          return !!resources?.length && !tool.check(input, resources);
        },
        discover(): (RuntimeTool & ToolRef)[] {
          if (!hasBudget()) return [];
          return [...tools.values()].filter(tool => isHealthy(tool.healthy) && authorized(tool))
            .map(({ definition }) => ({
              name: definition.name, version: definition.version, description: definition.description,
              parameters: structuredClone(definition.parameters),
              execute: async (input, id, signal) => JSON.stringify(await invoke(definition, input, id, signal)),
            }));
        },
      };
    },
  };
}
