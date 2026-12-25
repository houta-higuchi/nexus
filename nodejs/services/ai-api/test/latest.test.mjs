import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import test from 'node:test';
import { createAssistantApp, createFileReads } from '@nexus/ai-api';
import { openReadTasks, syntheticLaunches } from '@nexus/assistant-core';
import { createSourceSync, findAlarmLimit, openFileProcessing, textParser } from '@nexus/knowledge-core';

const database = process.env.ASSISTANT_TEST_DB;
const latest = { mode: 'knowledgeBases', knowledgeBaseIds: ['line'], latestFileId: 'manual' };
const fixed = { mode: 'selectedOnly', files: [{ fileId: 'manual', versionId: 'v1' }] };

async function fixture(t) {
  const sub = randomUUID();
  const share = randomUUID();
  const state = { revision: 2, current: 'v2', ready: false, sent: [], revoked: new Set() };
  const grants = (user, id, version) => user === sub && id === 'manual' && !state.revoked.has(version);
  const source = createSourceSync({
    tenant: share, revision: () => state.revision,
    read: async () => ({
      tenant: share, complete: true, revision: state.revision, files: [{
        fileId: 'manual', name: '合成手册', origin: 'file', current: state.current,
        versions: ['v1', state.current], type: 'txt', tags: [], directories: [],
      }],
    }),
    bases: () => ['line', 'history'].map(id => ({
      id, name: id, policy: id === 'line' ? 'current' : { fixed: { manual: 'v1' } },
      include: ['manual'], exclude: [], rules: [],
    })),
    access: { allowsBase: () => true, allowsVersion: (user, _, id, version) => grants(user, id, version) },
  });
  await source.reconcile();
  const launches = syntheticLaunches((user, file) =>
    grants(user, file.fileId, file.versionId) ? '合成手册' : undefined);
  const store = openReadTasks(database);
  const processing = openFileProcessing(database, textParser);
  t.after(async () => { await store.close(); await processing.close(); });
  await store.migrate();
  await processing.migrate();
  const { readTasks, reconcile } = createFileReads({
    source, store, processing, share, launches, find: findAlarmLimit,
    async check(task) {
      if (state.sent.length > 0) state.beforeDelivery?.();
      return { subject: task.userId, allowed: task.userId === sub, remaining: 2 };
    },
    async read(_, file) {
      const old = file.versionId === 'v1';
      if (!old && !state.ready) return;
      return { ...file, title: '手册', type: 'text/plain',
        bytes: Buffer.from(old ? 'E001 上限为 60℃。' : 'E001 上限为 75℃。') };
    },
    async send(request, _, call) {
      const result = JSON.parse(request.parts.find(part => part.kind === 'result').content);
      const evidence = JSON.parse(result.text);
      state.sent.push(evidence.excerpt);
      call.report({ inputTokens: 100, outputTokens: 30 });
      return JSON.stringify([{ kind: 'fact', text: evidence.excerpt, evidenceIds: [evidence.evidenceId] }]);
    },
  });
  const app = await createAssistantApp({
    knowledge: source.directory, readTasks, launches, session: async sub => ({ sub, permissions: ['Assistant.Access'] }),
  });
  t.after(() => app.close());
  await app.listen(0, '127.0.0.1');
  async function request(path, data, status = 200) {
    const response = await fetch(await app.getUrl() + '/api/ai/' + path, {
      method: data ? 'POST' : 'GET', body: JSON.stringify(data),
      headers: { authorization: 'Bearer ' + sub, ...data && { 'content-type': 'application/json' } },
    });
    const body = await response.json();
    assert.equal(response.status, status, path + ' ' + JSON.stringify(body));
    return body;
  }
  async function ask(scope, status = 202) {
    const launchId = scope.files && launches.issue({ sub, source: 'File', target: 'Assistant', files: scope.files });
    const { conversationId } = await request('conversations', { requestId: randomUUID(), assistantId: 'general', launchId }, 201);
    const { runId } = await request('conversations/' + conversationId + '/messages', {
      requestId: 'ask', intent: 'ask', text: scope.files ? 'E001 上限？' : '最新 E001 上限？', scope,
    }, status);
    return 'runs/' + runId;
  }
  return { request, ask, state, reconcile, tasks: () => store.list(sub) };
}

const integration = (name, run) => test(name, { skip: !database && '需要隔离 PostgreSQL' }, async t => run(await fixture(t)));

integration('显式选定 V1 可读，问最新只等 V2，准备后从引用回到 V2', async ({ ask, request, state, reconcile }) => {
  const old = await ask(fixed);
  await reconcile();
  assert.equal((await request(old)).segments[0].text, 'E001 上限为 60℃。');
  const current = await ask(latest);
  await reconcile();
  assert.equal((await request(current)).state, 'WaitingForTask');
  assert.deepEqual(state.sent, ['E001 上限为 60℃。']);
  state.ready = true;
  await reconcile();
  const turn = await request(current);
  assert.equal(turn.segments[0].text, 'E001 上限为 75℃。');
  const ref = await request(current + '/evidence/' + turn.segments[0].evidenceIds[0]);
  assert.deepEqual(ref.source, { fileId: 'manual', versionId: 'v2' });
  await ask({ ...latest, knowledgeBaseIds: ['history'] }, 403);
  state.revoked.add('v1');
  await request(old, undefined, 403);
});

integration('模型返回后交付鉴权期间新增 V3 且通知漏发，不能交付 V2 为最新', async ({
  ask, state, reconcile, tasks, request,
}) => {
  const path = await ask(latest);
  state.ready = true;
  state.beforeDelivery = () => { state.current = 'v3'; state.revision = 3; };
  await reconcile();
  assert.deepEqual(state.sent, ['E001 上限为 75℃。']);
  const [task] = await tasks();
  assert.equal(task.state, 'Failed');
  assert.equal(task.result, undefined);
  await request(path, undefined, 403);
  await reconcile();
  assert.deepEqual(await request('tasks'), []);
});
