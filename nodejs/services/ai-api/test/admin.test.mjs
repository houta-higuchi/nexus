import assert from 'node:assert/strict';
import test from 'node:test';
import * as api from '@nexus/ai-api';
import { createToolCatalog, deviceQuery } from '@nexus/tool-core';

const reader = { sub: 'admin', permissions: ['AiAdmin.Access', 'AiAdmin.Tools.Read'] };

async function start(t, catalog) {
  const app = await api.createAdminApp({
    catalog,
    async session(token) {
      if (token === 'down') throw Error('issuer secret');
      if (token === 'admin') return reader;
      if (token === 'assistant') return { sub: 'user', permissions: ['Assistant.Access'] };
      if (token === 'guest') return { sub: 'guest', permissions: ['AiAdmin.Access'] };
      return null;
    },
  });
  t.after(() => app.close());
  await app.listen(0, '127.0.0.1');
  const url = await app.getUrl() + '/api/ai-admin/tools';
  return token => fetch(url, { headers: token ? { authorization: 'Bearer ' + token } : {} });
}

test('目录分别要求管理入口和读取权限，身份不可确认时关闭', async t => {
  const get = await start(t);
  for (const [token, status] of [[null, 401], ['expired', 401], ['assistant', 403], ['guest', 403], ['down', 503]]) {
    const response = await get(token);
    assert.equal(response.status, status);
    assert.doesNotMatch(await response.text(), /device_query|secret/);
  }
  const response = await get('admin');
  assert.equal(response.status, 200);
  assert.equal(response.headers.get('cache-control'), 'no-store');
  assert.deepEqual(await response.json(), []);
});

test('部署重放只更新最近登记时间，冲突不覆盖，管理快照不含授权主体或内部配置', async t => {
  let now = Date.parse('2026-01-01T00:00:00Z');
  const catalog = createToolCatalog(() => now);
  const get = await start(t, catalog);
  const device = deviceQuery();
  device.definition.description = 'PRIVATE_CREDENTIAL';
  catalog.deploy(device);
  now += 1000;
  catalog.deploy(device);
  now += 1000;
  const conflict = deviceQuery();
  conflict.definition.risk = 2;
  assert.throws(() => catalog.deploy(conflict), /版本冲突/);
  const entry = {
    displayName: '合成设备温度查询', source: 'synthetic', name: 'device_query', version: '1', risk: 1,
    registeredAt: '2026-01-01T00:00:01.000Z', healthyInstances: 1,
    assistants: [], enabled: false, availability: 'pending',
  };
  const read = async () => (await get('admin')).json();
  assert.deepEqual(await read(), [entry]);
  const grant = { tenantId: 'factory', subjectId: 'private', assistantId: 'repair', maxRisk: 1 };
  catalog.configure(device.definition, [grant, { ...grant, subjectId: 'second' }]);
  assert.deepEqual(await read(), [{ ...entry, enabled: true, assistants: ['repair'], availability: 'available' }]);
  catalog.configure(device.definition, []);
  catalog.deploy(device);
  assert.equal((await read())[0].availability, 'disabled');
});

test('已开放工具失联仍保留绑定，阻断发现与已有声明，健康恢复后可实际调用', async t => {
  let now = 0;
  const catalog = createToolCatalog(() => now);
  const get = await start(t, catalog);
  const subject = { tenantId: 'factory', subjectId: 'user', assistantId: 'repair' };
  const device = deviceQuery();
  catalog.deploy(device, () => now < 30_000);
  catalog.configure(device.definition, [{ ...subject, maxRisk: 1 }]);
  const run = catalog.beginRun({
    ...subject, runId: 'run', maxCalls: 1,
    scope: () => ({ permissions: ['device.read'], resources: ['E001'] }),
  });
  const [tool] = run.discover();
  const query = { code: 'E001', from: '2026-01-01T00:00:00Z', to: '2026-01-02T00:00:00Z' };
  now = 30_000;
  const [offline] = await (await get('admin')).json();
  assert.equal(offline.enabled, true);
  assert.equal(offline.availability, 'offline');
  assert.equal(offline.healthyInstances, 0);
  assert.deepEqual(offline.assistants, ['repair']);
  assert.deepEqual(run.discover(), []);
  assert.equal(JSON.parse(await tool.execute(query, 'stale')).code, 'unavailable');
  catalog.deploy(device, () => { throw Error('secret'); });
  assert.equal((await (await get('admin')).json())[0].availability, 'offline');
  catalog.deploy(device);
  assert.equal((await (await get('admin')).json())[0].availability, 'available');
  assert.equal(JSON.parse(await run.discover()[0].execute(query, 'new')).status, 'success');
});

test('管理入口只授权清单中的目录读取，实际路由、转发操作和每次服务决策均受检查', async t => {
  const { readFile } = await import('node:fs/promises');
  const manifest = JSON.parse(await readFile(new URL('../../../../docs/ai/assistant/AiAdmin.json', import.meta.url)));
  const enabled = manifest.apis.filter(item => item.enabled);
  assert.equal(enabled.length, 1);
  const [entry] = enabled;
  assert.deepEqual(entry.routes, [{ method: 'GET', path: '/api/ai-admin/tools' }]);
  assert.equal(entry.requiredFeatures, 'AiAdmin.Tools.Read');
  const settings = {
    issuer: 'https://issuer.test/', authority: 'https://iam.test/',
    credential: 'service'.repeat(8), revision: 'r1',
  };
  let decisions = 0;
  async function request(url, init) {
    if (String(url) === 'https://issuer.test/auth/session?application=AiAdmin') {
      assert.equal(init.headers.authorization, 'Bearer reader');
      return Response.json({ sub: 'alice', permissions: ['AiAdmin.Access'] });
    }
    assert.equal(String(url), 'https://iam.test/authorization/v1/decisions');
    assert.equal(init.headers['x-nexus-subject-proof'], 'reader');
    const decision = JSON.parse(init.body);
    assert.deepEqual(decision, {
      schemaVersion: '1.0', application: 'AiAdmin', mode: 'user', capabilities: [],
      stage: 'service', revision: 'r1', api: entry.code, operation: entry.operation,
    });
    if (++decisions === 2) return Response.json({ code: 'Operation' }, { status: 403 });
    if (decisions > 2) throw Error('IAM unavailable');
    return Response.json({
      schemaVersion: '1.0', stage: 'service', revision: 'r1', api: entry.code, operation: entry.operation,
      decisionId: 'decision', snapshot: 'snapshot', plans: [],
    });
  }
  const { default: startAdmin } = await import('./AiAdmin.mjs');
  const app = await startAdmin({ settings, request });
  t.after(() => app.close());
  await app.listen(0, '127.0.0.1');
  const url = await app.getUrl() + '/api/ai-admin/tools';
  const headers = { authorization: 'Bearer reader' };
  const read = operation => fetch(url + '?operation=AiAdmin.Tools.Manage', {
    headers: { ...headers, 'X-Nexus-Operation': operation },
  });
  const response = await read('AiAdmin.Tools.Read');
  assert.equal(response.status, 200);
  assert.deepEqual((await response.json()).map(tool => tool.name), ['device_query']);
  assert.equal((await read('AiAdmin.Tools.Manage')).status, 403);
  for (const method of ['GET', 'POST']) {
    assert.equal((await fetch(url + '/releases', { method, headers })).status, 403);
  }
  assert.equal(decisions, 1);
  assert.equal((await fetch(url, { headers })).status, 403);
  const failed = await fetch(url, { headers });
  assert.equal(failed.status, 503);
  assert.doesNotMatch(await failed.text(), /device_query|IAM unavailable/);
});
