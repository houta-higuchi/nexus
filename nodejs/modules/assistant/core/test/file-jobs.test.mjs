import { test } from 'node:test';
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { openFileJobs } from '@nexus/assistant-core';

test('invalid selections cannot submit, even with a current session', async () => {
  const jobs = openFileJobs('postgres://localhost/unused');
  const item = { fileId: randomUUID(), versionId: randomUUID() };
  for (const selection of [[], [item, item], [{ ...item, path: '/' }], [{ ...item, versionId: '' }]]) {
    const denied = await jobs.submit({ runId: randomUUID(), selection }, 'token', async () => assert.fail());
    assert.equal(denied, null);
  }
  await jobs.close();
});

test('recovery, one-call verification, cancellation and result reauthorization survive restart',
  { skip: !process.env.FILE_JOBS_TEST_URL }, async () => {
    const db = process.env.FILE_JOBS_TEST_URL;
    const one = openFileJobs(db);
    const two = openFileJobs(db);
    const actor = randomUUID();
    const item = { fileId: randomUUID(), versionId: randomUUID() };
    const submit = () => one.submit({ runId: randomUUID(), selection: [item] }, 'token',
      async taskId => ({ taskId, actor, proof: 'relation' }));
    const worker = { clientId: 'worker', targetRevision: 'r5',
      admit: async ({ actor, taskId }) => ({ actor, taskId }) };
    try {
      await one.migrate();
      const message = await submit();
      assert.deepEqual(Object.keys(message), ['taskId']);
      const { taskId } = message;
      let body;
      const dispatch = async ({ callId, proof }, version) => {
        assert.equal(proof, 'relation');
        assert.deepEqual(item, version);
        body = { actorId: actor, clientId: 'worker',
          target: { application: 'File', api: 'FileRead.Content', operation: 'FileRead.Content', revision: 'r5' },
          call: { taskId, callId, purpose: 'qa', ...item, requireCurrent: false } };
        assert.equal(await one.verify(taskId, body), true);
        for (const change of [{ actorId: randomUUID() }, { clientId: 'online' },
          { call: { ...body.call, versionId: randomUUID() } }, { target: { ...body.target, application: 'Other' } }])
          assert.equal(await one.verify(taskId, { ...body, ...change }), false);
        assert.equal(await one.cancel(taskId, actor), true);
        assert.equal(await one.verify(taskId, body), false);
        return 'cancelled';
      };
      assert.equal(await two.run(message, { ...worker, process: dispatch }), false);
      assert.equal(await one.run(message, { ...worker, process: async () => assert.fail() }), false);
      const next = await submit();
      assert.equal(await two.run(next, { ...worker, process: async () => null }), false);
      assert.equal(await one.run(next, { ...worker, process: async () => 'ok' }), true);
      assert.equal(await two.result(next.taskId, actor, async () => false), null);
      assert.deepEqual((await two.result(next.taskId, actor, async () => true)).results, ['ok']);
    } finally { await one.close(); await two.close(); }
  });
