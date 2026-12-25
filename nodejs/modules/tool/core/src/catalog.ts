import { isDeepStrictEqual } from 'node:util';
import { Ajv, type ValidateFunction } from 'ajv';
import type { RuntimeTool } from '@nexus/agent-runtime';

export interface ToolRef {
  name: string;
  version: string;
}
export interface ToolDefinition extends ToolRef {
  displayName: string;
  category: string;
  source: string;
  permission: string;
  risk: 0 | 1 | 2;
  description: string;
  parameters: object;
  output: object;
  timeoutMs: number;
  cancellable: boolean;
  idempotent: boolean;
}
interface Subject {
  tenantId: string;
  subjectId: string;
  assistantId: string;
}
export interface Grant extends Subject {
  maxRisk: 0 | 1 | 2;
}
interface Scope {
  permissions: readonly string[];
  resources: readonly string[];
}
export interface RunContext extends Subject {
  runId: string;
  maxCalls: number;
  scope(): Scope | null;
}
export interface Invocation extends Subject {
  runId: string;
  callId: string;
  signal: AbortSignal;
  version: string;
  executionKey: string;
  resources: readonly string[];
}

interface Coverage {
  expected: number;
  succeeded: number;
  failed: number;
  excluded: number;
  missing: string[];
}
interface Failure {
  status: 'failed';
  code: 'invalid_input' | 'invalid_output' | 'denied' | 'unavailable' | 'duplicate'
    | 'budget_exceeded' | 'unknown' | 'timeout' | 'cancelled';
}
export type ToolResult =
  | Failure
  | { status: 'success'; summary: string; data: object; coverage?: Coverage }
  | { status: 'partial'; summary: string; data: object; coverage: Coverage };

export interface LocalTool {
  definition: ToolDefinition;
  check(input: unknown, resources: readonly string[]): 'invalid_input' | 'denied' | undefined;
  execute(input: unknown, invocation: Invocation): Promise<ToolResult>;
}

function key({ name, version }: ToolRef) {
  return JSON.stringify([name, version]);
}

export function createToolCatalog() {
  const ajv = new Ajv({ ownProperties: true });
  const tools = new Map<string, LocalTool & { validate: ValidateFunction }>();
  const policies = new Map<string, Grant[]>();
  return {
    deploy({ definition, check, execute }: LocalTool) {
      const existing = tools.get(key(definition));
      if (existing && !isDeepStrictEqual(existing.definition, definition)) throw new Error('工具版本冲突');
      const snapshot = structuredClone(definition);
      const validate = existing?.validate ?? ajv.compile(snapshot.parameters);
      tools.set(key(definition), { definition: snapshot, validate, check, execute });
    },
    list: () => structuredClone([...tools.values()].map(tool => tool.definition)),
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
        const allowed = policies.get(key(definition))?.some(grant =>
          grant.tenantId === tenantId && grant.subjectId === subjectId && grant.assistantId === assistantId &&
          grant.maxRisk >= definition.risk && grant.maxRisk <= 2);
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
        if (!tool) return { status: 'failed', code: 'unavailable' };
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
        discover(): RuntimeTool[] {
          if (!hasBudget()) return [];
          return [...tools.values()].filter(authorized)
            .map(({ definition }) => ({
              name: definition.name, description: definition.description,
              parameters: structuredClone(definition.parameters),
              execute: async (input, id, signal) => JSON.stringify(await invoke(definition, input, id, signal)),
            }));
        },
      };
    },
  };
}
