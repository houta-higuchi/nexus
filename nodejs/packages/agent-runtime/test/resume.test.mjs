import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { openReadProbe } from '@nexus/agent-runtime';

const calls = [
  { id: 'z', name: 'read', args: { version: 'V2' } },
  { id: 'a', name: 'read', args: { version: 'V3' } },
];

function fixture(t) {
  const root = mkdtempSync(join(tmpdir(), 'pi-resume-'));
  t.after(() => rmSync(root, { recursive: true, force: true }));
  const path = join(root, 'probe.sqlite');
  const reads = [], requests = [], lookups = [];
  const tasks = new Map();
  const ports = {
    context: () => ({
      instructions: '比较版本',
      tools: [{
        name: 'read', description: '读手册',
        parameters: { type: 'object', properties: { version: { type: 'string' } }, required: ['version'] },
        async execute(input, id) {
          reads.push([id, input.version]);
          return input.version === 'V2' ? '70℃' : undefined;
        },
      }],
    }),
    model(request) {
      requests.push(request);
      return request.messages.at(-1).role === 'user' ? calls : '升高了 5℃';
    },
    async lookup(run, call) {
      lookups.push([run, call.id, call.args.version]);
      return tasks.get(call.args.version);
    },
  };
  function open(overrides) {
    const probe = openReadProbe(path, { ...ports, ...overrides });
    t.after(() => probe.close());
    return probe;
  }
  return { open, tasks, reads, requests, lookups, path };
}

test('同批两次读取，关闭后新 Agent 按决策顺序和调用 ID 补全结果', async t => {
  const { open, tasks, reads, requests, lookups } = fixture(t);
  const worker = open();
  assert.deepEqual(await worker.start('run', 'E001'), { state: 'WaitingForTask', pending: ['a'] });
  worker.close();
  assert.equal(requests.length, 1);

  tasks.set('V3', '75℃');
  const next = open({ context: () => ({ instructions: '重新核对', tools: [] }) });
  assert.deepEqual(await next.reconcile('run'), { state: 'Completed', answer: '升高了 5℃' });
  assert.deepEqual(reads, [['z', 'V2'], ['a', 'V3']]);
  assert.deepEqual(lookups.at(-1), ['run', 'a', 'V3']);
  assert.equal(requests.length, 2);
  assert.deepEqual(requests[1], {
    instructions: '重新核对', tools: [],
    messages: [
      { role: 'user', text: 'E001' },
      { role: 'assistant', text: '', calls },
      { role: 'result', id: 'z', name: 'read', text: '70℃', failed: false },
      { role: 'result', id: 'a', name: 'read', text: '75℃', failed: false },
    ],
  });
});

test('等待登记前的完成通知不直接触发恢复，登记后主动复查再继续', async t => {
  const { open, tasks, requests } = fixture(t);
  const worker = open({
    onEvent(event) {
      if (event.type === 'tool-end' && event.id === 'a') {
        tasks.set('V3', '75℃');
        early = worker.notify('run', 'a');
      }
    },
  });
  let early;
  const result = await worker.start('run', 'E001');
  assert.equal(await early, undefined);
  assert.deepEqual(result, { state: 'Completed', answer: '升高了 5℃' });
  assert.equal(requests.length, 2);
});

for (const boundary of ['before', 'stored', 'notified']) {
  test(`中断 ${boundary} 后重启，等待不发模型请求，丢失或重复通知只恢复一次`, async t => {
    const { open, path, tasks, reads, requests } = fixture(t);
    const child = spawnSync(process.execPath, [
      fileURLToPath(new URL('./crash-reader.mjs', import.meta.url)), path, boundary, JSON.stringify(calls),
    ], { encoding: 'utf8' });
    assert.equal(child.status, 86, child.stderr);
    assert.equal(child.stdout, 'Mza');

    const next = open();
    if (boundary !== 'notified') {
      assert.deepEqual(await next.reconcile('run'), { state: 'WaitingForTask', pending: ['a'] });
      assert.deepEqual(await next.notify('run', 'a'), { state: 'WaitingForTask', pending: ['a'] });
      assert.equal(requests.length, 0);
    }
    tasks.set('V3', '75℃');
    const result = boundary === 'before' ? await next.notify('run', 'a') : await next.reconcile('run');
    assert.deepEqual(result, { state: 'Completed', answer: '升高了 5℃' });
    assert.equal(await next.notify('run', 'a'), undefined);
    assert.deepEqual(await next.reconcile('run'), result);
    assert.equal(requests.length, 1);
    assert.deepEqual(requests[0].messages.slice(-2).map(m => [m.id, m.text]), [['z', '70℃'], ['a', '75℃']]);
    assert.deepEqual(reads, []);
  });
}

test('两个恢复者争抢同一任务，失租后迟到的模型结果不能提交', async t => {
  const { open, tasks, requests, lookups } = fixture(t);
  let clock = 100;
  const now = () => clock;
  const current = open({ now });
  await current.start('run', 'E001');
  tasks.set('V3', '75℃');

  const started = Promise.withResolvers();
  const delayed = Promise.withResolvers();
  const stale = open({
    now,
    model() {
      started.resolve();
      return delayed.promise;
    },
  });
  const attempt = stale.notify('run', 'a');
  await started.promise;
  assert.deepEqual(await current.reconcile('run'), { state: 'Busy' });
  assert.equal(requests.length, 1);

  clock += 60_000;
  const winner = await current.reconcile('run');
  assert.deepEqual(winner, { state: 'Completed', answer: '升高了 5℃' });
  delayed.resolve('迟到的答复');
  await assert.rejects(attempt, /租约已失效/);
  assert.deepEqual(await stale.reconcile('run'), winner);
  assert.equal(requests.length, 2);
  assert.equal(lookups.length, 2);
});

test('Pi 拒绝的调用保留受控失败，不能当作未决读取送去查任务', async t => {
  const { open, reads, lookups } = fixture(t);
  let history;
  const probe = open({
    model(request) {
      history = request.messages;
      return history.length === 1 ? [calls[0], { ...calls[1], args: {} }] : '无法比较';
    },
  });
  assert.deepEqual(await probe.start('run', 'E001'), { state: 'Completed', answer: '无法比较' });
  assert.deepEqual(history.at(-1), { role: 'result', id: 'a', name: 'read', failed: true, text: '工具调用失败' });
  assert.deepEqual(lookups, []);
  assert.deepEqual(reads, [['z', 'V2']]);
});
