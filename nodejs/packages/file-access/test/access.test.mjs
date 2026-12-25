import test from 'node:test';
import assert from 'node:assert/strict';
import { fileAccess } from '@nexus/file-access';

const file = {
  fileId: '181f5886-d8bd-4218-86ea-09f19afa6743',
  versionId: '6e21c795-31b5-451f-821f-f88cfd22ff29',
};
const user = { actor: 'u1', proof: 'delegation' };
const restricted = { name: 'secret', content: '75℃', url: 'protected' };
const allowed = {
  service: true, subject: true, scope: true, version: true, snapshot: 's1',
};

test('同一版本取服务、用户、资料范围和版本许可交集，索引凭据不能补足用户权限', async () => {
  const releases = [];
  const access = fileAccess({
    authorize: async ({ identity }) => {
      if (identity.mode === 'machine' && identity.proof === 'index-token') return allowed;
      if (identity.mode === 'delegated' && identity.proof === 'delegation') return decision;
      return null;
    },
    execute: async request => {
      releases.push(request.operation);
      return restricted;
    },
  });
  let decision = allowed;
  assert.deepEqual(await access.index('index-token', file), { status: 'ok', value: restricted });
  assert.deepEqual(await access.delegated(user, 'query', file), { status: 'ok', value: restricted });
  for (const permission of ['service', 'subject', 'scope', 'version']) {
    decision = { ...allowed, [permission]: false };
    assert.deepEqual(await access.delegated(user, 'query', file), { status: 'denied' });
  }
  assert.deepEqual(releases, ['index', 'query']);
});

test('已获准操作固定快照和目标，客户端不能插入主体、任务、索引模式或替换版本', async () => {
  const releases = [];
  const access = fileAccess({
    authorize: async () => allowed,
    execute: async ({ snapshot, target, identity }) => {
      releases.push([snapshot, target.versionId, identity.actor]);
    },
  });
  const requested = { ...file };
  const pending = access.delegated(user, 'query', requested);
  requested.versionId = file.fileId;
  await pending;
  assert.deepEqual(releases, [['s1', file.versionId, 'u1']]);
  for (const input of [{ actor: 'u2' }, { taskId: file.fileId }, { versionId: '' }, { proof: 'index-token' }]) {
    assert.deepEqual(await access.delegated(user, 'query', { ...file, ...input }), { status: 'denied' });
  }
  assert.deepEqual(await access.delegated(user, 'index', file), { status: 'denied' });
  assert.deepEqual(await access.delegated({ actor: 'u1' }, 'query', file), { status: 'denied' });
  assert.equal(releases.length, 1);
});

test('预热后窄用户、授权故障或不完整许可都不能取得缓存或异常里的敏感内容', async () => {
  let current = allowed;
  let reads = 0;
  const access = fileAccess({
    authorize: async ({ identity }) => {
      if (current instanceof Error) throw current;
      return identity.actor === 'u1' ? current : null;
    },
    execute: async () => {
      reads++;
      return restricted;
    },
  });
  assert.equal((await access.delegated(user, 'query', file)).value, restricted);
  assert.deepEqual(await access.delegated({ actor: 'u2', proof: 'narrow' }, 'query', file), { status: 'denied' });
  for (current of [new Error('secret'), { ...allowed, snapshot: '' }, { ...allowed, service: 'true' }]) {
    for (const op of ['resume', 'tool', 'rerank', 'model', 'replay', 'preview', 'download']) {
      assert.deepEqual(await access.delegated(user, op, file), { status: 'unavailable' });
    }
  }
  assert.equal(reads, 1);
});

test('用户任务启动验证发起关系，撤权不打断已获准操作，恢复和重试不能回退索引身份', async () => {
  const task = { taskId: file.fileId, proof: 'protected', actor: 'u1' };
  const started = Promise.withResolvers();
  const finish = Promise.withResolvers();
  let active = true;
  const releases = [];
  const access = fileAccess({
    admit: async record => active && record.proof === 'protected'
      ? { taskId: file.fileId, actor: 'u1' }
      : null,
    authorize: async ({ identity }) => identity.mode === 'onBehalfTask' && active ? allowed : null,
    execute: async ({ identity, snapshot }) => {
      releases.push([identity, snapshot]);
      started.resolve();
      await finish.promise;
      return restricted;
    },
  });
  for (const input of [{ actor: 'u2' }, { taskId: file.versionId }, { proof: 'forged' }, { proof: '' }]) {
    assert.deepEqual(await access.task({ ...task, ...input }, 'resume', file), { status: 'denied' });
  }
  const first = access.task(task, 'resume', file);
  await started.promise;
  active = false;
  finish.resolve();
  assert.deepEqual(await first, { status: 'ok', value: restricted });
  for (const op of ['resume', 'resume', 'model']) {
    assert.deepEqual(await access.task(task, op, file), { status: 'denied' });
  }
  assert.deepEqual(releases, [[{ mode: 'onBehalfTask', taskId: file.fileId, actor: 'u1' }, 's1']]);
});

test('取消后的读取不交付内容，未装配任务执行器不能只凭发起人标识读取', async () => {
  const abort = new AbortController();
  const access = fileAccess({
    authorize: async () => allowed,
    execute: async () => {
      abort.abort();
      return restricted;
    },
  });
  assert.deepEqual(await access.task({ ...user, taskId: file.fileId }, 'resume', file), { status: 'unavailable' });
  assert.deepEqual(await access.delegated(user, 'replay', file, abort.signal), { status: 'unavailable' });
});
