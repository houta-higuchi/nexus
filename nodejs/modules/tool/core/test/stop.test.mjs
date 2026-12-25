import assert from 'node:assert/strict';
import test from 'node:test';
import { mkdtempSync, rmSync } from 'node:fs';
import { join } from 'node:path';
import { tmpdir } from 'node:os';
import * as tools from '@nexus/tool-core';

test('旧实例重启、心跳、部署配置与过时管理命令均不能恢复已停用工具', async t => {
  let now = 0;
  const dir = mkdtempSync(join(tmpdir(), 'local-tools-'));
  const registries = new Map();
  t.after(() => {
    for (const registry of registries.values()) registry.close();
    rmSync(dir, { force: true, recursive: true });
  });
  const actor = { sub: 'admin', permissions: ['AiAdmin.Access', 'AiAdmin.Tools.Read', 'AiAdmin.Tools.Manage'] };
  const grant = { subjectId: 'user', assistantId: 'repair', tenantId: 'test', maxRisk: 1 };
  const bindings = [{ id: 'repair', label: '维修', grants: [grant] }];
  const device = tools.deviceQuery();
  const ref = { name: 'device_query', version: '1' };
  const open = id => {
    registries.get(id)?.close();
    const registry = tools.openLocalToolRegistry(join(dir, 'state.sqlite'), id);
    registries.set(id, registry);
    const instance = tools.createToolCatalog(() => now, { registry, bindings });
    instance.deploy(device);
    instance.configure(ref, [grant]);
    return instance;
  };
  const current = open('new');
  const old = open('old');
  const run = catalog => catalog.beginRun({
    ...grant, runId: 'run', maxCalls: 3, scope: () => ({ permissions: ['device.read'], resources: ['E001'] }),
  });
  const [saved] = run(old).discover();
  assert.equal(current.directory(actor)[0].healthyInstances, 2);
  now = 31_000;
  current.heartbeat();
  assert.equal(current.directory(actor)[0].healthyInstances, 1);
  old.heartbeat();
  assert.equal(await current.release(actor, { ...ref, action: 'disable', revision: 0 }), 'ok');
  assert.equal(JSON.parse(await saved.execute(device.sample.input, 'old')).code, 'denied');
  old.heartbeat();
  old.deploy(device);
  old.configure(ref, [grant]);
  assert.deepEqual(run(old).discover(), []);
  const restarted = open('old');
  assert.deepEqual(run(restarted).discover(), []);
  const conflict = tools.deviceQuery();
  conflict.definition.permission = 'secret';
  assert.throws(() => restarted.deploy(conflict), /版本冲突/);
  assert.equal(await restarted.release(actor, { ...ref, action: 'test', revision: 0 }), 'conflict');
  assert.equal(restarted.directory(actor)[0].availability, 'disabled');
  assert.equal(restarted.releases(actor)[0].history[0].actor, 'admin');
  assert.equal(await current.release(actor, { ...ref, action: 'test', revision: 1 }), 'ok');
  assert.equal(await current.release(actor, { ...ref, action: 'review', revision: 2, binding: 'repair' }), 'ok');
  assert.deepEqual(run(restarted).discover(), []);
  assert.equal(await current.release(actor, { ...ref, action: 'publish', revision: 3 }), 'ok');
  assert.equal(run(restarted).discover().length, 1);

  const next = tools.deviceQuery();
  next.definition.version = '2';
  next.definition.permission = 'device.extended';
  current.deploy(next);
  const v2 = { ...ref, version: '2' };
  assert.equal(await current.release(actor, { ...v2, action: 'test', revision: 4 }), 'ok');
  assert.equal(await current.release(actor, { ...v2, action: 'publish', revision: 5 }), 'conflict');
  assert.equal(await current.release(actor, { ...v2, action: 'review', binding: 'repair', revision: 5 }), 'ok');
  assert.equal(await current.release(actor, { ...v2, action: 'publish', revision: 6 }), 'ok');
  restarted.heartbeat();
  restarted.deploy(device);
  assert.deepEqual(run(restarted).discover(), []);
  assert.equal((await run(restarted).invoke(v2, device.sample.input, 'missing')).code, 'unavailable');
  assert.equal(await restarted.release(actor, { ...ref, action: 'review', binding: 'repair', revision: 7 }), 'ok');
  assert.equal(await restarted.release(actor, { ...ref, action: 'rollback', revision: 8 }), 'ok');
  assert.equal(run(current).discover().length, 1);
  assert.equal(run(restarted).discover().length, 1);
});
