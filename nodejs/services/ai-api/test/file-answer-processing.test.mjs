import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import test from 'node:test';
import { fileAnswerResource } from '@nexus/ai-api';
import { createRetrievalIndex, migrateRetrieval, openFileProcessing, parseText, textParser } from '@nexus/knowledge-core';
import postgres from 'postgres';

const db = process.env.FILE_WAIT_VECTOR_TEST_URL;

test('按需处理只在受信范围内复用，企业索引及全局检索没有增加候选', { skip: !db }, async t => {
  const tenant = randomUUID(), peer = randomUUID(), actor = randomUUID();
  const file = { fileId: randomUUID(), versionId: randomUUID() };
  const other = { fileId: randomUUID(), versionId: randomUUID() };
  const processing = openFileProcessing(db, textParser);
  const sql = postgres(db, { onnotice() {} });
  const store = { query: async (query, params) => ({ rows: await sql.unsafe(query, params) }) };
  t.after(async () => { await sql.end(); await processing.close(); });
  await processing.migrate();
  await migrateRetrieval(store);
  const index = createRetrievalIndex(store, { tenantId: tenant, generation: 'one', indexSpace: 'global', dimensions: 2 });
  const embedding = { invoke: async () => [1, 0] };
  await index.add(parseText({ ...other, title: '其他' }, 'E001 上限为 65℃。'), ['1'], embedding);
  const search = async () => (await index.search({ text: 'E001', versions: () => [file, other], embedding })).hits
    .map(x => x.versionId);
  assert.deepEqual(await search(), [other.versionId]);
  const read = async () => ({ ...file, title: '手册', type: 'text/plain', bytes: Buffer.from('E001 上限为 75℃。') });
  const scope = () => 'approved';
  const own = fileAnswerResource(tenant, actor, file, scope);
  const signal = AbortSignal.timeout(10000);
  assert.equal((await processing.process(own, read, signal)).status, 'ready');
  const shared = fileAnswerResource(tenant, peer, file, scope);
  assert.equal((await processing.process(shared, () => assert.fail('不能重复读原文'), signal)).status, 'ready');
  assert.equal((await processing.get(shared)).lines[0], 'E001 上限为 75℃。');
  for (const denied of [fileAnswerResource('other', actor, file, scope),
    fileAnswerResource(tenant, actor, file, () => 'private'), fileAnswerResource(tenant, actor, file)])
    assert.equal(await processing.get(denied), undefined);
  await processing.process(fileAnswerResource(tenant, actor, file), read, signal);
  assert.equal(await processing.get(fileAnswerResource(tenant, peer, file)), undefined);
  assert.deepEqual(await search(), [other.versionId]);
});

test('同版产物回收后重新分析重新排队，恢复不改变原分支', { skip: !db }, async t => {
  const { openFileJobs, openFileLaunches, submitFileQuestion } = await import('@nexus/assistant-core');
  const realm = { tenant: randomUUID(), assistantId: 'manual' };
  const actor = randomUUID(), item = { fileId: randomUUID(), versionId: randomUUID() };
  const original = { intent: 'ask', text: 'E001 上限', scope: { mode: 'selectedOnly', files: [item] }, requestId: randomUUID() };
  const metadata = async file => ({ ...file, fileName: '手册', type: 'text/plain', version: 3 });
  const site = openFileLaunches(db, realm), jobs = openFileJobs(db), processing = openFileProcessing(db, textParser);
  t.after(async () => { await jobs.close(); await site.close(); await processing.close(); });
  await site.migrate();
  await jobs.migrate();
  await processing.migrate();
  const binding = await site.issue(actor, { requestId: randomUUID(), assistantId: 'manual', items: [item] });
  const { conversationId } = await site.redeem(actor, binding.launchId, false, metadata);
  const resource = fileAnswerResource(realm.tenant, actor, item);
  let reads = 0;
  const process = () => processing.process(resource, async () => {
    reads++;
    return { ...item, title: '手册', type: 'text/plain', bytes: Buffer.from('E001 上限为 75℃。') };
  }, AbortSignal.timeout(5000));
  await process();
  const first = await site.answer(actor, conversationId, original, async () => ({ sources: [], segments: [] }));
  const view = await site.read(actor, conversationId, metadata);
  const body = { intent: 'reanalyze', parentMessageId: view.turns[0].outputMessageId, requestId: randomUUID() };
  await processing.forget(resource);
  const run = await submitFileQuestion(body, view, {
    check: async () => {}, ready: async () => !!await processing.get(resource), supported: () => true,
    wait: question => jobs.wait(realm, actor, conversationId, question, async taskId => ({ taskId, actor, proof: 'protected' })),
    answer: assert.fail, original: assert.fail,
  });
  assert.equal((await site.run(actor, run.runId)).snapshot.state, 'WaitingForTask');
  const [message] = await jobs.pendingAnswers(realm);
  assert.equal(await jobs.wake(realm, message, { admit: async relation => relation, async execute({ question }) {
    assert.equal(question.derivedFrom, first.runId);
    assert.deepEqual(question.scope, original.scope);
    assert.equal((await process()).status, 'ready');
    return { sources: [], segments: [] };
  } }), true);
  const { turns } = await site.read(actor, conversationId, metadata);
  assert.deepEqual(turns[0], view.turns[0]);
  assert.equal(turns[1].state, 'Completed');
  assert.equal(turns[1].inputMessageId, first.inputMessageId);
  assert.equal(reads, 2);
});

test('执行器凭据失效时保留待办，依赖故障与用户撤权分开收尾', { skip: !db }, async t => {
  const { openFileJobs, openFileLaunches } = await import('@nexus/assistant-core');
  const { fileAnswerWorker } = await import('@nexus/ai-api');
  const realm = { tenant: randomUUID(), assistantId: 'manual' };
  const actor = randomUUID(), item = { fileId: randomUUID(), versionId: randomUUID() };
  const jobs = openFileJobs(db), site = openFileLaunches(db, realm);
  t.after(async () => { await site.close(); await jobs.close(); });
  await site.migrate();
  await jobs.migrate();
  const issued = await site.issue(actor, { requestId: randomUUID(), assistantId: 'manual', items: [item] });
  const { conversationId } = await site.redeem(actor, issued.launchId, false, async v => ({ ...v, version: 3 }));
  const config = {
    authority: 'https://iam.test', file: 'https://file.test', issuer: 'https://sso.test',
    worker: 'a'.repeat(32), data: 'b'.repeat(32), sourceRevision: 'r1', targetRevision: 'r2',
    issue: { credential: 'c'.repeat(32), clientId: 'worker', secret: 'fixture' },
  };
  for (const [status, code, reason] of [[401, 'Caller', 'unavailable'], [409, 'Revision', 'unavailable'],
    [401, 'Subject', 'revoked'], [403, 'Operation', 'revoked']]) {
    const { runId } = await jobs.wait(realm, actor, conversationId, {
      intent: 'ask', requestId: randomUUID(), text: 'E001 上限', scope: { mode: 'selectedOnly', files: [item] },
    }, async taskId => ({ taskId, actor, proof: 'protected' }));
    const [message] = await jobs.pendingAnswers(realm);
    let retry = false;
    const worker = fileAnswerWorker(jobs, realm, config, {}, async request => {
      if (new URL(request.url).pathname === '/authorization/v1/decisions') {
        if (!retry) return Response.json({ code: 'Caller', correlationId: 'test' }, { status: 401 });
        assert.equal(request.headers.get('x-nexus-subject-proof'), 'protected');
        return Response.json({ schemaVersion: '1.0', stage: 'task', api: 'FileQa.Run', operation: 'FileQa.Run',
          revision: 'r1', decisionId: 'd', snapshot: 's', plans: [] },
        { headers: { 'X-Nexus-Task-Id': message.taskId, 'X-Nexus-Task-Actor': actor } });
      }
      return Response.json({ code, correlationId: 'test' }, { status });
    });
    await assert.rejects(worker.wake(message), /IAM unavailable/);
    assert.equal((await site.run(actor, runId)).snapshot.state, 'WaitingForTask');
    assert.deepEqual((await worker.pending()).map(m => m.taskId), [message.taskId]);
    retry = true;
    assert.equal(await worker.wake(message), true);
    assert.equal((await site.run(actor, runId)).snapshot.reason, reason);
  }
});
