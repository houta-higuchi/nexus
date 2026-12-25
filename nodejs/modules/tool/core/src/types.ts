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
export interface Failure {
  status: 'failed';
  code: 'invalid_input' | 'invalid_output' | 'denied' | 'unavailable' | 'duplicate'
    | 'syntax_error' | 'type_error' | 'budget_exceeded' | 'unknown' | 'timeout' | 'cancelled';
}
export type ToolResult =
  | Failure
  | { status: 'success'; summary: string; data: object; coverage?: Coverage }
  | { status: 'partial'; summary: string; data: object; coverage: Coverage };

export interface LocalTool {
  definition: ToolDefinition;
  sample?: { input: object; resources: string[] };
  check(input: unknown, resources: readonly string[]): 'invalid_input' | 'denied' | undefined;
  execute(input: unknown, invocation: Invocation): Promise<ToolResult>;
}
