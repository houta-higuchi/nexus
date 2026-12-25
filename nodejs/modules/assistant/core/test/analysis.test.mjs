import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { createTemperatureAnalyses, ChatError } from '@nexus/assistant-core';

const body = { question: 'E001 的平均温度', start: '2026-01-01', endExclusive: '2026-01-02' };
const access = {
  sub: 'lin', baseId: 'lab', now: () => 1, signal: new AbortController().signal,
  renew: async () => ({ sub: 'lin', permissions: ['Assistant.Access', 'analysis.execute', 'analysis.read', 'analysis.code'] }),
  allows: async () => true,
};
async function prepare(query) {
  return {
    parseIds: ['test-parse'],
    conditions: { ...query, offset: '+08:00', dateFormat: 'YYYY-MM-DD', unit: '℃' },
    days: [{ date: query.start, hundredths: 27 }],
    manifest: { id: 'day', expiresAt: 2, cutoff: 1, inputs: [{ fileId: 'a', versionId: '1', status: 'success' }], coverage: {} },
  };
}

test('语法和类型错误各换用受控修订，登记通过复算的最终代码', async () => {
  const runs = createTemperatureAnalyses();
  const attempts = [];
  const { id } = await runs.submit(access, body, prepare, async task => {
    attempts.push(task);
    if (attempts.length === 1) return 'syntax_error';
    if (attempts.length === 2) return 'type_error';
    return {
      rows: [1], metrics: { total: 27, mean: 27 }, image: 'sha256:' + 'c'.repeat(64),
      codeDigest: 'sha256:' + createHash('sha256').update(task.code).digest('hex'),
    };
  });
  assert.equal(new Set(attempts.map(task => task.code)).size, 3);
  assert.equal(new Set(attempts.map(task => task.version)).size, 1);
  assert.equal((await runs.read(access, id)).code, attempts[2].code);
});

test('修复上限与总调用预算独立约束，首次调用计入总预算', async () => {
  for (const [options, calls, reason] of [
    [{}, 4, 'repair_limit'], [{ maxRepairs: 0 }, 1, 'repair_limit'],
    [{ maxRepairs: 2 }, 3, 'repair_limit'], [{ maxCalls: 2 }, 2, 'budget_exceeded'],
    [{ maxCalls: 0 }, 0, 'budget_exceeded'],
  ]) {
    const attempts = [];
    const runs = createTemperatureAnalyses(options);
    await assert.rejects(runs.submit(access, body, prepare, async task => {
      attempts.push(task.code);
      return 'syntax_error';
    }), error => {
      assert.equal(error.status, 409);
      assert.deepEqual(error.progress, { reason, calls, repairs: Math.max(calls - 1, 0), completed: [] });
      return true;
    });
    assert.equal(attempts.length, calls);
    assert.equal(new Set(attempts).size, calls);
  }
  for (const options of [{ maxRepairs: 4 }, { maxRepairs: -1 }, { maxCalls: NaN }, { maxCalls: 1.5 }]) {
    assert.throws(() => createTemperatureAnalyses(options), RangeError);
  }
});

test('权限失败、隔离异常及口径不明均立即停止，修复前复核授权', async () => {
  const runs = createTemperatureAnalyses();
  let allowed = true;
  const scoped = { ...access, allows: async () => allowed };
  let calls = 0;
  for (const status of [403, 503, 409]) {
    await assert.rejects(runs.submit(scoped, body, prepare, async () => {
      calls++;
      throw new ChatError(status);
    }), { status });
  }
  await assert.rejects(runs.submit(scoped, { ...body, question: '求平均' }, prepare, async () => calls++), { status: 400 });
  assert.equal(calls, 3);
  await assert.rejects(runs.submit(scoped, body, prepare, async () => {
    calls++;
    allowed = false;
    return 'type_error';
  }), { status: 403 });
  assert.equal(calls, 4);
});
