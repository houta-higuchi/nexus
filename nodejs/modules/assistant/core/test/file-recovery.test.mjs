import { test } from 'node:test';
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { openFileJobs, openFileLaunches } from '@nexus/assistant-core';

const db = process.env.FILE_JOBS_TEST_URL;
async function setup(t) {
  const realm = { tenant: randomUUID(), assistantId: 'manual' };
  const site = openFileLaunches(db, realm);
  const jobs = openFileJobs(db);
  t.after(async () => { await site.close(); await jobs.close(); });
  await site.migrate();
  await jobs.migrate();
  const item = { fileId: randomUUID(), versionId: randomUUID() };
  const request = { requestId: randomUUID(), text: 'E001 上限', intent: 'ask',
    scope: { mode: 'selectedOnly', files: [item] } };
  async function ask(actor) {
    const launch = await site.issue(actor, { requestId: randomUUID(), items: [item], assistantId: realm.assistantId });
    const { conversationId } = await site.redeem(actor, launch.launchId, false, async v => ({ ...v, version: 3 }));
    const submit = () => jobs.wait(realm, actor, conversationId, request,
      async taskId => ({ taskId, actor, proof: 'protected' }));
    return { ...await submit(), submit, conversationId };
  }
  return { realm, site, jobs, ask };
}

test('同版两个等待者独立取消，重连只恢复本人原 Run，重复提交不再排队', { skip: !db }, async t => {
  const { site, jobs, ask, realm } = await setup(t);
  const actor = randomUUID(), peer = randomUUID();
  const first = await ask(actor), second = await ask(peer);
  const command = randomUUID();
  assert.equal((await site.run(actor, first.runId)).snapshot.state, 'WaitingForTask');
  assert.equal((await jobs.pendingAnswers(realm)).length, 2);
  assert.equal(await jobs.cancelAnswer(realm, peer, first.runId, command), null);
  const receipt = await jobs.cancelAnswer(realm, actor, first.runId, command);
  assert.ok(receipt.commandId);
  assert.deepEqual(await jobs.cancelAnswer(realm, actor, first.runId, command), receipt);
  assert.equal((await first.submit()).runId, first.runId);
  const restored = openFileJobs(db);
  t.after(() => restored.close());
  const queue = await restored.pendingAnswers(realm);
  assert.equal(queue.length, 1);
  assert.deepEqual(Object.keys(queue[0]), ['taskId']);
  assert.equal((await site.run(actor, first.runId)).snapshot.state, 'Cancelled');
  assert.equal((await site.run(peer, second.runId)).snapshot.state, 'WaitingForTask');
});

test('丢失通知后补查，重复并发和迟到唤醒不能重复提交答案或外发', { skip: !db }, async t => {
  const { site, jobs, ask, realm } = await setup(t);
  const actor = randomUUID();
  const { runId } = await ask(actor);
  const [message] = await jobs.pendingAnswers(realm);
  const restored = openFileJobs(db);
  t.after(() => restored.close());
  let calls = 0;
  const worker = {
    clientId: 'qa', targetRevision: 'r6', admit: async ({ actor, taskId }) => ({ actor, taskId }),
    async execute(context) {
      assert.equal(context.runId, runId);
      await context.reserveModel();
      calls++;
      return { segments: [{ kind: 'fact', text: '75℃', evidenceIds: [] }], sources: [] };
    },
  };
  const wake = instance => instance.wake(realm, message, worker);
  const outcomes = await Promise.all([wake(jobs), wake(restored)]);
  assert.equal(outcomes.filter(Boolean).length, 1);
  assert.equal(await wake(jobs), false);
  assert.equal(calls, 1);
  const { snapshot } = await site.run(actor, runId);
  assert.equal(snapshot.state, 'Completed');
  assert.equal(snapshot.sequence, '3');
  assert.equal(snapshot.segments[0].text, '75℃');
  assert.equal(await jobs.cancelAnswer(realm, actor, runId, randomUUID()), null);
  assert.deepEqual(await jobs.notifications(realm, actor, async () => false), []);
  const list = () => jobs.notifications(realm, actor, async () => true);
  const [notice] = await list();
  assert.equal(notice.runId, runId);
  assert.equal(notice.unread, true);
  assert.equal(await jobs.acknowledge(realm, randomUUID(), runId), false);
  assert.equal(await jobs.acknowledge(realm, actor, runId), true);
  assert.equal(await restored.acknowledge(realm, actor, runId), true);
  assert.deepEqual((await list()).map(t => t.unread), [false]);
});

test('外发后进程中断，接管只能终止结果未知的原任务，不能再次发送', { skip: !db }, async t => {
  const { site, jobs, ask, realm } = await setup(t);
  const actor = randomUUID();
  const { runId } = await ask(actor);
  const [message] = await jobs.pendingAnswers(realm);
  const worker = {
    clientId: 'qa', targetRevision: 'r6', admit: async ({ actor, taskId }) => ({ actor, taskId }),
    async execute(context) {
      await context.reserveModel();
      throw Error('after-send');
    },
  };
  await assert.rejects(jobs.wake(realm, message, worker), /after-send/);
  assert.equal(await jobs.wake({ ...realm, tenant: 'other' }, message, worker), false);
  assert.equal(await jobs.wake(realm, message, { ...worker, execute: () => assert.fail() }), true);
  const { snapshot } = await site.run(actor, runId);
  assert.equal(snapshot.state, 'Failed');
  assert.equal(snapshot.reason, 'unavailable');
  assert.deepEqual(snapshot.segments, []);
  assert.equal(await jobs.wake(realm, message, worker), false);
});

test('取消与在途解析并发时，旧进程不能外发也不能覆盖取消状态', { skip: !db }, async t => {
  const { site, jobs, ask, realm } = await setup(t);
  const actor = randomUUID();
  const { runId } = await ask(actor);
  const [message] = await jobs.pendingAnswers(realm);
  const worker = {
    clientId: 'qa', targetRevision: 'r6', admit: async ({ actor, taskId }) => ({ actor, taskId }),
    async execute(context) {
      assert.ok(await jobs.cancelAnswer(realm, actor, runId, randomUUID()));
      await assert.rejects(context.reserveModel());
      return 'processing';
    },
  };
  assert.equal(await jobs.wake(realm, message, worker), false);
  assert.equal((await site.run(actor, runId)).snapshot.state, 'Cancelled');
});

test('等待中的会话不能删除，取消后删除会话不会复活原任务或通知', { skip: !db }, async t => {
  const { site, jobs, ask, realm } = await setup(t);
  const actor = randomUUID();
  const { runId, conversationId, submit } = await ask(actor);
  const remove = () => site.remove(actor, conversationId, async item => ({ ...item, version: 3 }));
  assert.equal(await remove(), 'busy');
  assert.ok(await jobs.cancelAnswer(realm, actor, runId, randomUUID()));
  assert.equal(await remove(), true);
  assert.equal(await submit(), null);
  assert.deepEqual(await jobs.notifications(realm, actor, async () => true), []);
  assert.equal((await jobs.pendingAnswers(realm)).length, 0);
});

test('另询任务重启后每次只签发绑定当前条件的 V4，首次交付后历史保留 V4', { skip: !db }, async t => {
  const { site, jobs, ask, realm } = await setup(t);
  const actor = randomUUID();
  const prior = await ask(actor);
  const [source] = (await site.run(actor, prior.runId)).items;
  const item = { fileId: source.fileId, versionId: randomUUID() };
  const { conversationId } = await site.latest(actor, prior.conversationId, randomUUID(), item);
  const question = { requestId: randomUUID(), text: 'E001 上限', intent: 'ask',
    scope: { mode: 'selectedOnly', files: [item] } };
  const { runId } = await jobs.wait(realm, actor, conversationId, question,
    async taskId => ({ taskId, actor, proof: 'protected' }));
  const restore = openFileJobs(db);
  t.after(() => restore.close());
  const message = (await restore.pendingAnswers(realm)).at(-1);
  await restore.wake(realm, message, {
    clientId: 'qa', targetRevision: 'r6', admit: async ({ actor, taskId }) => ({ actor, taskId }),
    async execute({ call, taskId }) {
      for (const kind of ['Check', 'Metadata', 'Content']) {
        await call(kind, item, async ({ callId, requireCurrent }) => {
          const api = 'FileRead.' + kind;
          assert.equal(requireCurrent, true);
          const binding = { actorId: actor, clientId: 'qa',
            target: { application: 'File', api, operation: api, revision: 'r6' },
            call: { taskId, callId, ...item, purpose: 'qa', requireCurrent } };
          assert.equal(await jobs.verify(taskId, binding), true);
          binding.call.requireCurrent = false;
          assert.equal(await jobs.verify(taskId, binding), false);
        });
      }
      return { segments: [{ kind: 'fact', text: '65℃', evidenceIds: [] }], sources: [] };
    },
  });
  assert.equal((await site.run(actor, runId)).requireCurrent, true);
  const visible = () => jobs.notifications(realm, actor, async (_, requireCurrent) => !requireCurrent);
  assert.ok(!(await visible()).some(task => task.runId === runId), '失效的当前版未交付时不提示已完成');
  await site.delivered(randomUUID(), [runId]);
  assert.equal((await site.run(actor, runId)).requireCurrent, true);
  await site.delivered(actor, [runId]);
  assert.equal((await site.run(actor, runId)).requireCurrent, false);
  assert.ok((await visible()).some(task => task.runId === runId));
  assert.equal((await site.run(actor, runId)).items[0].versionId, item.versionId);
});
