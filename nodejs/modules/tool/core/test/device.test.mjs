import assert from 'node:assert/strict';
import test from 'node:test';
import { createToolCatalog, deviceQuery, syntheticDevices } from '@nexus/tool-core';

const ref = { name: 'device_query', version: '1' };
const subject = { tenantId: 'factory', subjectId: 'user', assistantId: 'repair' };
const grant = { ...subject, maxRisk: 1 };
const scope = { permissions: ['device.read'], resources: ['E001'] };
const context = { ...subject, runId: 'run', maxCalls: 3, scope: () => scope };

test('部署两次只登记一个待启用版本，同版定义冲突不能覆盖', () => {
  const catalog = createToolCatalog();
  catalog.deploy(deviceQuery());
  catalog.deploy(deviceQuery());
  assert.deepEqual(catalog.list().map(({ name, version }) => ({ name, version })), [ref]);
  assert.deepEqual(catalog.beginRun(context).discover(), []);
  const changed = deviceQuery();
  changed.definition.permission = 'another.read';
  assert.throws(() => catalog.deploy(changed), /版本冲突/);
  assert.equal(catalog.list()[0].permission, 'device.read');
});

const query = { code: 'E001', from: '2026-01-01T00:00:00Z', to: '2026-01-03T00:00:00Z' };
function deployed(device = deviceQuery()) {
  const catalog = createToolCatalog();
  catalog.deploy(device);
  catalog.deploy(device);
  catalog.configure(ref, [grant]);
  return catalog;
}

test('Pi 实际发现并调用已启用版本，取得指定时段的测量和固定规则，未触发 Knowledge', async () => {
  const { runAgent } = await import('@nexus/agent-runtime');
  const run = deployed().beginRun(context);
  let reads = 0;
  const knowledge = {
    name: 'manual', description: '读取手册', parameters: { type: 'object', properties: {} },
    async execute() { reads++; return '合成手册'; },
  };
  const requests = [];
  await runAgent('E001 这两天有没有超温？', {
    context: () => ({ instructions: '查设备状态', tools: [...run.discover(), knowledge] }),
    model(request) {
      requests.push(request);
      return requests.length === 1 ? [{ name: 'device_query', id: 'call', args: query }] : '已查询';
    },
  });
  assert.deepEqual(requests[0].tools.map(tool => tool.name), ['device_query', 'manual']);
  assert.equal(requests[0].tools[0].parameters.additionalProperties, false);
  const result = JSON.parse(requests[1].messages.at(-1).text);
  assert.equal(result.status, 'success');
  assert.deepEqual(result.data, {
    ...query,
    rule: { id: 'synthetic-temperature-v1', operator: '>', limitCelsius: 75 },
    records: [
      { at: '2026-01-01T00:00:00Z', celsius: 75, exceeded: false },
      { at: '2026-01-02T00:00:00Z', celsius: 76, exceeded: true },
    ],
  });
  assert.equal(reads, 0);
});

test('声明与执行均复核主体、助手、权限、版本、风险和范围，拒绝非法输入及停用后的旧声明', async () => {
  const calls = [];
  const device = deviceQuery(async (input, invocation) => {
    calls.push({ input, invocation });
    return syntheticDevices(input, invocation);
  });
  const catalog = deployed(device);
  const run = catalog.beginRun(context);
  const [tool] = run.discover();
  for (const input of [
    { ...query, code: 1 }, { ...query, subjectId: 'admin' }, { ...query, code: ['E001'] },
    { ...query, from: '2026-02-30T00:00:00Z' }, { ...query, to: query.from }, { code: 'E001' },
  ]) {
    assert.equal((await run.invoke(ref, input, 'invalid')).code, 'invalid_input');
  }
  assert.equal((await run.invoke(ref, { ...query, code: 'E002' }, 'outside')).code, 'denied');
  assert.equal((await run.invoke({ ...ref, version: '2' }, query, 'unknown')).code, 'unavailable');
  for (const change of [
    { subjectId: 'admin' }, { assistantId: 'chat' }, { tenantId: 'other' }, { scope: () => null },
    { scope: () => ({ ...scope, permissions: [] }) }, { scope: () => ({ ...scope, resources: [] }) },
  ]) {
    const other = catalog.beginRun({ ...context, ...change });
    assert.deepEqual(other.discover(), []);
    assert.equal((await other.invoke(ref, query, 'blocked')).code, 'denied');
  }
  catalog.configure(ref, [{ ...grant, maxRisk: 0 }]);
  assert.deepEqual(run.discover(), []);
  assert.equal((await run.invoke(ref, query, 'risk')).code, 'denied');
  catalog.configure(ref, []);
  catalog.deploy(device);
  assert.deepEqual(run.discover(), []);
  assert.equal(JSON.parse(await tool.execute(query, 'stale')).code, 'denied');
  assert.equal(calls.length, 0);
  catalog.configure(ref, [grant]);
  await run.invoke(ref, query, 'ok');
  assert.equal(calls.length, 1);
  assert.equal(calls[0].invocation.subjectId, 'user');
  assert.equal(calls[0].invocation.callId, 'ok');
});

test('同轮并发先占预算，未知结果不重放，重复 ID 和超预算都不能再进入业务', async () => {
  const attempts = [];
  const catalog = deployed(deviceQuery(async (_, { callId }) => {
    attempts.push(callId);
    throw new Error('设备端断线，内部标识 TOKEN');
  }));
  const run = catalog.beginRun({ ...context, maxCalls: 1 });
  const [first, second] = await Promise.all([run.invoke(ref, query, 'one'), run.invoke(ref, query, 'two')]);
  assert.deepEqual(first, { status: 'failed', code: 'unknown' });
  assert.equal(second.code, 'budget_exceeded');
  assert.deepEqual(run.discover(), []);
  const another = catalog.beginRun({ ...context, runId: 'another' });
  assert.equal((await another.invoke(ref, query, 'one')).code, 'unknown');
  assert.equal((await another.invoke(ref, query, 'one')).code, 'duplicate');
  assert.deepEqual(attempts, ['one', 'one']);
});

test('无匹配是成功空集合，部分成功保留实际缺失时点和完整覆盖数', async () => {
  const run = deployed().beginRun(context);
  const [tool] = run.discover();
  const empty = JSON.parse(await tool.execute({
    ...query, from: '2026-01-06T00:00:00Z', to: '2026-01-07T00:00:00Z',
  }, 'empty'));
  assert.equal(empty.status, 'success');
  assert.deepEqual(empty.data.records, []);
  assert.equal(empty.coverage.expected, 0);
  const partial = JSON.parse(await tool.execute({ ...query, to: '2026-01-06T00:00:00Z' }, 'partial'));
  assert.equal(partial.status, 'partial');
  assert.deepEqual(partial.coverage, {
    expected: 5, succeeded: 3, failed: 2, excluded: 0,
    missing: ['2026-01-04T00:00:00Z', '2026-01-05T00:00:00Z'],
  });
  assert.match(partial.summary, /缺失 2/);
  assert.equal(partial.data.records.length, 3);
});

test('超时与取消分别终止等待并传播取消信号，已取消的调用不进入设备', async t => {
  t.mock.timers.enable({ apis: ['setTimeout'] });
  const signals = [];
  const catalog = deployed(deviceQuery((_, { signal }) => {
    signals.push(signal);
    return new Promise(() => {});
  }));
  const [tool] = catalog.beginRun(context).discover();
  const wait = tool.execute(query, 'timeout');
  t.mock.timers.tick(5000);
  assert.equal(signals[0]?.aborted, true);
  assert.equal(JSON.parse(await wait).code, 'timeout');
  const user = new AbortController();
  const cancel = tool.execute(query, 'cancel', user.signal);
  user.abort();
  assert.equal(JSON.parse(await cancel).code, 'cancelled');
  assert.equal(JSON.parse(await tool.execute(query, 'late', user.signal)).code, 'cancelled');
  assert.deepEqual(signals.map(signal => signal.aborted), [true, true]);
});

test('设备端额外字段、越界记录或覆盖时点重复都不可送回模型', async () => {
  for (const invalid of [
    { at: '2026-01-02T01:00:00Z', celsius: 71, exceeded: false, private: 'TOKEN' },
    { at: query.to, celsius: 71, exceeded: false },
    { at: query.from, celsius: 71, exceeded: false },
  ]) {
    const catalog = deployed(deviceQuery(async (input, invocation) => {
      const data = await syntheticDevices(input, invocation);
      data.records.push(invalid);
      return data;
    }));
    const [tool] = catalog.beginRun(context).discover();
    assert.deepEqual(JSON.parse(await tool.execute(query, 'invalid')), { status: 'failed', code: 'invalid_output' });
  }
});

test('目录展示合成工具来源与等级，版本切换和撤权后旧声明不可调用', async () => {
  const catalog = deployed();
  const [v1] = catalog.list();
  assert.equal(v1.displayName, '合成设备温度查询');
  assert.equal(v1.category, 'device');
  assert.equal(v1.source, 'synthetic');
  assert.equal(v1.risk, 1);
  let current = scope;
  const run = catalog.beginRun({ ...context, scope: () => current });
  const [old] = run.discover();
  const next = deviceQuery();
  next.definition.version = '2';
  catalog.deploy(next);
  catalog.configure(next.definition, [grant]);
  assert.equal(JSON.parse(await old.execute(query, 'old')).code, 'denied');
  const [active] = run.discover();
  assert.equal(JSON.parse(await active.execute(query, 'allowed')).status, 'success');
  current = null;
  assert.equal(JSON.parse(await active.execute(query, 'revoked')).code, 'denied');
});
