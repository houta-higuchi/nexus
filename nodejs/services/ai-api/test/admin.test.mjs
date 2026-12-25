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
