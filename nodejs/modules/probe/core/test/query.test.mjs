import assert from 'node:assert/strict';
import test from 'node:test';
import { syntheticProbe } from '@nexus/probe-core';

test('合成查询只返回样本内的上限', async () => {
  assert.deepEqual(await syntheticProbe.query({ code: 'E001' }), { code: 'E001', limitCelsius: 75 });
  assert.deepEqual(await syntheticProbe.query({ code: 'E002' }), { code: 'E002', limitCelsius: null });
});

import { ProbeRuns } from '@nexus/probe-core';

test('挂起的探针受并发、队列和截止时间限制，超时取消端口并释放执行位', async () => {
  const signals = [];
  const runs = new ProbeRuns((_prompt, _, { signal }) => {
    signals.push(signal);
    return new Promise(() => {});
  }, { concurrency: 1, queue: 1, timeoutMs: 20 });
  const first = runs.get(runs.submit('1', 'E001'));
  assert.equal(runs.submit('2', 'E001'), undefined);
  const command = { requestId: 'a', action: 'followUp', text: 'E002' };
  const next = first.command(command);
  assert.ok(next);
  assert.equal(first.command({ ...command, requestId: 'b' }), undefined);
  await new Promise(resolve => setTimeout(resolve, 150));
  assert.equal(first.snapshot().state, 'Failed');
  assert.equal(runs.get(next).snapshot().state, 'Failed');
  assert.ok(signals.every(signal => signal.aborted));
  assert.ok(runs.submit('2', 'E001'));
});
