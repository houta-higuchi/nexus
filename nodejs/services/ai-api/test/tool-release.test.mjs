import assert from 'node:assert/strict';
import test from 'node:test';
import { createAdminApp } from '@nexus/ai-api';
import { createToolCatalog, deviceQuery, syntheticDevices } from '@nexus/tool-core';

const subject = { tenantId: 'factory', subjectId: 'technician', assistantId: 'repair' };
const grant = { ...subject, maxRisk: 1 };
const bindings = [{ id: 'team', label: '维修组', grants: [grant] }];
const query = { code: 'E001', from: '2026-01-01T00:00:00Z', to: '2026-01-02T00:00:00Z' };
const scope = () => ({ permissions: ['device.read'], resources: ['E001'] });
const context = { ...subject, maxCalls: 2, scope, runId: 'r1' };
const ref = { name: 'device_query', version: '1' };

async function admin(t, catalog) {
  const app = await createAdminApp({
    catalog,
    async session(sub) {
      const permissions = ['AiAdmin.Access', 'AiAdmin.Tools.Read'];
      if (sub === 'manager') permissions.push('AiAdmin.Tools.Manage');
      return { sub, permissions };
    },
  });
  await app.listen(0, '127.0.0.1');
  t.after(() => app.close());
  const url = await app.getUrl() + '/api/ai-admin/tools/releases';
  return async (data, status = 200, sub = 'manager') => {
    const response = await fetch(url, {
      method: data ? 'POST' : 'GET', body: JSON.stringify(data),
      headers: { authorization: 'Bearer ' + sub, 'content-type': 'application/json' },
    });
    const body = await response.json();
    assert.equal(response.status, status, JSON.stringify(body));
    return body;
  };
}

test('受信样本须实际通过，读取者不能管理，审核只接受预设助手和风险范围', async t => {
  const catalog = createToolCatalog(Date.now, { bindings });
  const api = await admin(t, catalog);
  let ok = false;
  const calls = [];
  catalog.deploy(deviceQuery(async (input, invocation) => {
    calls.push(invocation.subjectId);
    if (!ok) throw Error('PRIVATE');
    return syntheticDevices(input, invocation);
  }));
  const probe = { ...ref, action: 'test', revision: 0 };
  await api(probe, 403, 'reader');
  await api({ ...probe, subjectId: 'technician' }, 400);
  await api({ ...probe, action: 'publish' }, 409);
  assert.doesNotMatch(JSON.stringify(await api(probe, 409)), /PRIVATE/);
  assert.equal(calls.length, 1);
  await api({ ...probe, action: 'review', binding: 'team' }, 409);
  ok = true;
  await api(probe);
  assert.equal(calls.length, 2);
  assert.ok(calls.every(id => id !== 'technician'));
  await api({ ...probe, action: 'review', binding: 'other', revision: 1 }, 409);
  await api({ ...probe, action: 'review', binding: 'team', revision: 1 });
  assert.deepEqual(catalog.beginRun(context).discover(), []);
  await api({ ...ref, action: 'publish', revision: 2 });
  assert.equal((await catalog.beginRun(context).invoke(ref, query, 'call')).status, 'success');
  assert.equal(calls.at(-1), 'technician');
  for (const actor of [{ assistantId: 'writer' }, { subjectId: 'visitor' }, { scope: () => null }]) {
    const other = catalog.beginRun({ ...context, ...actor });
    assert.deepEqual(other.discover(), []);
    assert.equal((await other.invoke(ref, query, 'call')).code, 'denied');
  }
});

test('新旧实现共存，变更权限与接口须重新审核，回滚须有过发布且实例健康，按修订审计', async t => {
  const high = { id: 'lab', label: '实验组', grants: [{ ...grant, maxRisk: 2 }] };
  const catalog = createToolCatalog(Date.now, { bindings: [...bindings, high] });
  const api = await admin(t, catalog);
  let v1 = true;
  catalog.deploy(deviceQuery(), () => v1);
  const next = deviceQuery();
  next.definition.version = '2';
  next.definition.permission = 'device.details';
  next.definition.risk = 2;
  next.definition.parameters.properties.serial = { type: 'string' };
  next.definition.parameters.required.push('serial');
  next.sample.input.serial = 'demo';
  catalog.deploy(next);
  const command = (action, revision, version = '1', binding) => ({ ...ref, version, action, revision, binding });
  await api(undefined, 403, 'reader');
  await api(command('test', 0));
  await api(command('review', 1, '1', 'team'));
  await api(command('publish', 2));
  const [old] = catalog.beginRun(context).discover();
  await api(command('test', 3, '2'));
  await api(command('publish', 4, '2'), 409);
  await api(command('review', 4, '2', 'team'), 409);
  await api(command('review', 4, '2', 'lab'));
  await api(command('rollback', 5, '2'), 409);
  assert.equal(JSON.parse(await old.execute(query, 'before')).status, 'success');
  await api(command('publish', 5, '2'));
  assert.equal(JSON.parse(await old.execute(query, 'after')).code, 'denied');
  assert.deepEqual(catalog.beginRun(context).discover(), []);
  const elevated = catalog.beginRun({ ...context, scope: () => ({ ...scope(), permissions: ['device.details'] }) });
  assert.equal(elevated.discover().length, 1);
  await api(command('review', 6, '1', 'team'));
  v1 = false;
  await api(command('rollback', 7), 409);
  assert.equal(elevated.discover().length, 1);
  v1 = true;
  await api(command('rollback', 7));
  assert.equal(catalog.beginRun(context).discover().length, 1);
  await api(command('publish', 5, '2'), 409);
  const entries = await api();
  assert.doesNotMatch(JSON.stringify(entries), /technician|subjectId/);
  assert.deepEqual(entries[0].history.map(item => [item.actor, item.action, item.revision]), [
    ['manager', 'test', 1], ['manager', 'review', 2], ['manager', 'publish', 3],
    ['manager', 'review', 7], ['manager', 'rollback', 8],
  ]);
  assert.equal(entries[1].revision, 8);
});

test('同一维修会话下一问经 Pi 调用新版本，未绑定助手和无权用户不可见', async t => {
  const { catalogToolChat, createAssistantApp } = await import('@nexus/ai-api');
  const catalog = createToolCatalog(Date.now, { bindings });
  const changes = await admin(t, catalog);
  const calls = [];
  for (const version of ['1', '2']) {
    const device = deviceQuery(async (input, invocation) => {
      if (invocation.subjectId !== 'test') calls.push([invocation.subjectId, invocation.version]);
      return syntheticDevices(input, invocation);
    });
    device.definition.version = version;
    catalog.deploy(device);
  }
  const discovered = [];
  const assistant = await createAssistantApp({
    session: async sub => ({ sub, permissions: ['Assistant.Access', 'Assistant.Repair'] }),
    tools: catalogToolChat(catalog, () => ({ tenantId: 'factory', maxCalls: 2, scope })),
    async send(request, _signal, call) {
      call.report({ inputTokens: 1500, outputTokens: 80 });
      if (request.parts.at(-1).kind === 'user') {
        const tools = JSON.parse(request.parts.find(part => part.kind === 'tools')?.content ?? '[]');
        discovered.push(tools.map(tool => tool.name));
        if (tools.length) return [{ id: 'query', name: 'device_query', args: query }];
      }
      return '先明确会议目标。\n列出待决定的问题，给每项分配时间。\n散会前确认负责人和截止日期。';
    },
  });
  t.after(() => assistant.close());
  await assistant.listen(0, '127.0.0.1');
  const url = await assistant.getUrl();
  async function conversation(sub, assistantId) {
    const api = async (path, body) => {
      const response = await fetch(url + '/api/ai/' + path, {
        headers: { authorization: 'Bearer ' + sub, ...body && { 'content-type': 'application/json' } },
        method: body ? 'POST' : 'GET', body: JSON.stringify(body),
      });
      assert.ok(response.ok, String(response.status));
      return response;
    };
    const { conversationId } = await (await api('conversations', { requestId: assistantId, assistantId })).json();
    let parentMessageId;
    return async () => {
      const { runId } = await (await api('conversations/' + conversationId + '/messages', {
        text: '查询 E001', requestId: crypto.randomUUID(), parentMessageId, scope: { mode: 'auto' }, intent: 'ask',
      })).json();
      await (await api('runs/' + runId + '/events')).text();
      const result = await (await api('runs/' + runId)).json();
      assert.equal(result.state, 'Completed');
      if (discovered.at(-1).length) {
        assert.match(result.segments[0].text, /E001.*实测[\s\S]*75℃/);
        assert.doesNotMatch(result.segments[0].text, /会议/);
      }
      parentMessageId = result.outputMessageId;
    };
  }
  const ask = await conversation('technician', 'repair');
  await ask();
  let revision = 0;
  for (const version of ['1', '2']) {
    await changes({ ...ref, version, action: 'test', revision: revision++ });
    await changes({ ...ref, version, action: 'review', binding: 'team', revision: revision++ });
    await changes({ ...ref, version, action: 'publish', revision: revision++ });
    await ask();
  }
  await (await conversation('visitor', 'repair'))();
  await (await conversation('technician', 'writer'))();
  await changes({ ...ref, version: '2', action: 'disable', revision });
  await ask();
  assert.deepEqual(discovered, [[], ['device_query'], ['device_query'], [], [], []]);
  assert.deepEqual(calls, [['technician', '1'], ['technician', '2']]);
});

test('目录查询完成到下一轮发送之间撤销具体设备时隐藏结果，即使仍能发现工具', async t => {
  const { catalogToolChat, createAssistantApp } = await import('@nexus/ai-api');
  let resources = ['E001', 'E002'];
  const catalog = createToolCatalog();
  catalog.deploy(deviceQuery(async (...args) => {
    const result = await syntheticDevices(...args);
    resources = ['E002'];
    return result;
  }));
  catalog.configure(ref, [grant]);
  const sent = [];
  const app = await createAssistantApp({
    session: async sub => ({ sub, permissions: ['Assistant.Access', 'Assistant.Repair'] }),
    tools: catalogToolChat(catalog, () => ({ ...context, scope: () => ({ ...scope(), resources }) })),
    async send(request) {
      sent.push(request.parts);
      if (sent.length === 1) return [{ id: 'read', name: ref.name, args: query }];
      return '[]';
    },
  });
  t.after(() => app.close());
  await app.listen(0, '127.0.0.1');
  const api = async (path, body) => fetch(await app.getUrl() + '/api/ai/' + path, {
    headers: { authorization: 'Bearer technician', ...body && { 'content-type': 'application/json' } },
    method: body ? 'POST' : 'GET', body: JSON.stringify(body),
  });
  const { conversationId } = await (await api('conversations', { requestId: 'c', assistantId: 'repair' })).json();
  const { runId } = await (await api('conversations/' + conversationId + '/messages', {
    requestId: 'q', text: '查询 E001', intent: 'ask', scope: { mode: 'auto' },
  })).json();
  const events = await (await api('runs/' + runId + '/events')).text();
  assert.equal(sent.length, 1);
  assert.doesNotMatch(events, /75℃/);
});
