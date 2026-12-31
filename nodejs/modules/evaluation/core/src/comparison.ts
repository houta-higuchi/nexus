import { checkRegression, type RegressionObservation, type RegressionSample } from './regression.js';

type Check = ReturnType<typeof checkRegression>;
type SampleRef = Pick<RegressionSample, 'feedbackId' | 'revision'>;

export function validComparison(body: unknown): body is { samples: SampleRef[]; repetitions: number } {
  if (!body || typeof body !== 'object' || Object.keys(body).some(k => !['samples', 'repetitions'].includes(k))) return false;
  const { samples, repetitions } = body as Record<string, unknown>;
  return Array.isArray(samples) && samples.length > 0 && samples.length <= 8 &&
    samples.every(s => s && typeof s === 'object' && Object.keys(s).length === 2 &&
      typeof s.feedbackId === 'string' && s.feedbackId.length > 0 && s.feedbackId.length <= 128 &&
      Number.isSafeInteger(s.revision) && s.revision > 0) &&
    new Set(samples.map(s => s.feedbackId + '/' + s.revision)).size === samples.length &&
    typeof repetitions === 'number' && Number.isInteger(repetitions) && repetitions >= 1 && repetitions <= 5;
}

function percentile(sorted: number[], percent: number) {
  return sorted[Math.ceil(sorted.length * percent / 100) - 1] ?? null;
}

function summarize(checks: Check[]) {
  let hits = 0, covered = 0, citations = 0, correct = 0, retrieved = 0;
  for (const { sample: { expected, allowed }, actual } of checks) {
    // 合成手册每题只有一条必要事实与一行获准依据。命中在工具登记时计算，独立于最终引用。
    const relevant = actual.sources.filter(s => s.runId === actual.runId && s.line === expected.line &&
      s.fileId === expected.fileId && s.versionId === expected.versionId &&
      allowed.some(f => f.fileId === s.fileId && f.versionId === s.versionId));
    retrieved += actual.sources.length;
    if (relevant.length) hits++;
    let supported = false;
    for (const claim of actual.claims) {
      const fact = claim.kind === 'fact' && claim.text === expected.text;
      const ids = claim.evidenceIds;
      const valid = ids.filter(id => relevant.some(s => s.evidenceId === id)).length;
      citations += ids.length;
      if (fact || claim.kind === 'inference') correct += valid;
      if (fact && ids.length && valid === ids.length) supported = true;
    }
    if (supported) covered++;
  }
  const attempts = checks.flatMap(c => c.actual.attempts);
  const successes = checks.filter(c => c.passed).length;
  const unknownCosts = attempts.filter(a => a.costMicros === undefined || !a.costSource || a.costSource === 'unknown').length;
  const missingUsage = attempts.filter(a => !a.usage).length;
  const first = checks.flatMap(c => c.actual.firstSegmentMs ?? []).sort((a, b) => a - b);
  const total = checks.map(c => c.actual.totalMs).sort((a, b) => a - b);
  return {
    checks, unknownCosts, missingUsage, missingFirstSegments: checks.length - first.length,
    metrics: {
      completionRate: successes / checks.length,
      recall: hits / checks.length,
      precision: retrieved ? hits / retrieved : null,
      citationAccuracy: citations ? correct / citations : null,
      coverage: covered / checks.length,
      firstSegmentP50Ms: percentile(first, 50), firstSegmentP95Ms: percentile(first, 95),
      totalP50Ms: percentile(total, 50), totalP95Ms: percentile(total, 95),
      inputTokens: !attempts.length || missingUsage ? null : attempts.reduce((sum, a) => sum + a.usage!.inputTokens, 0),
      outputTokens: !attempts.length || missingUsage ? null : attempts.reduce((sum, a) => sum + a.usage!.outputTokens, 0),
      costPerSuccessMicros: successes && !unknownCosts ?
        attempts.reduce((sum, a) => sum + a.costMicros!, 0) / successes : null,
    },
  };
}

export async function compareVersions(samples: RegressionSample[], repetitions: number,
  replay: (sample: RegressionSample, model: RegressionObservation['model']) => Promise<RegressionObservation>,
  now: () => number) {
  const results: Record<RegressionObservation['model'], Check[]> = { fast: [], deep: [] };
  for (let round = 0; round < repetitions; round++) {
    for (const sample of samples) {
      const order = round % 2 ? ['deep', 'fast'] as const : ['fast', 'deep'] as const;
      for (const model of order) {
        if (sample.expiresAt <= now()) return;
        const actual = await replay(structuredClone(sample), model);
        results[model].push(checkRegression(sample, actual));
      }
    }
  }
  if (samples.some(s => s.expiresAt <= now())) return;
  const baseline = summarize(results.fast);
  const candidate = summarize(results.deep);
  const keys = Object.keys(baseline.metrics) as (keyof typeof baseline.metrics)[];
  const delta = Object.fromEntries(keys.map(key => {
    const a = baseline.metrics[key], b = candidate.metrics[key];
    return [key, a === null || b === null ? null : b - a];
  }));
  return { baseline, candidate, delta, thresholdSource: 'pending-baseline-review' };
}
