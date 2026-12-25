import { Ajv } from 'ajv';
import type { Invocation, LocalTool } from './types.js';

interface Query {
  code: string;
  from: string;
  to: string;
}
const timestamp = { type: 'string', pattern: '^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}Z$' };
const parameters = {
  type: 'object', additionalProperties: false, required: ['code', 'from', 'to'],
  properties: { code: { type: 'string', pattern: '^E[0-9]{3}$' }, from: timestamp, to: timestamp },
};

function object(properties: Record<string, object>) {
  return { type: 'object', additionalProperties: false, required: Object.keys(properties), properties };
}
const rule = Object.freeze({ id: 'synthetic-temperature-v1', operator: '>', limitCelsius: 75 });
export const syntheticTemperature = Object.freeze({
  rule,
  exceeds: (celsius: number) => celsius > rule.limitCelsius,
});
const output = object({
  rule: { const: rule },
  records: {
    type: 'array', maxItems: 100,
    items: object({ at: timestamp, celsius: { type: 'number' }, exceeded: { type: 'boolean' } }),
  },
  missing: { type: 'array', maxItems: 100, items: timestamp },
});
const validResponse = new Ajv({ ownProperties: true }).compile(output);

function validTime(value: string) {
  const ms = Date.parse(value);
  return Number.isFinite(ms) && new Date(ms).toISOString() === value.replace('Z', '.000Z');
}

const samples = [
  { code: 'E001', at: '2026-01-01T00:00:00Z', celsius: 75 },
  { code: 'E001', at: '2026-01-02T00:00:00Z', celsius: 76 },
  { code: 'E001', at: '2026-01-03T00:00:00Z', celsius: 70 },
  { code: 'E001', at: '2026-01-04T00:00:00Z', celsius: null },
  { code: 'E001', at: '2026-01-05T00:00:00Z', celsius: null },
];

export async function syntheticDevices(query: Query, invocation: Invocation) {
  if (!invocation.resources.includes(query.code)) throw new Error('无设备权限');
  const records = [];
  const missing = [];
  for (const { code, at, celsius } of samples) {
    if (code !== query.code || at < query.from || at >= query.to) continue;
    if (celsius === null) missing.push(at);
    else records.push({ at, celsius, exceeded: syntheticTemperature.exceeds(celsius) });
  }
  return { records, missing, rule: { ...rule } };
}

function describe(query: Query, response: Awaited<ReturnType<typeof syntheticDevices>>) {
  const { records, missing, rule } = response;
  const period = query.from + ' 至 ' + query.to + '（不含终点）';
  const readings = records.slice(0, 5).map(r =>
    r.at + ' ' + r.celsius + '℃（' + (r.exceeded ? '超限' : '未超限') + '）');
  const failed = missing.length;
  const lines = [
    '合成设备 ' + query.code + ' 实测，' + period,
    readings.join('、') || '没有可用测量。',
    '设备固定规则 ' + rule.id + '，大于 ' + rule.limitCelsius + '℃ 判为超限。',
    '预期 ' + (records.length + failed) + ' 条，成功 ' + records.length + ' 条，排除 0 条，失败 ' + failed + ' 条。',
  ];
  if (records.length > readings.length) lines.push('仅列前 5 条。');
  if (failed) lines.push('缺失 ' + failed + ' 条，' + missing.slice(0, 5).join('、') + (failed > 5 ? ' 等。' : '。'),
    '判断仅限已测数据，无法判断整个时段。可补齐记录后再查。');
  return lines.join('\n');
}

export function deviceQuery(query = syntheticDevices): LocalTool {
  return {
    sample: {
      input: { code: 'E001', from: '2026-01-01T00:00:00Z', to: '2026-01-02T00:00:00Z' },
      resources: ['E001'],
    },
    definition: {
      name: 'device_query', version: '1', permission: 'device.read', risk: 1,
      displayName: '合成设备温度查询', category: 'device', source: 'synthetic',
      timeoutMs: 5000, cancellable: true, idempotent: true,
      description: '查询合成设备温度和固定超限规则，UTC 起始含、结束不含',
      parameters: structuredClone(parameters), output: structuredClone(output),
    },
    check(input, resources) {
      const { from, to, code } = input as Query;
      if (!validTime(from) || !validTime(to) || from >= to) return 'invalid_input';
      if (!resources.includes(code)) return 'denied';
    },
    async execute(input, invocation) {
      const { code, from, to } = input as Query;
      const response = await query({ code, from, to }, invocation);
      if (!validResponse(response)) return { status: 'failed', code: 'invalid_output' };
      const { records, missing, rule } = response;
      const times = [...records.map(item => item.at), ...missing];
      if (new Set(times).size !== times.length || times.some(at => !validTime(at) || at < from || at >= to)) {
        return { status: 'failed', code: 'invalid_output' };
      }
      const succeeded = records.length;
      const failed = missing.length;
      return {
        status: failed ? 'partial' : 'success',
        summary: describe({ code, from, to }, response),
        coverage: { expected: succeeded + failed, succeeded, failed, excluded: 0, missing },
        data: { code, from, to, records, rule },
      };
    },
  };
}
