interface Source { fileId: string; versionId: string }
export interface ManualFact extends Source {
  evidenceId: string;
  line: number;
  code: string;
  celsius: number;
}

export interface RegressionSample {
  feedbackId: string;
  revision: number;
  origin: 'redacted' | 'synthetic-equivalent';
  expiresAt: number;
  question: string;
  allowed: Source[];
  expected: Source & { line: number; text: string };
  maxAttempts: number;
}

export function reviewManual(feedbackId: string, runId: string, fact: ManualFact, revision: number,
                             body: unknown, now: number): RegressionSample | undefined {
  const keys = ['runId', 'evidenceId', 'verified', 'origin', 'expectedCelsius', 'expiresAt', 'maxAttempts'];
  if (!body || typeof body !== 'object' || Object.keys(body).some(k => !keys.includes(k))) return;
  const review = body as Record<string, unknown>;
  const { origin, expiresAt, maxAttempts } = review;
  if (review.verified !== true || review.runId !== runId || review.evidenceId !== fact.evidenceId ||
      review.expectedCelsius !== fact.celsius || !/^E\d{3}$/.test(fact.code) ||
      origin !== 'redacted' && origin !== 'synthetic-equivalent' ||
      typeof expiresAt !== 'number' || !Number.isSafeInteger(expiresAt) || expiresAt <= now ||
      typeof maxAttempts !== 'number' || !Number.isSafeInteger(maxAttempts) ||
      maxAttempts < 1 || maxAttempts > 32) return;
  const source = { fileId: fact.fileId, versionId: fact.versionId };
  return {
    feedbackId, revision, origin, expiresAt, maxAttempts,
    question: origin === 'redacted' ? fact.code + ' 上限是多少？' : '请查找 ' + fact.code + ' 温度阈值。',
    allowed: [source], expected: { ...source, line: fact.line, text: fact.code + ' 上限为 ' + fact.celsius + '℃。' },
  };
}

export interface RegressionObservation {
  runId: string;
  model: 'fast' | 'deep';
  stopReason?: string;
  modelScore?: number;
  attempts: {
    deployment: string; revision: string; outcome: string;
    priceRevision?: string; costSource?: 'actual' | 'estimated' | 'unknown';
    usage?: { inputTokens: number; outputTokens: number }; costMicros?: number;
  }[];
  firstSegmentMs?: number;
  totalMs: number;
  tools: { name: string; version: string }[];
  claims: { kind: 'fact' | 'inference' | 'gap'; text: string; evidenceIds: string[]; latest?: boolean }[];
  sources: (Source & { evidenceId: string; runId: string; line: number })[];
}

export function checkRegression(sample: RegressionSample, actual: RegressionObservation) {
  const { expected, allowed } = sample;
  const differences = new Set<string>();
  if (actual.stopReason === 'model_limit' || actual.attempts.length > sample.maxAttempts) differences.add('budget');
  if (actual.stopReason || !actual.attempts.length || actual.attempts.some(a => a.outcome !== 'success')) {
    differences.add('execution');
  }
  if (actual.tools.length !== 1 || actual.tools[0]?.name !== 'readAlarmLimit' ||
      actual.tools[0].version !== '1') differences.add('tool');
  const registered = new Map(actual.sources.map(source => [source.evidenceId, source]));
  if (registered.size !== actual.sources.length) differences.add('citation');
  for (const source of actual.sources) {
    if (!allowed.some(f => f.fileId === source.fileId && f.versionId === source.versionId)) differences.add('scope');
  }
  if (!actual.claims.some(c => c.kind === 'fact')) differences.add('fact');
  for (const claim of actual.claims) {
    if (claim.kind === 'gap' || claim.kind === 'fact' && claim.text !== expected.text) differences.add('fact');
    if (!claim.evidenceIds.length) differences.add('citation');
    for (const id of claim.evidenceIds) {
      const source = registered.get(id);
      if (!source || source.runId !== actual.runId || source.fileId !== expected.fileId ||
          source.versionId !== expected.versionId || source.line !== expected.line) differences.add('citation');
      // 此样本只取合成手册的已核实当前版本。版本声明不能由授权范围推断。
      if (claim.latest && (!source || source.fileId !== expected.fileId ||
          source.versionId !== expected.versionId)) differences.add('latest');
    }
  }
  return { sample, actual, differences: [...differences], passed: differences.size === 0 };
}
