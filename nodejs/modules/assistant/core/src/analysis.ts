import { createHash, randomUUID } from 'node:crypto';
import { ChatError } from './error.js';

interface Query { device: string; start: string; endExclusive: string }
interface Input {
  conditions: Query & { offset: string; dateFormat: string; unit: string };
  manifest: {
    id: string; expiresAt: number; cutoff: number; coverage: object;
    inputs: { fileId: string; versionId: string; status: string }[];
  };
  days: { date: string; hundredths: number | null; source?: object }[];
}
interface Access {
  baseId: string;
  sub: string;
  renew(): Promise<{ sub: string; permissions: readonly string[] } | null>;
  allows(id: string, files: Input['manifest']['inputs'], signal: AbortSignal): Promise<boolean>;
  now(): number;
  signal: AbortSignal;
}

export interface Calculation {
  handle: string;
  code: string;
  version: string;
  rows: { id: number; hundredths: number }[];
  authorized(): Promise<boolean>;
}
export interface CalculationOutput {
  image: string;
  codeDigest: string;
  metrics: { total: number; mean: number };
  rows: number[];
}

const code = `rows = json.load(open(INPUT))
total = sum(r["hundredths"] for r in rows)
n = len(rows)
mean = (2 * abs(total) + n) // (2 * n)
export({"metrics": {"total": total, "mean": -mean if total < 0 else mean},
        "rows": [r["id"] for r in rows]})`;

function digest(value: object) {
  return 'sha256:' + createHash('sha256').update(JSON.stringify(value)).digest('hex');
}

function question(body: unknown) {
  if (!body || typeof body !== 'object' || Object.keys(body).length !== 3 ||
      !('question' in body) || typeof body.question !== 'string' ||
      !('start' in body) || typeof body.start !== 'string' ||
      !('endExclusive' in body) || typeof body.endExclusive !== 'string') throw new ChatError(400);
  const device = /^(E\d{3})\s*的平均温度[？?]?$/.exec(body.question)?.[1];
  if (!device) throw new ChatError(400);
  return { device, start: body.start, endExclusive: body.endExclusive };
}

async function permitted(access: Access, permission: string, input?: Input) {
  const user = await access.renew();
  if (user?.sub !== access.sub || !user.permissions.includes('Assistant.Access') ||
      !user.permissions.includes(permission)) return;
  if (input) {
    const { id, inputs, cutoff, expiresAt } = input.manifest;
    if (await access.allows(id, inputs, access.signal) !== true) return;
    const now = access.now();
    if (!Number.isSafeInteger(now) || now < cutoff || now >= expiresAt) throw new ChatError(410);
  }
  access.signal.throwIfAborted();
  return user;
}

export function createTemperatureAnalyses() {
  const saved = new Map<string, {
    sub: string; baseId: string; input: Input;
    observedMean: number; image: string; codeDigest: string; resultDigest: string;
  }>();
  return {
    async submit(
      access: Access, body: unknown,
      prepare: (query: Query, renew: () => Promise<boolean>) => Promise<Input | null | undefined>,
      execute: (calculation: Calculation) => Promise<CalculationOutput>,
    ) {
      const query = question(body);
      const input = await prepare(query, async () => !!await permitted(access, 'analysis.execute'));
      if (input === undefined) throw new ChatError(403);
      if (!input) throw new ChatError(409);
      const rows = input.days.flatMap(({ hundredths }, i) => hundredths === null ? [] : [{ id: i + 1, hundredths }]);
      if (!rows.length) throw new ChatError(409);
      const id = randomUUID();
      const version = digest(input);
      const authorized = async () => !!await permitted(access, 'analysis.execute', input);
      // 预期覆盖和数值在交给隔离环境前独立计算，行号是日期在请求区间中的序号。
      const expected = rows.map(row => row.id);
      const total = rows.reduce((sum, row) => sum + row.hundredths, 0);
      const mean = Math.sign(total) * Math.round(Math.abs(total) / rows.length);
      const result = await execute({ handle: id, rows, code, version, authorized });
      if (!await authorized()) throw new ChatError(403);
      if (result.rows.length !== expected.length || !expected.every((id, i) => result.rows[i] === id) ||
          Object.keys(result.metrics).length !== 2 || result.metrics.total !== total ||
          result.metrics.mean !== mean) throw new ChatError(409);
      const observedMean = mean / 100;
      const { image, codeDigest } = result;
      const resultDigest = digest({ version, codeDigest, image, observedMean });
      if (saved.size >= 100) saved.delete(saved.keys().next().value!);
      saved.set(id, { sub: access.sub, baseId: access.baseId, input, observedMean, codeDigest, image, resultDigest });
      return { id };
    },
    async read(access: Access, id: string, chart = false) {
      const item = saved.get(id);
      if (!item || item.sub !== access.sub || item.baseId !== access.baseId) throw new ChatError(404);
      const { input, observedMean, image, codeDigest, resultDigest } = item;
      const user = await permitted(access, 'analysis.read', input);
      if (!user) throw new ChatError(403);
      const { conditions, days, manifest: { cutoff, coverage: files, inputs } } = input;
      if (chart) {
        if (!user.permissions.includes('analysis.chart') || !user.permissions.includes('analysis.inputs')) {
          throw new ChatError(403);
        }
        return { resultDigest, option: {
          xAxis: { type: 'category', data: days.map(d => d.date) },
          yAxis: { type: 'value', name: '℃' },
          series: [{ type: 'line', connectNulls: false,
            data: days.map(d => d.hundredths === null ? null : d.hundredths / 100) }],
        } };
      }
      const missing = days.filter(day => day.hundredths === null).map(day => day.date);
      const expected = days.length;
      const observed = expected - missing.length;
      return {
        status: missing.length ? 'partial' : 'complete', conditions, cutoff, files,
        coverage: { expected, observed, missing, ratio: observed / expected },
        method: '每日一条，已观测温度按百分之一摄氏度求和，除以有效天数，四舍五入到两位小数',
        observedMean, ...(!missing.length && { overallMean: observedMean }),
        codeDigest, image, resultDigest,
        ...(user.permissions.includes('analysis.code') && { code }),
        ...(user.permissions.includes('analysis.inputs') && structuredClone({ days, inputs })),
      };
    },
  };
}
