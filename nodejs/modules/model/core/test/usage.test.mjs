import assert from 'node:assert/strict';
import test from 'node:test';
import { createModelLedger, createModelSession, ModelTransientError } from '@nexus/model-core';

const input = { parts: [{ kind: 'user', content: '合成标记-731', level: 'Public' }] };
const price = { revision: 'p1', inputMicros: 2, outputMicros: 5 };
const deployment = {
  id: 'd1', provider: 'synthetic', model: 'v1', zone: 'private', levels: ['Public'],
  capabilities: ['text'], maxInputBytes: 4096, pool: 'shared', price,
};
function invoke(ledger, send, { id = 'd1', signal, authorized, ...scope } = {}) {
  return createModelSession({
    revision: 'r1', purpose: 'summary', selection: 'auto', authorized: authorized ?? (() => true),
    deployments: [{ ...deployment, id }], routes: [{ purpose: 'summary', selection: 'auto', deployments: [id] }],
    metering: { ledger, userId: 'u', runId: 'r', reserveTokens: 8, ...scope },
    notify() {}, send,
  }).invoke(input, signal);
}

test('并发跨部署共享预留，确认取消消耗后只释放剩余部分', async () => {
  const ledger = createModelLedger({ pools: { shared: { tokens: 10 } } });
  const controller = new AbortController();
  const started = Promise.withResolvers();
  const first = invoke(ledger, async (_, signal, call) => {
    call.report({ inputTokens: 2, outputTokens: 0 });
    started.resolve();
    await new Promise((_, reject) => signal.addEventListener('abort', () => reject(signal.reason)));
  }, { signal: controller.signal });
  await started.promise;
  const sent = [];
  const next = (reserveTokens = 8) => invoke(ledger, async (request, _, call) => {
    sent.push(request.deployment);
    call.report({ inputTokens: 5, outputTokens: 3 });
  }, { id: 'd2', userId: 'u2', runId: 'r2', reserveTokens });
  await assert.rejects(next(), { code: 'MODEL_LIMIT' });
  controller.abort();
  await assert.rejects(first, { name: 'AbortError' });
  await next();
  await assert.rejects(next(1), { code: 'MODEL_LIMIT' });
  assert.deepEqual(sent, ['d2']);
  assert.deepEqual(ledger.records().map(r => r.outcome), ['cancelled', 'success']);
});

test('未知用量继续占用额度，按调用标识核对，重复投递不返还两次', async () => {
  const ledger = createModelLedger({ perUser: { tokens: 10 } });
  let id;
  await invoke(ledger, async (_, __, call) => { id = call.id; });
  const next = reserveTokens => invoke(ledger, async () => 'ok', { runId: 'r2', reserveTokens });
  await assert.rejects(next(3), { code: 'MODEL_LIMIT' });
  assert.equal(ledger.records()[0].costSource, 'unknown');
  assert.throws(() => ledger.settle(id, { inputTokens: -3, outputTokens: 1 }));
  const usage = { inputTokens: 2, outputTokens: 1 };
  assert.equal(ledger.settle(id, usage), true);
  assert.equal(ledger.settle(id, usage), false);
  assert.throws(() => ledger.settle(id, { ...usage, outputTokens: 0 }));
  await assert.rejects(next(8), { code: 'MODEL_LIMIT' });
  assert.equal(await next(7), 'ok');
  assert.equal(ledger.records()[0].costMicros, 9);
});

test('共享并发位优先交互，排队取消或撤权不发送', async () => {
  const ledger = createModelLedger({ pools: { shared: { concurrency: 1 } } });
  const gate = Promise.withResolvers();
  const order = [];
  const first = invoke(ledger, () => gate.promise);
  const controller = new AbortController();
  let allowed = true;
  const enqueue = (id, scope) => invoke(ledger, async () => { order.push(id); }, { ...scope, id });
  const low = enqueue('low', { priority: 'backfill' });
  const cancel = enqueue('cancel', { signal: controller.signal });
  const revoked = enqueue('revoked', { authorized: () => allowed });
  const high = enqueue('high', {});
  allowed = false;
  controller.abort();
  await assert.rejects(cancel, { name: 'AbortError' });
  assert.deepEqual(order, []);
  gate.resolve();
  await Promise.all([first, high, low, assert.rejects(revoked, { code: 'MODEL_UNAVAILABLE' })]);
  assert.deepEqual(order, ['high', 'low']);
  assert.equal(ledger.records().length, 3);
});

test('每次发送同时检查 Run 费用、部署请求频率和共享池 Token 速率', async t => {
  t.mock.timers.enable({ apis: ['Date'], now: 1000 });
  const ledger = createModelLedger({
    perRun: { costMicros: 40 },
    deployments: { d1: { requestsPerMinute: 1 } },
    pools: { shared: { tokensPerMinute: 11 } },
  });
  const send = async (_, __, call) => {
    call.report({ inputTokens: 3, outputTokens: 1, actualMicros: 35 });
    return 'ok';
  };
  const next = (runId, id, reserveTokens) => invoke(ledger, send, { runId, id, reserveTokens });
  await next('r', 'd1', 8);
  await assert.rejects(next('r', 'd2', 2), { code: 'MODEL_LIMIT' });
  await assert.rejects(next('r2', 'd1', 1), { code: 'MODEL_LIMIT' });
  await assert.rejects(next('r2', 'd2', 8), { code: 'MODEL_LIMIT' });
  t.mock.timers.tick(60_000);
  assert.equal(await next('r2', 'd1', 8), 'ok');
  assert.equal(ledger.records().length, 2);
});

test('实际出站 429 和 503 最多三次，重试重新检查授权并沿用轮次', async t => {
  const { createServer } = await import('node:http');
  const { once } = await import('node:events');
  const statuses = [429, 503, 503, 429];
  const server = createServer((req, res) => res.writeHead(statuses.shift() ?? 200).end());
  server.listen(0, '127.0.0.1');
  await once(server, 'listening');
  t.after(() => new Promise(resolve => server.close(resolve)));
  const ledger = createModelLedger();
  const send = async (_, signal, call) => {
    const response = await fetch('http://127.0.0.1:' + server.address().port, { signal });
    call.report({ inputTokens: 0, outputTokens: 0 });
    if (!response.ok) throw new ModelTransientError(response.status === 429 ? 'rate-limit' : 'transient');
  };
  await assert.rejects(invoke(ledger, send), { code: 'MODEL_TRANSIENT' });
  assert.deepEqual(ledger.records().map(r => [r.turn, r.attempt, r.outcome]), [
    [1, 1, 'rate-limit'], [1, 2, 'transient'], [1, 3, 'transient'],
  ]);
  await assert.rejects(invoke(ledger, send, { authorized: () => statuses.length > 0 }),
    { code: 'MODEL_UNAVAILABLE' });
  assert.equal(ledger.records().length, 4);
});

test('采样关闭，独立核对各次费用与 Token，重开本地记录后重复投递仍幂等', async t => {
  const { mkdtempSync, rmSync } = await import('node:fs');
  const { tmpdir } = await import('node:os');
  const { join } = await import('node:path');
  const dir = mkdtempSync(join(tmpdir(), 'synthetic-usage-'));
  t.after(() => rmSync(dir, { recursive: true, force: true }));
  const config = { journalPath: join(dir, 'calls.jsonl') };
  const ledger = createModelLedger(config);
  const samples = [
    { inputTokens: 4, outputTokens: 2, cachedTokens: 1, reasoningTokens: 1, actualMicros: 12 },
    { inputTokens: 5, outputTokens: 1 },
  ];
  const ids = [];
  await invoke(ledger, async (_, signal, call) => {
    call.report(samples[ids.length]);
    ids.push(call.id);
    if (ids.length === 1) throw new ModelTransientError('transient');
    call.firstToken();
    return 'ok';
  });
  const restored = createModelLedger(config);
  for (const [i, id] of ids.entries()) assert.equal(restored.settle(id, samples[i]), false);
  const records = restored.records();
  assert.equal(records.length, 2);
  assert.doesNotMatch(JSON.stringify(records), /合成标记-731/);
  assert.deepEqual(records.map(r => r.usage), samples);
  assert.deepEqual(records.map(r => [r.costSource, r.costMicros]), [['actual', 12], ['estimated', 15]]);
  for (const record of records) {
    assert.deepEqual([record.purpose, record.deployment, record.revision, record.price.revision],
      ['summary', 'd1', 'r1', 'p1']);
    assert.ok(record.queueMs >= 0 && record.durationMs >= 0);
  }
  assert.ok(records[1].firstTokenMs >= 0);
});

test('已创建会话固定额度范围，外部配置变化不能绕开硬上限', async () => {
  const ledger = createModelLedger({ perRun: { tokens: 8 } });
  const options = {
    revision: 'r1', purpose: 'summary', selection: 'auto', authorized: () => true,
    deployments: [deployment], routes: [{ purpose: 'summary', selection: 'auto', deployments: ['d1'] }],
    metering: { ledger, userId: 'u', runId: 'r', reserveTokens: 8 },
    notify() {}, async send() { return 'ok'; },
  };
  const session = createModelSession(options);
  await session.invoke(input);
  options.metering.runId = 'new';
  await assert.rejects(session.invoke(input), { code: 'MODEL_LIMIT' });
  delete options.metering;
  await assert.rejects(session.invoke(input), { code: 'MODEL_LIMIT' });
});
