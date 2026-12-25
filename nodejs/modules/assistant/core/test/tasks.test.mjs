import assert from 'node:assert/strict';
import test from 'node:test';
import { randomUUID } from 'node:crypto';
import { openReadTasks } from '@nexus/assistant-core';

const database = process.env.ASSISTANT_TEST_DB;
const integration = (name, run) => test(name, { skip: !database && '需要隔离 PostgreSQL' }, async t => {
  const tasks = openReadTasks(database);
  t.after(() => tasks.close());
  await tasks.migrate();
  await run(tasks);
});
function task(userId, share) {
  return {
    userId, assistantId: 'general', requestId: 'q', text: '对照', model: 'auto', temporary: false,
    conversationId: randomUUID(), runId: randomUUID(), inputMessageId: randomUUID(),
    scope: { mode: 'auto' }, calls: ['A','B'].map(fileId => ({
      id: 'read-' + fileId, fileId, versionId: 'v1', share, toolVersion: 'read-v1', stage: 'parse',
    })),
  };
}
const allow = async request => ({ subject: request.userId, allowed: true, remaining: 1 });

integration('登记后重开，漏信可对账，已提交的同批调用保留原次序和版本', async tasks => {
  const entry = task(randomUUID(), randomUUID());
  const reads = [];
  let ready = false;
  const worker = {
    check: allow,
    async lookup(call) {
      reads.push(call.id);
      if (call.fileId === 'B' && !ready) return { status: 'pending' };
      return { status: 'ready', versionId: 'v1', text: call.fileId };
    },
    async resume({ results }) {
      return results.map(call => call.id + '=' + call.text).join(',');
    },
  };
  await tasks.submit(entry);
  await tasks.reconcile(worker, entry.runId);
  const [waiting] = await tasks.list(entry.userId);
  assert.equal(waiting.state, 'WaitingForTask');
  assert.equal(waiting.stage, 'parse');
  ready = true;
  const other = openReadTasks(database);
  try {
    await other.reconcile(worker, entry.runId);
    const [done] = await other.list(entry.userId);
    assert.equal(done.result, 'read-A=A,read-B=B');
    assert.equal(done.state, 'Completed');
    assert.deepEqual(reads, ['read-A','read-B','read-B']);
  } finally {
    await other.close();
  }
});

integration('恢复按当前主体、授权、版本、预算和补充条件复核，错误有受控分类', async tasks => {
  for (const reason of ['revoked','identity','budget','version','unavailable','processing','noMatch','needsInput']) {
    const entry = task(randomUUID(), randomUUID());
    const delivered = [];
    const worker = {
      async check(data) {
        return { subject: reason === 'identity' ? 'other' : data.userId, allowed: reason !== 'revoked',
          remaining: reason === 'budget' ? 0 : 1, needsInput: reason === 'needsInput' && !data.additions.includes('仅限白班') };
      },
      async lookup(call) {
        if (reason === 'unavailable') throw new Error('内部详情');
        if (['processing','noMatch'].includes(reason)) return { status: reason };
        return { status: 'ready', versionId: reason === 'version' ? 'v2' : 'v1', text: call.id };
      },
      async resume({ additions }) { delivered.push(...additions, 'ok'); return '完成'; },
    };
    await tasks.submit(entry);
    await tasks.reconcile(worker, entry.runId);
    const [row] = await tasks.list(entry.userId);
    assert.deepEqual(delivered, []);
    if (reason === 'needsInput') {
      assert.equal(row.state, 'WaitingForUser');
      await tasks.command(entry.userId, entry.runId, 'more', 'steer', '仅限白班');
      await tasks.reconcile(worker, entry.runId);
      assert.deepEqual(delivered, ['仅限白班','ok']);
    } else {
      assert.equal(row.state, 'Failed');
      assert.equal(row.reason, reason === 'identity' ? 'revoked' : reason);
      assert.equal(row.retryable, reason === 'unavailable');
    }
  }
});

integration('两人只登记一次共享处理，独立取消，失租和重复通知只能提交一份结果', async tasks => {
  const share = randomUUID();
  const first = task(randomUUID(), share);
  const second = task(randomUUID(), share);
  await Promise.all([tasks.submit(first), tasks.submit(second)]);
  assert.equal((await tasks.jobs()).filter(job => job.share === share).length, 2);
  await tasks.command(first.userId, first.runId, 'stop', 'cancel');
  const entered = Promise.withResolvers();
  const release = Promise.withResolvers();
  const worker = {
    check: allow,
    lookup: async call => ({ status: 'ready', text: call.fileId, versionId: call.versionId }),
    async resume({ additions }) {
      if (!additions.length) {
        entered.resolve();
        await release.promise;
        return '失租';
      }
      return '新回答';
    },
  };
  const stale = tasks.notify(worker, first.calls[0]);
  await entered.promise;
  await tasks.command(second.userId, second.runId, 'more', 'steer', '缩短');
  await Promise.all([tasks.notify(worker, first.calls[0]), tasks.notify(worker, second.calls[1])]);
  release.resolve();
  await stale;
  await tasks.reconcile(worker, second.runId);
  const [cancelled] = await tasks.list(first.userId);
  assert.equal(cancelled.state, 'Cancelled');
  assert.equal(cancelled.unread, false);
  const [done] = await tasks.list(second.userId);
  assert.equal(done.result, '新回答');
  assert.equal(done.unread, true);
  await tasks.ack(second.userId, second.runId);
  await tasks.notify(worker, first.calls[0]);
  assert.equal((await tasks.list(second.userId))[0].unread, false);
});

integration('等待中或续答期间撤权，保留终止原因且不交付受限正文与通知', async tasks => {
  for (const when of ['等待','续答']) {
    const entry = task(randomUUID(), randomUUID());
    let allowed = true;
    let ready = false;
    let attempts = 0;
    const worker = {
      check: async data => ({ ...await allow(data), allowed }),
      lookup: async call => !ready && call.fileId === 'B' ? { status: 'pending' }
        : { status: 'ready', versionId: 'v1', text: call.id },
      async resume() { attempts++; allowed = false; return '禁止交付'; },
    };
    await tasks.submit(entry);
    await tasks.reconcile(worker, entry.runId);
    assert.equal((await tasks.list(entry.userId))[0].state, 'WaitingForTask');
    ready = true;
    allowed = when !== '等待';
    await tasks.notify(worker, entry.calls[1]);
    const [row] = await tasks.list(entry.userId);
    assert.equal(attempts, when === '等待' ? 0 : 1);
    assert.equal(row.reason, 'revoked');
    assert.equal(row.result, undefined);
    assert.equal(row.unread, false);
  }
});
