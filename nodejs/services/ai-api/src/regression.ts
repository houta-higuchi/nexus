import { randomUUID } from 'node:crypto';
import { EvidenceBook, type TextSource } from '@nexus/assistant-core';
import type { RegressionObservation, RegressionSample } from '@nexus/evaluation-core';
import { createModelLedger, createModelReleases, type ModelReleases } from '@nexus/model-core';
import { chatExecutor, deployments } from './chat-model.js';

export const experiment = {
  revision: 'manual-v3-utf8-v1', maxInputBytes: 16_000, deadlineMs: 10_000,
  prices: {
    'sample-fast': { inputMicros: 1, outputMicros: 2 },
    'sample-pro': { inputMicros: 2, outputMicros: 4 },
  },
};

// 按合成 Token 计量的实验价格。固定两组输入窗口和资源池上限，只有档位、部署和单价不同。
export function replayComparison(sample: RegressionSample, model: RegressionObservation['model']) {
  const capacity = { concurrency: 1, tokens: 32_000 * sample.maxAttempts };
  const models = createModelReleases(deployments.map(d => ({ ...d, maxInputBytes: experiment.maxInputBytes })), {
    pools: [{ id: 'evaluation', ...capacity }],
    deployments: Object.entries(experiment.prices).map(([id, price]) =>
      ({ id, pool: 'evaluation', ...capacity, ...price })),
    routes: (['auto', 'fast', 'deep'] as const).map(selection => ({
      purpose: 'inference', selection, priority: 'interactive',
      deployments: [selection === 'deep' ? 'sample-pro' : 'sample-fast'],
    })),
  }, async () => false);
  models.ledger.setCapacity({ evaluation: { ...capacity, requestsPerMinute: sample.maxAttempts } }, {});
  return replayManual(sample, model, models);
}

// 只运行合成手册问答。每次创建独立账本与证据簿，不接入会话、外部模型或业务工具。
export async function replayManual(sample: RegressionSample, model: RegressionObservation['model'], models?: ModelReleases) {
  const ledger = models?.ledger ?? createModelLedger({ perRun: { requestsPerMinute: sample.maxAttempts } });
  const runId = randomUUID();
  const actual: RegressionObservation = {
    runId, model, attempts: [], tools: [], claims: [], sources: [], totalMs: 0,
  };
  const evidence = new class extends EvidenceBook {
    override register(id: string, source: TextSource) {
      const entry = super.register(id, source);
      const { fileId, versionId, line } = source;
      actual.sources.push({ evidenceId: entry.evidenceId, runId, fileId, versionId, line });
      return entry;
    }
  }(runId, sample.allowed);
  const start = performance.now();
  await chatExecutor(ledger, undefined, undefined, undefined, undefined, models)({
    runId, evidence, model, userId: 'evaluation', assistantId: 'general', prompt: '请回答通用问题。',
    scope: { mode: 'selectedOnly', files: sample.allowed }, text: sample.question,
    temporary: true, history: [], filtered: 0,
    recordContext() {},
    recordStop(code) { actual.stopReason = code; },
    recordTool({ name, version }) { actual.tools.push({ name, version }); },
  }, segment => {
    actual.firstSegmentMs ??= performance.now() - start;
    if (typeof segment !== 'string') {
      const { kind, text, evidenceIds } = segment;
      actual.claims.push({ kind, text, evidenceIds });
    }
  }, AbortSignal.timeout(experiment.deadlineMs), () => []);
  actual.totalMs = performance.now() - start;
  actual.attempts = ledger.records(runId).map(({ deployment, revision, outcome, usage, costMicros, price, costSource }) =>
    ({ deployment, revision, outcome, usage, costMicros, priceRevision: price?.revision, costSource }));
  return actual;
}
