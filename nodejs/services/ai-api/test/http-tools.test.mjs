import assert from 'node:assert/strict';
import test from 'node:test';
import { catalogToolChat, createAdminApp, createAssistantApp } from '@nexus/ai-api';
import { createToolCatalog } from '@nexus/tool-core';
import { httpDevice } from './http-device.mjs';

const subject = { tenantId: 'plant', subjectId: 'lin', assistantId: 'repair' };
const bindings = [{ id: 'team', label: '维修组', grants: [{ ...subject, maxRisk: 1 }] }];
const ref = { name: 'http_readings', version: '1' };
const context = {
  ...subject, maxCalls: 20, runId: 'run',
  scope: () => ({ permissions: ['device.read', 'other'], resources: ['E001', 'E002'] }),
};
async function fixture(t, configure = () => {}) {
  const device = await httpDevice();
  t.after(device.close);
  const catalog = createToolCatalog(Date.now, { bindings });
  const httpServices = [device.service];
  configure(httpServices);
  const admin = await createAdminApp({
    catalog, httpServices,
    async session(sub) {
      const permissions = ['AiAdmin.Access', 'AiAdmin.Tools.Read'];
      if (sub === 'manager') permissions.push('AiAdmin.Tools.Manage');
      return { sub, permissions };
    },
  });
  t.after(() => admin.close());
  await admin.listen(0, '127.0.0.1');
  const api = async (path, data, status = 200, sub = 'manager') => {
    const res = await fetch(await admin.getUrl() + '/api/ai-admin/tools' + path, {
      headers: { authorization: 'Bearer ' + sub, 'content-type': 'application/json' },
      method: data ? 'POST' : 'GET', body: JSON.stringify(data),
    });
    const result = await res.json();
    assert.equal(res.status, status, JSON.stringify(result));
    return result;
  };
  return { api, device, catalog };
}

test('管理端按部署白名单读取 OpenAPI，只列出指定 GET，缺省关闭服务', async t => {
  const { api, device } = await fixture(t);
  await api('/http', undefined, 403, 'reader');
  await api('/http/factory', undefined, 403, 'reader');
  assert.deepEqual(await api('/http'), ['factory']);
  await api('/http/other', undefined, 400);
  const [item, ...extra] = await api('/http/factory');
  assert.deepEqual(extra, []);
  assert.equal(item.operationId, 'readings');
  assert.deepEqual(item.fields, ['temperature', 'unit']);
  assert.deepEqual(item.credentials, ['reader']);
  assert.equal(item.resource, 'deviceId');
  assert.equal(item.limit, 'count');
  assert.equal(item.maximum, 10);
  assert.doesNotMatch(JSON.stringify(item), /127\.0|PRIVATE|note|untrusted/);
  device.specStatus = 302;
  await api('/http/factory', undefined, 503);
  assert.deepEqual(device.requests, []);
  const closed = await fixture(t, list => list.pop());
  assert.deepEqual(await closed.api('/http'), []);
  await closed.api('/http/factory', undefined, 400);
});

const input = { code: 'E001' };
async function selection(api) {
  const [{ schema }] = await api('/http/factory');
  return { version: '1', schema, operationId: 'readings', credential: 'reader', fields: ['temperature'], count: 3 };
}
async function publish(api) {
  await api('/http/factory', await selection(api));
  await api('/releases', { ...ref, action: 'test', revision: 0 });
  await api('/releases', { ...ref, action: 'review', binding: 'team', revision: 1 });
  await api('/releases', { ...ref, action: 'publish', revision: 2 });
}

test('选择单个操作并锁定默认参数、凭据引用和投影，测试授权后才允许会话访问', async t => {
  const { api, catalog, device } = await fixture(t);
  const draft = await selection(api);
  const path = '/http/factory';
  await api(path, draft, 403, 'reader');
  for (const patch of [
    { operationId: 'write' }, { operationId: 'other' }, { count: 11 }, { credential: 'admin' },
    { fields: [] }, { fields: ['note'] }, { url: '/other' }, { redirect: true }, { method: 'POST' },
  ]) await api(path, { ...draft, ...patch }, 400);
  assert.deepEqual(await api(''), []);
  assert.deepEqual(await api(path, draft), ref);
  assert.equal((await api(''))[0].availability, 'pending');
  assert.deepEqual(catalog.beginRun(context).discover(), []);
  await api('/releases', { ...ref, action: 'publish', revision: 0 }, 409);
  await api('/releases', { ...ref, action: 'test', revision: 0 });
  assert.deepEqual(device.requests, [{ method: 'GET', url: '/measurements?deviceId=E001&count=3', auth: 'Bearer synthetic-test-E001' }]);
  await api('/releases', { ...ref, action: 'review', revision: 1, binding: 'team' });
  await api('/releases', { ...ref, action: 'publish', revision: 2 });
  await api(path, { ...draft, fields: ['unit'] }, 409);
  const observed = [];
  const assistant = await createAssistantApp({
    session: async sub => ({ sub, permissions: ['Assistant.Access', 'Assistant.Repair'] }),
    tools: catalogToolChat(catalog, () => context),
    async send(request, _, call) {
      call.report({ inputTokens: 1600, outputTokens: 100 });
      observed.push(request.parts);
      if (observed.length === 1) return [{ id: 'read', name: ref.name, args: input }];
      return '先明确会议目标。\n列出待决定的问题，给每项分配时间。\n散会前确认负责人和截止日期。';
    },
  });
  t.after(() => assistant.close());
  await assistant.listen(0, '127.0.0.1');
  async function chat(route, data) {
    const response = await fetch(await assistant.getUrl() + '/api/ai/' + route, {
      headers: { authorization: 'Bearer lin', ...data && { 'content-type': 'application/json' } },
      method: data ? 'POST' : 'GET', body: JSON.stringify(data),
    });
    assert.ok(response.ok);
    return response;
  }
  const { conversationId } = await (await chat('conversations', { requestId: 'create', assistantId: 'repair' })).json();
  const { runId } = await (await chat('conversations/' + conversationId + '/messages', {
    requestId: 'query', text: '设备 E001 最新读数', intent: 'ask', scope: { mode: 'auto' },
  })).json();
  await (await chat('runs/' + runId + '/events')).text();
  const snapshot = await (await chat('runs/' + runId)).json();
  assert.equal(snapshot.state, 'Completed');
  assert.match(JSON.stringify(snapshot.segments), /factory.*readings.*E001.*temperature.*73/);
  assert.doesNotMatch(JSON.stringify(snapshot.segments), /会议|PRIVATE|unit|reader|127\.0|Bearer|deviceId/);
  assert.deepEqual(device.credentials[1], {
    ...subject, resource: 'E001', operationId: 'readings', credential: 'reader', permission: 'device.read',
  });
  assert.deepEqual(device.requests[1], { method: 'GET', url: '/measurements?deviceId=E001&count=3', auth: 'Bearer synthetic-lin-E001' });
  const tools = JSON.parse(observed[0].find(part => part.kind === 'tools').content);
  assert.deepEqual(tools.map(tool => tool.name), ['http_readings']);
  const result = JSON.parse(JSON.parse(observed[1].find(part => part.kind === 'result').content).text);
  assert.deepEqual(result.data, { source: { service: 'factory', operation: 'readings', version: '1', code: 'E001' }, items: [{ temperature: 73 }] });
  assert.doesNotMatch(JSON.stringify(observed), /PRIVATE|unit|reader|127\.0|Bearer|deviceId/);
});

test('执行复核资源，拒绝覆盖目标、凭据、重定向与固定分页，严格检查标量投影和不完整结果', async t => {
  const { api, device, catalog } = await fixture(t);
  await publish(api);
  const [tool] = catalog.beginRun(context).discover();
  const invoke = async (args = input) => JSON.parse(await tool.execute(args, crypto.randomUUID()));
  for (const patch of [
    { url: '/other' }, { authorization: 'x' }, { redirect: true }, { count: 5 }, { code: '../other' },
  ]) assert.equal((await invoke({ ...input, ...patch })).code, 'invalid_input');
  assert.equal((await invoke({ code: 'E003' })).code, 'denied');
  assert.equal(device.credentials.length, 1);
  device.token = null;
  assert.equal((await invoke()).code, 'denied');
  assert.equal(device.requests.length, 1);
  device.token = 'synthetic';
  device.status = 307;
  assert.equal((await invoke()).code, 'unavailable');
  assert.equal(device.requests.length, 2);
  device.status = 403;
  assert.equal((await invoke()).code, 'denied');
  device.status = 200;
  const good = device.reply;
  for (const patch of [
    { device: 'E002' }, { items: new Array(4).fill({ temperature: 1 }) },
    { items: [{ temperature: { note: 'PRIVATE' } }] }, { items: [{}] }, { padding: 'x'.repeat(65536) },
  ]) {
    device.reply = { ...good, ...patch };
    assert.equal((await invoke()).code, 'invalid_output');
  }
  device.reply = { ...good, items: [] };
  assert.equal((await invoke()).status, 'success');
  device.status = 206;
  device.reply = { ...good, coverage: { expected: 3, failed: 1, excluded: 1, missing: [2], note: 'PRIVATE' } };
  const partial = await invoke();
  assert.equal(partial.status, 'partial');
  assert.deepEqual(partial.coverage, { expected: 3, succeeded: 1, failed: 1, excluded: 1, missing: ['2'] });
  assert.doesNotMatch(JSON.stringify(partial), /PRIVATE/);
  device.reply.coverage.missing = ['PRIVATE'];
  assert.equal((await invoke()).code, 'invalid_output');
  device.hang = true;
  assert.equal((await invoke()).code, 'timeout');
  await api('/releases', { ...ref, action: 'disable', revision: 3 });
  assert.equal((await invoke()).code, 'denied');
});

test('上游变化只提示版本差异，旧页面无法导入，现有发布继续沿用原投影', async t => {
  const { api, device, catalog } = await fixture(t);
  const old = await selection(api);
  await publish(api);
  device.fields.serial = { type: 'string' };
  device.reply.items[0].serial = 'PRIVATE';
  const path = '/http/factory';
  const [preview] = await api(path);
  assert.deepEqual(preview.changedVersions, ['1']);
  assert.deepEqual(preview.fields, ['temperature', 'unit']);
  await api(path, { ...old, version: '2' }, 409);
  const next = { ...old, schema: preview.schema, version: '2', fields: ['unit'] };
  await api(path, { ...next, fields: ['serial'] }, 400);
  await api(path, next);
  await api('/releases', { ...ref, version: '2', action: 'publish', revision: 3 }, 409);
  const run = catalog.beginRun(context);
  assert.deepEqual(run.discover().map(t => t.version), ['1']);
  assert.deepEqual((await run.invoke(ref, input, 'first')).data.items, [{ temperature: 73 }]);
  delete device.spec.paths['/measurements'].get;
  const [removed] = await api(path);
  assert.equal(removed.available, false);
  assert.deepEqual(removed.changedVersions, ['1', '2']);
  await api(path, next, 400);
});

test('字符串字段不得透传凭据或超长内容，异常响应不得充当成功数据', async t => {
  const { api, catalog, device } = await fixture(t);
  await api('/http/factory', { ...await selection(api), fields: ['unit'] });
  await api('/releases', { ...ref, action: 'test', revision: 0 });
  await api('/releases', { ...ref, action: 'review', revision: 1, binding: 'team' });
  await api('/releases', { ...ref, action: 'publish', revision: 2 });
  const run = catalog.beginRun(context);
  for (const unit of ['Bearer synthetic-lin-E001', '字'.repeat(60), { value: 'C' }]) {
    device.reply.items[0].unit = unit;
    assert.deepEqual(await run.invoke(ref, input, crypto.randomUUID()), { status: 'failed', code: 'invalid_output' });
  }
});

test('发布后的 HTTP 读数可在合成助手直接提问，显示可用数据和缺失范围', async t => {
  const { api, catalog, device } = await fixture(t);
  await publish(api);
  device.status = 206;
  device.reply.coverage = { expected: 3, failed: 1, excluded: 1, missing: [2] };
  const app = await createAssistantApp({
    session: async sub => ({ sub, permissions: ['Assistant.Access', 'Assistant.Repair'] }),
    tools: catalogToolChat(catalog, () => context),
  });
  t.after(() => app.close());
  await app.listen(0, '127.0.0.1');
  const chat = async (route, body) => fetch(await app.getUrl() + '/api/ai/' + route, {
    headers: { authorization: 'Bearer lin', ...body && { 'content-type': 'application/json' } },
    method: body ? 'POST' : 'GET', body: JSON.stringify(body),
  });
  const { conversationId } = await (await chat('conversations', { requestId: 'c', assistantId: 'repair' })).json();
  const { runId } = await (await chat('conversations/' + conversationId + '/messages', {
    requestId: 'q', text: 'E001 最新读数', intent: 'ask', scope: { mode: 'auto' },
  })).json();
  const events = await (await chat('runs/' + runId + '/events')).text();
  assert.match(events, /factory.*readings[\s\S]*73[\s\S]*缺失 2/);
  assert.doesNotMatch(events, /PRIVATE|unit|reader|127\.0|Bearer|deviceId/);
});
