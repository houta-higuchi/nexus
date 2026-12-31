import type { Metering } from '@nexus/model-core';

// 反馈只需要尝试与计量，不携带模型请求、用户标识或数据正文。
export function modelAttempts(ledger: Metering['ledger'], id: string) {
  return ledger.records(id).map(call => ({
    id: call.id, turn: call.turn, attempt: call.attempt, purpose: call.purpose,
    model: call.model, deployment: call.deployment, revision: call.revision, outcome: call.outcome,
    durationMs: call.durationMs, priceRevision: call.price?.revision,
    costSource: call.costSource, costMicros: call.costMicros, usage: call.usage,
  }));
}
