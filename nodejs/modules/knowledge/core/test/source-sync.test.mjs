import assert from 'node:assert/strict';
import test from 'node:test';
import * as knowledge from '@nexus/knowledge-core';

const admin = { sub: 'root', permissions: ['AiAdmin.Access', 'AiAdmin.Knowledge.Manage'] };
const event = (revision, kind) => ({ tenant: 'factory', id: 'change-' + revision, revision, kind });
function fixture() {
  const base = {
    id: 'line', name: '生产资料', policy: 'current', include: [], exclude: [],
    rules: [
      { id: 'plant', revision: 1, directory: { id: 'north', subtree: true } },
      { id: 'tag', revision: 1, tags: { match: 'all', ids: ['guide'] } },
    ],
  };
  const manual = {
    fileId: 'manual', name: '说明书', origin: 'file', type: 'txt', current: 'v1',
    versions: ['v1'], tags: ['guide'], directories: [['north', 'assembly', 'line']],
  };
  const state = { tenant: 'factory', revision: 1, complete: true, files: [manual] };
  const host = { allowed: true, read: async () => structuredClone(state) };
  const sync = knowledge.createSourceSync({
    tenant: state.tenant, revision: () => state.revision, read: signal => host.read(signal),
    bases: () => [base], access: { managesBase: sub => sub === admin.sub, readsMetadata: () => host.allowed, allowsBase: () => true, allowsVersion: () => host.allowed },
  });
  return { sync, manual, state, host, base, members: () => sync.directory.members(admin, 'line'),
    versions: () => sync.directory.resolve('lin', 'general', ['line']) };
}

test('并发通知按权威修订收敛，改名保留 ID，子树移动与标签变化重算全部来源', async () => {
  const { sync, manual, state, host, members, versions } = fixture();
  await sync.reconcile();
  assert.deepEqual(versions(), [{ fileId: 'manual', versionId: 'v1' }]);
  manual.current = 'v2';
  manual.versions.push('v2');
  state.revision = 2;
  const stale = structuredClone(state);
  const pending = Promise.withResolvers();
  host.read = () => pending.promise;
  const version = sync.notify(event(2, 'version'));
  host.read = async () => structuredClone(state);
  manual.name = '产线规范';
  state.revision = 3;
  await sync.notify(event(3, 'rename'));
  assert.equal(members()[0].name, '产线规范');
  assert.deepEqual(versions(), [{ fileId: 'manual', versionId: 'v2' }]);
  manual.directories = [['south', 'assembly', 'line']];
  state.revision = 4;
  await sync.notify(event(4, 'subtree'));
  assert.deepEqual(members()[0].sources, [{ ruleId: 'tag', revision: 1 }]);
  manual.tags = [];
  state.revision = 5;
  await sync.notify(event(5, 'tags'));
  pending.resolve(stale);
  await version;
  for (const notice of [event(5, 'tags'), event(2, 'version'), event(4, 'subtree')]) await sync.notify(notice);
  assert.deepEqual(members(), []);
  assert.deepEqual(versions(), []);
});

test('漏发删除时不提供过时检索，对账后退出；还原只应用现行规则和授权', async () => {
  const { sync, manual, state, host, members, versions, base } = fixture();
  assert.equal(versions(), undefined);
  await sync.reconcile();
  assert.equal(members().length, 1);
  state.files = [];
  state.revision++;
  assert.equal(versions(), undefined);
  await sync.reconcile();
  assert.deepEqual(versions(), []);
  base.exclude.push(manual.fileId);
  state.files = [manual];
  state.revision++;
  await sync.notify(event(state.revision, 'restore'));
  assert.deepEqual(members(), []);
  host.allowed = false;
  base.exclude = [];
  assert.deepEqual(members(), []);
  assert.deepEqual(versions(), []);
  host.allowed = true;
  assert.deepEqual(versions(), [{ fileId: 'manual', versionId: 'v1' }]);
});

test('跨租户、单页、落后于通知的读取不可提交，通知可重试', async () => {
  const { sync, state, host, versions } = fixture();
  await sync.reconcile();
  await assert.rejects(sync.notify({ ...event(2, 'version'), tenant: 'another' }));
  const old = structuredClone(state);
  state.revision = 2;
  for (const invalid of [{ ...state, tenant: 'another' }, { ...state, complete: false }, old]) {
    host.read = async () => invalid;
    await assert.rejects(sync.notify(event(2, 'version')));
    assert.equal(versions(), undefined);
  }
  host.read = async () => state;
  assert.equal(await sync.notify(event(2, 'version')), 2);
  assert.deepEqual(versions(), [{ fileId: 'manual', versionId: 'v1' }]);
});

test('定期对账失败后下一周期补偿漏发的删除，关闭后停止', async t => {
  t.mock.timers.enable({ apis: ['setTimeout'] });
  const { sync, state, host, versions } = fixture();
  await sync.reconcile();
  const errors = [];
  const stop = sync.schedule(1000, () => errors.push('retry'));
  state.files = [];
  state.revision++;
  const read = host.read;
  host.read = async () => { throw Error('不可用'); };
  t.mock.timers.tick(1000);
  await new Promise(resolve => setImmediate(resolve));
  assert.deepEqual(errors, ['retry']);
  assert.equal(versions(), undefined);
  host.read = read;
  t.mock.timers.tick(1000);
  await new Promise(resolve => setImmediate(resolve));
  assert.deepEqual(versions(), []);
  stop();
  state.revision++;
  t.mock.timers.tick(1000);
  await new Promise(resolve => setImmediate(resolve));
  assert.equal(versions(), undefined);
});
