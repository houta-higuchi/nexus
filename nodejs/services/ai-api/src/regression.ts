import { randomUUID } from 'node:crypto';
import { EvidenceBook } from '@nexus/assistant-core';
import type { RegressionObservation, RegressionSample } from '@nexus/evaluation-core';
import { createModelLedger } from '@nexus/model-core';
import { chatExecutor } from './chat-model.js';

// 只运行合成手册问答。每次创建独立账本与证据簿，不接入会话、外部模型或业务工具。
export async function replayManual(sample: RegressionSample, model: RegressionObservation['model']) {
  const ledger = createModelLedger({ perRun: { requestsPerMinute: sample.maxAttempts } });
  const runId = randomUUID();
  const evidence = new EvidenceBook(runId, sample.allowed);
  const actual: RegressionObservation = {
    runId, model, attempts: [], tools: [], claims: [], sources: [], totalMs: 0,
  };
  const start = performance.now();
  await chatExecutor(ledger)({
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
  }, AbortSignal.timeout(10_000), () => []);
  actual.totalMs = performance.now() - start;
  actual.attempts = ledger.records(runId).map(({ deployment, revision, outcome, usage, costMicros }) =>
    ({ deployment, revision, outcome, usage, costMicros }));
  for (const [evidenceId, entry] of evidence.save(actual.claims.flatMap(claim => claim.evidenceIds))) {
    if ('fileId' in entry.source) {
      const { fileId, versionId, line } = entry.source;
      actual.sources.push({ evidenceId, runId: entry.runId, fileId, versionId, line });
    }
  }
  return actual;
}
