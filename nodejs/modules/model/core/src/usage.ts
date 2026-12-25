import { appendFileSync, existsSync, readFileSync } from 'node:fs';
import { setTimeout as delay } from 'node:timers/promises';
import { createQueue, type Priority } from './schedule.js';
import { ModelLimit, type ModelUsage } from '@nexus/model-contracts';
import { isDeepStrictEqual } from 'node:util';
import { randomUUID } from 'node:crypto';
import type { Deployment, ModelAttempt, Price } from './deployment.js';

// 只有提供方适配器明确判定可以安全重试时才使用。
export class ModelTransientError extends Error {
  readonly code = 'MODEL_TRANSIENT';
  constructor(readonly reason: 'transient' | 'rate-limit') {
    super('模型服务暂时不可用，请稍后重试。');
  }
}

export interface Limit {
  tokens?: number;
  concurrency?: number;
  requestsPerMinute?: number;
  tokensPerMinute?: number;
  costMicros?: number;
}
interface Limits {
  journalPath?: string;
  perUser?: Limit;
  perRun?: Limit;
  deployments?: Record<string, Limit>;
  maxWaitMs?: number;
  pools?: Record<string, Limit>;
}
export interface Metering {
  ledger: ReturnType<typeof createModelLedger>;
  runId: string;
  userId: string;
  reserveTokens: number;
  maxOutputBytes?: number;
  priority?: Priority;
}
export interface ModelCall {
  id: string;
  firstToken(): void;
  report(usage: ModelUsage): void;
}
export interface Entry extends Omit<ModelAttempt, 'parts'> {
  id: string;
  userId: string;
  runId: string;
  pool: string;
  turn: number;
  attempt: number;
  startedAt: number;
  queueMs: number;
  firstTokenMs?: number;
  durationMs?: number;
  reserved: number;
  usage?: ModelUsage;
  price?: Price;
  costSource: 'unknown' | 'estimated' | 'actual';
  costMicros?: number;
  outcome: 'running' | 'success' | 'cancelled' | 'failed' | 'rate-limit' | 'transient' | 'interrupted' | 'unknown';
}

function count(value: number) {
  if (!Number.isSafeInteger(value) || value < 0) throw new RangeError('无效的用量或限制');
  return value;
}

function normalize({ inputTokens, outputTokens, cachedTokens, reasoningTokens, actualMicros }: ModelUsage): ModelUsage {
  if ((cachedTokens ?? 0) > inputTokens || (reasoningTokens ?? 0) > outputTokens) {
    throw new RangeError('Token 明细超过总数');
  }
  return {
    inputTokens: count(inputTokens), outputTokens: count(outputTokens),
    ...(cachedTokens === undefined ? {} : { cachedTokens: count(cachedTokens) }),
    ...(reasoningTokens === undefined ? {} : { reasoningTokens: count(reasoningTokens) }),
    ...(actualMicros === undefined ? {} : { actualMicros: count(actualMicros) }),
  };
}

function account(entry: Entry, usage: ModelUsage) {
  const { price } = entry;
  if (usage.actualMicros !== undefined) {
    entry.costMicros = usage.actualMicros;
    entry.costSource = 'actual';
  } else if (price) {
    entry.costMicros = count(usage.inputTokens * price.inputMicros + usage.outputTokens * price.outputMicros);
    entry.costSource = 'estimated';
  }
  entry.usage = usage;
}

function reserveCost(price: Price | undefined, tokens: number) {
  if (!price) return Infinity;
  return count(tokens * Math.max(count(price.inputMicros), count(price.outputMicros)));
}

function exceeds(value: number, limit?: number) {
  return limit !== undefined && value > count(limit);
}

function available(entries: Iterable<Entry>, limit: Limit | undefined, matches: (entry: Entry) => boolean,
                   tokens: number, cost: number) {
  if (!limit) return true;
  const cutoff = Date.now() - 60_000;
  let running = 0, requests = 1, recentTokens = tokens;
  for (const entry of entries) {
    if (!matches(entry)) continue;
    if (entry.outcome === 'running') running++;
    const used = entry.usage ? entry.usage.inputTokens + entry.usage.outputTokens : entry.reserved;
    tokens += used;
    cost += entry.costMicros ?? reserveCost(entry.price, entry.reserved);
    if (entry.startedAt > cutoff) {
      recentTokens += used;
      requests++;
    }
  }
  if (exceeds(tokens, limit.tokens) || exceeds(cost, limit.costMicros) ||
      exceeds(requests, limit.requestsPerMinute) || exceeds(recentTokens, limit.tokensPerMinute)) {
    throw new ModelLimit();
  }
  return !exceeds(running + 1, limit.concurrency);
}

export function createModelLedger(config: Limits = {}) {
  const limits = structuredClone(config);
  const schedule = createQueue(count(limits.maxWaitMs ?? 5000));
  const records = new Map<string, Entry>();
  const { journalPath } = limits;
  if (journalPath && existsSync(journalPath)) {
    for (const line of readFileSync(journalPath, 'utf8').split('\n')) {
      if (!line) continue;
      const entry: Entry = JSON.parse(line);
      // 上次退出时仍在执行的调用保留预留额，等待供应商核对。
      if (entry.outcome === 'running') entry.outcome = 'unknown';
      records.set(entry.id, entry);
    }
  }
  function save(entry: Entry) {
    if (journalPath) {
      appendFileSync(journalPath, JSON.stringify(entry) + '\n', { mode: 0o600, flush: true });
    }
    records.set(entry.id, entry);
  }

  return {
    setCapacity(pools: Record<string, Limit>, deployments: Record<string, Limit>) {
      // 切换限额不更换队列、预留或历史记录。后续准入读取当前限额。
      limits.pools = structuredClone(pools);
      limits.deployments = structuredClone(deployments);
    },
    settle(id: string, value: ModelUsage) {
      const entry = records.get(id);
      if (!entry || entry.outcome === 'running') throw new Error('无法核对此调用');
      const usage = normalize(value);
      if (entry.usage) {
        if (!isDeepStrictEqual(entry.usage, usage)) throw new Error('结算信息冲突');
        return false;
      }
      const updated = { ...entry };
      account(updated, usage);
      save(updated);
      return true;
    },
    records: (runId?: string) => structuredClone([...records.values()].filter(entry =>
      runId === undefined || entry.runId === runId)),
    async execute<T>(scope: Metering, turn: number, target: Deployment, request: ModelAttempt,
                     authorize: () => void, send: (call: ModelCall) => Promise<T>, signal?: AbortSignal): Promise<T> {
      const { runId, userId, reserveTokens } = scope;
      const pool = target.pool ?? target.id;
      if (!count(reserveTokens)) throw new ModelLimit();
      const cost = reserveCost(target.price, reserveTokens);
      const check = (limit: Limit | undefined, matches: (entry: Entry) => boolean) =>
        available(records.values(), limit, matches, reserveTokens, cost);
      const ready = () => check(limits.pools?.[pool], e => e.pool === pool)
        && check(limits.deployments?.[target.id], e => e.deployment === target.id)
        && check(limits.perUser, e => e.userId === userId)
        && check(limits.perRun, e => e.runId === runId);
      for (let attempt = 1; ; attempt++) {
        const queuedAt = Date.now();
        try {
          return await schedule(scope.priority ?? 'interactive', ready, async () => {
            authorize();
            const { parts, ...metadata } = request;
            const entry: Entry = {
              ...metadata, turn, attempt, pool, runId, userId, reserved: reserveTokens, id: randomUUID(), outcome: 'running',
              queueMs: Date.now() - queuedAt, startedAt: Date.now(), price: target.price, costSource: 'unknown',
            };
            save({ ...entry });
            let usage: ModelUsage | undefined;
            try {
              const result = await send({
                id: entry.id,
                firstToken() {
                  if (entry.outcome === 'running') entry.firstTokenMs ??= Date.now() - entry.startedAt;
                },
                report(value) { usage = normalize(value); },
              });
              signal?.throwIfAborted();
              entry.outcome = 'success';
              return result;
            } catch (error) {
              if (!signal?.aborted && entry.firstTokenMs !== undefined) {
                entry.outcome = 'interrupted';
                throw new Error('模型输出已中断，未自动重试。');
              }
              entry.outcome = signal?.aborted ? 'cancelled'
                : error instanceof ModelTransientError ? error.reason : 'failed';
              throw error;
            } finally {
              entry.durationMs = Date.now() - entry.startedAt;
              if (usage) account(entry, usage);
              save(entry);
            }
          }, signal);
        } catch (error) {
          signal?.throwIfAborted();
          if (!(error instanceof ModelTransientError) || attempt >= 3) throw error;
          await delay(100 * 2 ** (attempt - 1), undefined, { signal });
        }
      }
    },
  };
}
