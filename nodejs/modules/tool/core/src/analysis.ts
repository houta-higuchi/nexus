import { createHash } from 'node:crypto';
import { Ajv } from 'ajv';
import type { Invocation, LocalTool } from './types.js';

type ReadDataset = (handle: string, context: Invocation) =>
  Promise<{ version: string; rows: readonly object[] } | null>;

export interface AnalysisRunner {
  readonly image?: string;
  healthy(): boolean;
  analyze(job: { tenant: string; code: string; rows: readonly object[] }, signal: AbortSignal):
    Promise<{ reason: string; image?: string; data?: unknown }>;
}

const output = {
  type: 'object', additionalProperties: false, required: ['metrics', 'rows'],
  properties: {
    metrics: {
      type: 'object', minProperties: 1, maxProperties: 64,
      propertyNames: { pattern: '^[a-zA-Z][a-zA-Z0-9_]{0,47}$' },
      additionalProperties: { type: 'number', minimum: Number.MIN_SAFE_INTEGER, maximum: Number.MAX_SAFE_INTEGER },
    },
    rows: { type: 'array', items: { type: 'integer', minimum: 1, maximum: 2147483647 }, maxItems: 1024 },
  },
};
const sha256 = /^sha256:[0-9a-f]{64}$/;
const digest = { type: 'string', pattern: sha256.source };
const valid = new Ajv({ ownProperties: true }).compile<{ metrics: Record<string, number>; rows: number[] }>(output);

export function executePython(read: ReadDataset, runner: AnalysisRunner): LocalTool {
  return {
    definition: {
      name: 'execute_python', version: '1', displayName: '隔离表格计算',
      category: '分析', source: 'Sandbox', permission: 'analysis.execute', risk: 2,
      description: '只计算显式选择的表。用 json.load(open(INPUT)) 读行，export({"metrics":{"total":42},"rows":[1]}) 返回数值和源行号。',
      parameters: {
        type: 'object', additionalProperties: false, required: ['handle', 'code'],
        properties: {
          handle: { type: 'string', minLength: 1, maxLength: 128 },
          code: { type: 'string', minLength: 1, maxLength: 4096 },
        },
      },
      output: {
        ...output, required: [...output.required, 'handle', 'version', 'image', 'codeDigest'],
        properties: {
          ...output.properties, handle: { type: 'string' }, version: { type: 'string' }, image: digest, codeDigest: digest,
        },
      },
      timeoutMs: 120_000, cancellable: true, idempotent: false,
    },
    check(input, resources) {
      const { handle } = input as { handle: string };
      return resources.includes(handle) ? undefined : 'denied';
    },
    async execute(input, context) {
      const { handle, code } = input as { handle: string; code: string };
      if (!runner.healthy()) return { status: 'failed', code: 'unavailable' };
      const dataset = await read(handle, context);
      if (!dataset) return { status: 'failed', code: 'denied' };
      if (context.signal.aborted) return { status: 'failed', code: 'cancelled' };
      const { version, rows } = dataset;
      if (!version || typeof version !== 'string' || !Array.isArray(rows)
        || rows.some(row => !row || typeof row !== 'object' || Array.isArray(row))
        || Buffer.byteLength(JSON.stringify(rows)) > 1_000_000) {
        return { status: 'failed', code: 'invalid_input' };
      }
      const { reason, image, data } = await runner.analyze({ tenant: context.tenantId, rows, code }, context.signal);
      if (reason !== 'success') {
        if (reason === 'syntax_error' || reason === 'type_error' ||
            reason === 'unavailable' || reason === 'cancelled' || reason === 'invalid_output') {
          return { status: 'failed', code: reason };
        }
        if (reason === 'time_limit') return { status: 'failed', code: 'timeout' };
        return { status: 'failed', code: reason.endsWith('_limit') ? 'budget_exceeded' : 'unknown' };
      }
      if (!image || !sha256.test(image) || !valid(data)) {
        return { status: 'failed', code: 'invalid_output' };
      }
      const codeDigest = 'sha256:' + createHash('sha256').update(code).digest('hex');
      return {
        status: 'success', summary: '隔离计算已返回，覆盖范围待独立核对',
        data: { ...data, handle, version, image, codeDigest },
      };
    },
  };
}
