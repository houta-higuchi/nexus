import assert from 'node:assert/strict';
import test from 'node:test';
import { knowledge } from './knowledge-demo.mjs';
import { createModelSession } from '@nexus/model-core';
import { createAdminApp, createAssistantApp, createManagedModels } from '@nexus/ai-api';

async function setup(t, options = {}) {
  const models = createManagedModels(options.probe);
  const admin = await createAdminApp({
    models, async session(sub) {
      const permissions = sub === 'user' ? ['Assistant.Access'] : ['AiAdmin.Access'];
      if (sub === 'admin') permissions.push('AiAdmin.Models.Manage');
      return { sub, permissions };
    },
  });
  const chat = await createAssistantApp({
    models, send: options.send, tools: options.tools, knowledge: options.knowledge, retrieval: options.retrieval,
    async session(sub) { return { sub, permissions: ['Assistant.Access'] }; },
  });
  for (const app of [admin, chat]) {
    await app.listen(0, '127.0.0.1');
    t.after(() => app.close());
  }
  async function request(app, path, body, status, sub) {
    const response = await fetch(await app.getUrl() + path, {
      method: body ? 'POST' : 'GET', body: JSON.stringify(body),
      headers: { authorization: 'Bearer ' + sub, ...body && { 'content-type': 'application/json' } },
    });
    const result = await response.text();
    assert.equal(response.status, status, path + ' ' + result.slice(0, 150));
    assert.doesNotMatch(result, /SECRET|apiKey|credential/i);
    return path.endsWith('/events') ? result : JSON.parse(result);
  }
  const manage = (body, status = 200, sub = 'admin') =>
    request(admin, '/api/ai-admin/models', body, status, sub);
  const api = (path, body, status = 200) => request(chat, '/api/ai/' + path, body, status, 'lin');
  async function ask(model, status = 202) {
    const { conversationId } = await api('conversations', { requestId: crypto.randomUUID(), assistantId: 'writer' }, 201);
    const { runId } = await api('conversations/' + conversationId + '/messages', {
      intent: 'ask', text: '会议', scope: { mode: 'auto' }, requestId: 'q', model,
    }, status);
    if (runId) return api('runs/' + runId + '/events');
  }
  return { manage, api, ask, models };
}

test('模型配置只允许管理员操作，逐用途测试主备，失败、未测、过期或携带密钥不能发布', async t => {
  const calls = [];
  let healthy = false;
  const { manage } = await setup(t, {
    async probe(request) {
      calls.push([request.deployment, request.purpose]);
      if (!healthy && request.deployment === 'sample-pro') throw Error('SECRET');
      return true;
    },
  });
  const { config } = await manage();
  const save = { action: 'save', revision: 0, config };
  for (const sub of ['reader', 'user']) {
    await manage(undefined, 403, sub);
    for (const action of ['save', 'test', 'publish', 'rollback', 'disable']) await manage({ ...save, action }, 403, sub);
  }
  await manage({ ...save, config: { ...config, apiKey: 'SECRET' } }, 400);
  config.routes.push({ purpose: 'summary', selection: 'auto', deployments: ['sample-pro'], priority: 'index' });
  await manage(save);
  await manage(save, 409);
  await manage({ action: 'publish', revision: 1 }, 409);
  await manage({ action: 'test', revision: 1 }, 409);
  assert.equal((await manage()).tested, false);
  healthy = true;
  await manage({ action: 'test', revision: 1 });
  assert.ok(calls.some(([id, purpose]) => id === 'sample-pro' && purpose === 'summary'));
  await manage({ action: 'publish', revision: 2 });
  const { history, active } = await manage();
  assert.equal(active, 2);
  assert.deepEqual(history.map(h => [h.action, h.actor]), [['save', 'admin'], ['test', 'admin'], ['publish', 'admin']]);
});

async function publish(manage, config, revision) {
  await manage({ action: 'save', revision, config });
  await manage({ action: 'test', revision: revision + 1 });
  await manage({ action: 'publish', revision: revision + 2 });
}

const reply = '先明确会议目标。\n列出待决定的问题，给每项分配时间。\n散会前确认负责人和截止日期。';

test('目录和实际受限调用只使用获准模型，停用立即限制同一 Run 且不会降级到外部服务', async t => {
  const sent = [];
  let disable = false;
  const { manage, api, ask } = await setup(t, {
    tools: () => [{ name: 'lookup', description: '样本', parameters: { type: 'object', properties: {} },
      async execute() { return 'ok'; } }],
    async send(request, signal, call) {
      call.report({ inputTokens: 100, outputTokens: 5 });
      sent.push([request.revision, request.deployment]);
      if (disable) {
        await manage({ action: 'disable', revision: 3, deployment: 'sample-pro' });
        return [{ id: 'one', name: 'lookup', args: {} }];
      }
      return reply;
    },
  });
  const writer = async () => (await api('assistants')).find(item => item.assistantId === 'writer');
  const { config } = await manage();
  config.routes[0].deployments = ['sample-pro', 'public'];
  config.routes = config.routes.filter(route => route.selection !== 'fast');
  await publish(manage, config, 0);
  assert.deepEqual((await writer()).models, ['auto', 'deep', { model: 'sample-pro' }]);
  await ask('fast', 403);
  await ask({ model: 'sample-pro' });
  disable = true;
  assert.match(await ask('auto'), /没有获准|模型不可用/);
  assert.deepEqual(sent, [['models-2', 'sample-pro'], ['models-2', 'sample-pro']]);
  assert.equal(await writer(), undefined);
  await ask('auto', 403);
  const { history } = await manage();
  assert.equal(history.at(-1).deployment, 'sample-pro');
});

test('共享资源池限制并发与累计额度，价格在发布时切换，回滚保留历史计量', async t => {
  const gate = Promise.withResolvers();
  const entered = Promise.withResolvers();
  let sends = 0;
  const { manage, ask } = await setup(t, {
    async send(request, signal, call) {
      sends++;
      if (sends === 1) {
        entered.resolve();
        await gate.promise;
      }
      call.report({ inputTokens: 100, outputTokens: 10 });
      return reply;
    },
  });
  const { config } = await manage();
  config.pools[0].concurrency = 1;
  config.pools[0].tokens = 32110;
  config.deployments[0].inputMicros = 5;
  config.deployments[0].outputMicros = 7;
  await publish(manage, config, 0);
  const first = ask('fast');
  await entered.promise;
  const second = ask('deep');
  try {
    assert.match(await second, /已达到模型调用限额/);
    assert.equal(sends, 1);
  } finally { gate.resolve(); }
  await first;
  await ask('fast');
  assert.match(await ask('fast'), /已达到模型调用限额/);
  const before = (await manage()).usage;
  assert.deepEqual(before.map(x => [x.revision, x.pool, x.price.revision, x.costSource, x.costMicros]), [
    ['models-2', 'shared', 'price-2', 'estimated', 570],
    ['models-2', 'shared', 'price-2', 'estimated', 570],
  ]);
  await manage({ action: 'rollback', version: 1, revision: 3 });
  await ask('fast');
  const { active, usage } = await manage();
  assert.equal(active, 1);
  assert.deepEqual(usage.slice(0, 2), before);
  assert.equal(usage[2].price.revision, 'price-1');
  assert.equal(usage[2].costMicros, 120);
  assert.equal(sends, 3);
});

test('跨用途共享并发位，交互先于回填，摘要可切换到获准的备用部署', async t => {
  const { manage, models } = await setup(t);
  const { config } = await manage();
  config.pools[0].concurrency = 1;
  config.routes.push({ purpose: 'summary', selection: 'auto', deployments: ['sample-fast', 'sample-pro'], priority: 'backfill' });
  await publish(manage, config, 0);
  const gate = Promise.withResolvers();
  const order = [];
  const invoke = (purpose, selection, name) => {
    const binding = models.bind(purpose, selection);
    return createModelSession({
      ...binding, purpose, selection, notify() {},
      metering: { ledger: models.ledger, userId: 'lin', runId: name, reserveTokens: 100, priority: binding.priority },
      async send(request, signal, call) {
        order.push([name, request.deployment]);
        if (name === 'first') await gate.promise;
        call.report({ inputTokens: 10, outputTokens: 1 });
      },
    }).invoke({ parts: [{ kind: 'user', content: '样本', level: 'Restricted' }] });
  };
  const first = invoke('inference', 'deep', 'first');
  const low = invoke('summary', 'auto', 'low');
  const high = invoke('inference', 'fast', 'high');
  assert.deepEqual(order, [['first', 'sample-pro']]);
  gate.resolve();
  await Promise.all([first, low, high]);
  assert.deepEqual(order, [['first', 'sample-pro'], ['high', 'sample-fast'], ['low', 'sample-fast']]);
  await manage({ action: 'disable', revision: 3, deployment: 'sample-fast' });
  await invoke('summary', 'auto', 'last');
  assert.deepEqual(order.at(-1), ['last', 'sample-pro']);
});

test('知识检索的向量化与重排遵守发布路由、停用与检索授权', async t => {
  const sent = [];
  const adapter = {
    revision: 'legacy', selection: 'auto', notify() {}, authorized: () => true,
    routes: [], deployments: [],
    async send(request, signal, call) {
      sent.push([request.purpose, request.deployment]);
      call.report({ inputTokens: 2, outputTokens: 1 });
      return [1];
    },
  };
  const { manage, api } = await setup(t, {
    knowledge,
    retrieval: () => ({
      index: { async search({ embedding, rerank, signal }) {
        const parts = [{ kind: 'user', content: '合成', level: 'Restricted' }];
        await embedding.invoke({ parts, indexSpace: 'sample-v1' }, signal);
        await rerank.invoke({ parts }, signal);
        return { hits: [], context: [] };
      } },
      embedding: adapter, rerank: adapter,
    }),
  });
  const { config } = await manage();
  for (const purpose of ['vision', 'ocr']) {
    config.routes.push({ purpose, selection: 'auto', deployments: ['media'], priority: 'analysis' });
  }
  for (const purpose of ['embedding', 'rerank']) {
    config.routes.push({ purpose, selection: 'auto', deployments: ['search'], priority: 'index' });
  }
  await publish(manage, config, 0);
  async function ask() {
    const { conversationId } = await api('conversations', { assistantId: 'general', requestId: crypto.randomUUID() }, 201);
    const { runId } = await api('conversations/' + conversationId + '/messages', {
      requestId: 'ask', intent: 'ask', scope: { mode: 'knowledgeBases', knowledgeBaseIds: ['manuals'] }, text: '温度',
    }, 202);
    await api('runs/' + runId + '/events');
  }
  await ask();
  assert.deepEqual(sent, [['embedding', 'search'], ['rerank', 'search']]);
  await manage({ action: 'disable', revision: 3, deployment: 'search' });
  await ask();
  assert.equal(sent.length, 2);
});

test('紧急停用优先于能力测试和配置回滚，重新启用须单独授权', async t => {
  const probes = [];
  const { manage, api } = await setup(t, { async probe(request) { probes.push(request.deployment); return true; } });
  const { config } = await manage();
  await publish(manage, config, 0);
  probes.length = 0;
  await manage({ action: 'disable', deployment: 'sample-fast', revision: 3 });
  await manage({ action: 'rollback', version: 1, revision: 4 });
  await manage({ action: 'save', revision: 5, config });
  await manage({ action: 'test', revision: 6 }, 409);
  assert.deepEqual(probes, []);
  const general = async () => (await api('assistants')).find(row => row.assistantId === 'general').models;
  assert.deepEqual(await general(), ['auto']);
  const enable = { action: 'enable', deployment: 'sample-fast', revision: 6 };
  await manage(enable, 403, 'reader');
  await manage(enable);
  assert.deepEqual(await general(), ['auto', 'fast']);
});

test('深度模型按 UTF-8 输入和可接受的最大输出预留，超额不出站', async t => {
  let calls = 0;
  const { manage, api } = await setup(t, { async send() { calls++; return reply; } });
  const { config } = await manage();
  config.pools[0].tokens = 32000;
  await publish(manage, config, 0);
  const { conversationId } = await api('conversations', { requestId: 'c', assistantId: 'writer' }, 201);
  const { runId } = await api('conversations/' + conversationId + '/messages', {
    intent: 'ask', text: '会'.repeat(7900), scope: { mode: 'auto' }, requestId: 'q', model: 'deep',
  }, 202);
  assert.match(await api('runs/' + runId + '/events'), /已达到模型调用限额/);
  assert.equal(calls, 0);
});
