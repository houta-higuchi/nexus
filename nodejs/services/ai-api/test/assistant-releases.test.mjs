import assert from 'node:assert/strict';
import test from 'node:test';
import { createAssistantReleases, openReadTasks } from '@nexus/assistant-core';
import { createAdminApp, createAssistantApp } from '@nexus/ai-api';

const assistantId = 'notes';
const draft = { name: '纪要助手', prompt: '请提供写作提纲。', audience: 'all', models: ['auto', 'fast'] };
const change = (action, revision, extra) => ({ assistantId, action, revision, ...extra });

async function start(t, options = {}) {
  const assistants = options.assistants ?? createAssistantReleases();
  const admin = await createAdminApp({
    assistants, async session(sub) {
      const permissions = sub === 'user' ? ['Assistant.Access'] : ['AiAdmin.Access'];
      if (sub === 'manager') permissions.push('AiAdmin.Assistants.Manage');
      return { sub, permissions };
    },
  });
  const chat = await createAssistantApp({
    assistants, ...options, async session(sub) {
      return { sub, permissions: sub === 'tech' ? ['Assistant.Access', 'Assistant.Repair'] : ['Assistant.Access'] };
    },
  });
  for (const app of [admin, chat]) {
    await app.listen(0, '127.0.0.1');
    t.after(() => app.close());
  }
  async function request(app, path, body, sub, status) {
    const response = await fetch(await app.getUrl() + path, {
      method: body ? 'POST' : 'GET', body: JSON.stringify(body),
      headers: { authorization: 'Bearer ' + sub, ...body && { 'content-type': 'application/json' } },
    });
    assert.equal(response.status, status, path);
    return path.endsWith('/events') ? response.text() : response.json();
  }
  return {
    admin: (body, status = 200, sub = 'manager') =>
      request(admin, '/api/ai-admin/assistants', body, sub, status),
    api: (path, body, status = 200, sub = 'tech') => request(chat, '/api/ai/' + path, body, sub, status),
  };
}

test('只有助手管理员可读写配置，草稿在隔离模型测试后才能发布，修改需重测', async t => {
  const { admin } = await start(t);
  const save = change('save', 0, { draft });
  for (const sub of ['user', 'reader']) {
    await admin(undefined, 403, sub);
    for (const body of [save, change('publish', 0), change('rollback', 0, { version: 1 })]) {
      await admin(body, 403, sub);
    }
  }
  await admin({ ...save, actor: 'manager' }, 400);
  await admin({ ...save, draft: { ...draft, models: ['auto', 'other'] } }, 400);
  await admin({ ...save, assistantId: 'repair' }, 400);
  await admin(save);
  await admin(save, 409);
  await admin(change('publish', 1), 409);
  assert.match((await admin(change('test', 1))).preview, /一句话点明结论/);
  await admin(change('save', 2, { draft: { ...draft, prompt: '简明回答。' } }));
  await admin(change('publish', 3), 409);
  assert.match((await admin(change('test', 3))).preview, /合成演示环境/);
  await admin(change('publish', 4));
  const row = (await admin()).find(item => item.assistantId === assistantId);
  assert.equal(row.active, 1);
  assert.equal(row.versions[0].prompt, '简明回答。');
  assert.equal(row.revision, 5);
});

test('会话下一问读取发布与回滚版本，同一 Run 保留原指令，紧急停用拦截已声明工具', async t => {
  const prompts = [];
  let executeCount = 0;
  let release;
  const disabled = Promise.withResolvers();
  const { admin, api } = await start(t, {
    tools: () => [{
      name: 'lookup', description: '合成样本', parameters: { type: 'object', properties: {} },
      async execute() { executeCount++; return 'ok'; },
    }],
    async send(request, _signal, call) {
      call.report({ inputTokens: 1024, outputTokens: 80 });
      prompts.push(request.parts[0].content);
      if (release) {
        const action = release;
        release = undefined;
        await admin(action);
        if (action.action === 'disable') disabled.resolve();
        return [{ id: 'one', name: 'lookup', args: {} }];
      }
      return '先明确会议目标。\n列出待决定的问题，给每项分配时间。\n散会前确认负责人和截止日期。';
    },
  });
  await admin(change('save', 0, { draft }));
  await admin(change('test', 1));
  const create = { requestId: 'new', assistantId };
  await api('conversations', create, 403);
  await admin(change('publish', 2));
  const { conversationId } = await api('conversations', create, 201);
  const path = 'conversations/' + conversationId + '/messages';
  let parentMessageId;
  const message = model => ({
    requestId: crypto.randomUUID(), intent: 'ask', scope: { mode: 'auto' }, text: '样本', model, parentMessageId,
  });
  async function ask(model = 'auto') {
    const { runId } = await api(path, message(model), 202);
    await api('runs/' + runId + '/events');
    const result = await api('runs/' + runId);
    assert.equal(result.state, 'Completed');
    parentMessageId = result.outputMessageId;
  }
  const updated = { ...draft, prompt: '修订二', audience: 'repair', models: ['auto'] };
  await admin(change('save', 3, { draft: updated }));
  await admin(change('test', 4));
  await ask('fast');
  assert.deepEqual(prompts, [draft.prompt]);
  release = change('publish', 5);
  await ask();
  assert.deepEqual(prompts, [draft.prompt, draft.prompt, draft.prompt]);
  assert.equal(executeCount, 1);
  await api(path, message('fast'), 403);
  await api('conversations', create, 403, 'user');
  await ask();
  assert.equal(prompts.at(-1), updated.prompt);
  await admin(change('rollback', 6, { version: 3 }), 409);
  await admin(change('rollback', 6, { version: 1 }));
  await ask('fast');
  assert.equal(prompts.at(-1), draft.prompt);
  const list = await api('assistants', undefined, 200, 'user');
  assert.deepEqual(list.find(row => row.assistantId === assistantId), { assistantId, name: draft.name, models: draft.models });
  release = change('disable', 7);
  const { runId } = await api(path, message(), 202);
  await disabled.promise;
  await api('runs/' + runId + '/events', undefined, 403);
  await api(path, message(), 403);
  await admin(change('rollback', 8, { version: 1 }));
  await api('runs/' + runId + '/events');
  assert.equal((await api('runs/' + runId)).state, 'Failed');
  assert.equal(executeCount, 1);
  assert.equal(prompts.length, 6);
  const row = (await admin()).find(item => item.assistantId === assistantId);
  assert.equal(row.active, 1);
  assert.deepEqual(row.history.slice(-4).map(h => [h.actor, h.revision, h.action, h.active]), [
    ['manager', 6, 'publish', 2], ['manager', 7, 'rollback', 1],
    ['manager', 8, 'disable', null], ['manager', 9, 'rollback', 1],
  ]);
  assert.doesNotMatch(JSON.stringify(row.history), /修订二|写作提纲/);
});

test('等待任务恢复时仍用原助手版本，停用后不再读取', {
  skip: !process.env.ASSISTANT_TEST_DB && '需要隔离 PostgreSQL',
}, async t => {
  const assistants = createAssistantReleases();
  const store = openReadTasks(process.env.ASSISTANT_TEST_DB, assistants);
  t.after(() => store.close());
  await store.migrate();
  const { admin, api } = await start(t, {
    assistants, readTasks: {
      store, visible: async () => true,
      plan: () => [{ fileId: 'A', versionId: 'v1', toolVersion: 'v1', id: 'a', share: 'sample', stage: 'parse' }],
    },
  });
  const save = async (revision, prompt) => {
    await admin(change('save', revision, { draft: { ...draft, prompt } }));
    await admin(change('test', revision + 1));
    await admin(change('publish', revision + 2));
  };
  async function ask() {
    const { conversationId } = await api('conversations', { requestId: crypto.randomUUID(), assistantId }, 201);
    return api('conversations/' + conversationId + '/messages', {
      intent: 'ask', text: '对照', scope: { mode: 'auto' }, requestId: 'q',
    }, 202);
  }
  await save(0, '约束一');
  const first = await ask();
  await save(3, '约束二');
  const reads = [];
  const resumed = [];
  const worker = {
    check: async req => ({ subject: req.userId, allowed: true, remaining: 1, permissions: ['Assistant.Access'] }),
    lookup: async (call, req) => {
      reads.push(req.runId);
      return { status: 'ready', versionId: call.versionId, text: '合成' };
    },
    async resume(task) {
      resumed.push([task.assistantVersion, task.prompt]);
      return '合成样本';
    },
  };
  await store.reconcile(worker, first.runId);
  const done = await api('runs/' + first.runId);
  assert.equal(done.state, 'Completed');
  assert.deepEqual(resumed, [[1, '约束一']]);
  const second = await ask();
  await admin(change('disable', 6));
  await store.reconcile(worker, second.runId);
  await admin(change('rollback', 7, { version: 2 }));
  assert.equal((await api('runs/' + second.runId)).reason, 'revoked');
  assert.deepEqual(reads, [first.runId]);
});
