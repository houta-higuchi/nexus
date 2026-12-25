import { createHash, randomUUID } from 'node:crypto';
import { analysisRegistry } from './analysis-registry.js';
import { ChatError } from './error.js';

interface Query { device: string; start: string; endExclusive: string }
interface Input {
  parseIds: string[];
  conditions: Query & { offset: string; dateFormat: string; unit: string };
  manifest: {
    id: string; expiresAt: number; cutoff: number; coverage: object;
    inputs: { fileId: string; versionId: string; status: string }[];
  };
  days: { date: string; hundredths: number | null; source?: object }[];
}
interface Access {
  image?: string | undefined;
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

const original = `rows = json.load(open(INPUT))
total = sum(r["hundredths"] for r in rows)
n = len(rows)
mean = (2 * abs(total) + n) // (2 * n)
export({"metrics": {"total": total, "mean": -mean if total < 0 else mean},
        "rows": [r["id"] for r in rows]})`;

// 仅替换预审的等价实现。每个版本均保留整数计算和原始日期序号。
const revisions = [
  original,
  original.replace('sum(r["hundredths"] for r in rows)', 'sum([r["hundredths"] for r in rows])'),
  original.replace('sum(r["hundredths"] for r in rows)', 'sum(int(r["hundredths"]) for r in rows)'),
  `rows = json.load(open(INPUT))
total = 0
ids = []
for row in rows:
    total += int(row["hundredths"])
    ids.append(int(row["id"]))
whole, remainder = divmod(abs(total), len(ids))
mean = whole + int(2 * remainder >= len(ids))
export({"metrics": {"total": total, "mean": -mean if total < 0 else mean}, "rows": ids})`,
];
type Repairable = 'syntax_error' | 'type_error';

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

function selections(body: unknown) {
  if (!body || typeof body !== 'object' || !('comparison' in body)) return [question(body)];
  const { comparison, ...primary } = body;
  return [question(primary), question(comparison)];
}

function chartFor(days: Input['days']) {
  return {
    xAxis: { type: 'category', data: days.map(d => d.date) },
    yAxis: { type: 'value', name: '℃' },
    series: [{ type: 'line', connectNulls: false,
      data: days.map(d => d.hundredths === null ? null : d.hundredths / 100) }],
  };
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

export interface AnalysisOptions {
  registryPath?: string;
  maxRepairs?: number;
  maxCalls?: number;
}

export class AnalysisLimitError extends ChatError {
  constructor(readonly progress: {
    reason: 'repair_limit' | 'budget_exceeded'; calls: number; repairs: number; completed: string[];
  }) { super(409); }
}

interface Registered {
  sub: string; baseId: string; input: Input;
  observedMean: number; code: string; image: string; codeDigest: string; resultDigest: string;
  option: ReturnType<typeof chartFor>;
}
type Execute = (calculation: Calculation) => Promise<CalculationOutput | Repairable>;
interface Progress { calls: number; repairs: number; completed: string[] }

export function createTemperatureAnalyses({ registryPath, maxRepairs = 3, maxCalls = 4 }: AnalysisOptions = {}) {
  if (!Number.isSafeInteger(maxRepairs) || maxRepairs < 0 || maxRepairs >= revisions.length ||
      !Number.isSafeInteger(maxCalls) || maxCalls < 0) throw new RangeError('无效的计算预算');
  const saved = analysisRegistry<Registered>(registryPath);

  async function calculate(access: Access, input: Input, execute: Execute, progress: Progress) {
    const rows = input.days.flatMap(({ hundredths }, i) => hundredths === null ? [] : [{ id: i + 1, hundredths }]);
    if (!rows.length) throw new ChatError(409);
    const id = randomUUID();
    const version = digest(input);
    const keyFor = async () => {
      const user = await permitted(access, 'analysis.execute', input);
      if (!user) throw new ChatError(403);
      return digest([access.sub, access.baseId, [...user.permissions].sort(), version, access.image, revisions]);
    };
    const key = await keyFor();
    const authorized = async () => await keyFor() === key;
    if (access.image) {
      const prior = saved.find(key);
      if (prior && prior.item.image === access.image) return prior.id;
    }
    // 预期覆盖和数值在交给隔离环境前独立计算，行号是日期在请求区间中的序号。
    const expected = rows.map(row => row.id);
    const total = rows.reduce((sum, row) => sum + row.hundredths, 0);
    const mean = Math.sign(total) * Math.round(Math.abs(total) / rows.length);
    const remaining = [...revisions];
    let code = remaining.shift()!;
    let result: CalculationOutput | Repairable;
    for (;;) {
      if (!await authorized()) throw new ChatError(403);
      if (progress.calls >= maxCalls) throw new AnalysisLimitError({ ...progress, reason: 'budget_exceeded' });
      progress.calls++;
      if (code !== original) progress.repairs++;
      result = await execute({ handle: id, rows, code, version, authorized });
      if (typeof result !== 'string') break;
      if (result !== 'syntax_error' && result !== 'type_error') throw new ChatError(503);
      if (!await authorized()) throw new ChatError(403);
      if (progress.repairs >= maxRepairs) throw new AnalysisLimitError({ ...progress, reason: 'repair_limit' });
      const preferred = revisions[result === 'syntax_error' ? 1 : 2]!;
      const index = remaining.indexOf(preferred);
      code = remaining.splice(index < 0 ? 0 : index, 1)[0]!;
    }
    if (!await authorized()) throw new ChatError(403);
    if (result.rows.length !== expected.length || !expected.every((id, i) => result.rows[i] === id) ||
        Object.keys(result.metrics).length !== 2 || result.metrics.total !== total ||
        result.metrics.mean !== mean) throw new ChatError(409);
    const observedMean = mean / 100;
    const { image, codeDigest } = result;
    if (access.image && access.image !== image ||
        codeDigest !== 'sha256:' + createHash('sha256').update(code).digest('hex')) throw new ChatError(503);
    const resultDigest = digest({ version, codeDigest, image, observedMean });
    saved.save(id, key, {
      sub: access.sub, baseId: access.baseId, input, code, observedMean, codeDigest,
      image, resultDigest, option: chartFor(input.days),
    });
    return id;
  }

  return {
    maxCalls, close: saved.close,
    async submit(
      access: Access, body: unknown,
      prepare: (query: Query, renew: () => Promise<boolean>) => Promise<Input | null | undefined>,
      execute: Execute,
    ) {
      const progress: Progress = { calls: 0, repairs: 0, completed: [] };
      const inputs: Input[] = [];
      for (const query of selections(body)) {
        const input = await prepare(query, async () => !!await permitted(access, 'analysis.execute'));
        if (input === undefined) throw new ChatError(403);
        if (!input) throw new ChatError(409);
        inputs.push(input);
      }
      for (const input of inputs) progress.completed.push(await calculate(access, input, execute, progress));
      const [id, comparisonId] = progress.completed;
      return { id: id!, ...(comparisonId && { comparisonId }) };
    },
    async read(access: Access, id: string, chart = false) {
      const item = saved.get(id);
      if (!item || item.sub !== access.sub || item.baseId !== access.baseId) throw new ChatError(404);
      const { input, code, observedMean, image, codeDigest, resultDigest } = item;
      const user = await permitted(access, 'analysis.read', input);
      if (!user) throw new ChatError(403);
      const { conditions, days, manifest: { cutoff, coverage: files, inputs } } = input;
      if (chart) {
        if (!user.permissions.includes('analysis.chart') || !user.permissions.includes('analysis.inputs')) {
          throw new ChatError(403);
        }
        return { resultDigest, option: structuredClone(item.option) };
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
