import assert from 'node:assert/strict';
import test from 'node:test';
import { createApp } from '@nexus/ai-api';
import * as contract from '@nexus/probe-contracts';

async function host(t, setup, probe) {
  const app = await createApp(probe, setup);
  const signal = AbortSignal.timeout(10000);
  t.after(() => app.close());
  await app.listen(0, '127.0.0.1');
  const url = await app.getUrl() + '/probe/runs';
  const post = (path, body) => fetch(url + path, {
    signal, method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify(body),
  });
  const start = async (requestId = 'start', code = 'E001') => {
    const response = await post('', { requestId, code });
    assert.equal(response.status, 202);
    return (await response.json()).runId;
  };
  const snapshot = id => fetch(url + '/' + id, { signal }).then(r => r.json());
  const events = (id, cursor = '0') => fetch(url + '/' + id + '/events', {
    signal, headers: { 'last-event-id': cursor },
  });
  return { start, post, snapshot, events };
}

async function* frames(response) {
  assert.equal(response.status, 200);
  assert.match(response.headers.get('content-type'), /^text\/event-stream/);
  let buffer = '';
  for await (const chunk of response.body.pipeThrough(new TextDecoderStream())) {
    buffer += chunk;
    while (buffer.includes('\n\n')) {
      const end = buffer.indexOf('\n\n');
      const [id, event, data] = buffer.slice(0, end).split('\n');
      buffer = buffer.slice(end + 2);
      yield { sequence: id.slice(4), type: event.slice(7), data: JSON.parse(data.slice(6)) };
    }
  }
  assert.equal(buffer, '');
}

const call = [{ id: 'read', name: 'device_limit', args: { code: 'E001' } }];

test('断线按水位续订，重叠回放去重，单次执行只展示受控进度和唯一终态', async t => {
  const gate = Promise.withResolvers();
  let requests = 0;
  const { start, events, snapshot, post } = await host(t, device => ({
    context: () => ({ instructions: '仅查询', tools: [device] }),
    model: () => ++requests === 1 ? gate.promise : '不可直接展示',
  }));
  const id = await start();
  assert.equal(await start(), id);
  assert.equal((await post('', { requestId: 'start', code: 'E002' })).status, 409);
  const initial = await snapshot(id);
  assert.equal(initial.state, 'Running');
  const live = frames(await events(id));
  assert.equal((await live.next()).value.sequence, initial.sequence);
  await live.return();
  const resumed = await events(id, initial.sequence);
  gate.resolve(call);
  const rest = await Array.fromAsync(frames(resumed));
  assert.deepEqual(rest.map(f => [f.sequence, f.type]), [['2', 'progress'], ['3', 'progress'], ['4', 'terminal']]);
  const replay = await Array.fromAsync(frames(await events(id, initial.sequence)));
  let view = initial;
  const displayed = [];
  for (const frame of [...rest, ...replay]) {
    const next = contract.applyProbeEvent(view, frame);
    if (next !== view) displayed.push(frame.sequence);
    view = next;
  }
  assert.deepEqual(displayed, ['2', '3', '4']);
  assert.equal(view.state, 'Completed');
  assert.deepEqual(view, await snapshot(id));
  assert.doesNotMatch(JSON.stringify([view, rest]), /不可直接展示|E001/);
  assert.equal(requests, 2);
});

test('过期水位返回 410，从运行中快照继续只接收后续事件', async t => {
  const gate = Promise.withResolvers();
  const waiting = Promise.withResolvers();
  let calls = 0;
  const { start, events, snapshot } = await host(t, device => ({
    context: () => ({ instructions: '连续读取', tools: [device] }),
    model() {
      if (++calls <= 3) return [{ ...call[0], id: 'read-' + calls }];
      waiting.resolve();
      return gate.promise;
    },
  }));
  const id = await start();
  await waiting.promise;
  const stale = await events(id, '1');
  await stale.body.cancel();
  assert.equal(stale.status, 410);
  for (const invalid of ['1.5', '99']) assert.equal((await events(id, invalid)).status, 400);
  const current = await snapshot(id);
  assert.equal(current.statusText, '工具调用结束');
  const resumed = await events(id, current.sequence);
  gate.resolve('完成');
  const next = await Array.fromAsync(frames(resumed));
  assert.deepEqual(next.map(frame => [frame.sequence, frame.data.state]), [['8', 'Completed']]);
  assert.equal((await events(id, '8')).status, 200);
});

async function command(post, id, body) {
  const response = await post('/' + id + '/commands', body);
  assert.equal(response.status, 202);
  return (await response.json()).commandId;
}

test('工具进行中补充在下一轮生效，两条追问按序产生独立执行', async t => {
  const reading = Promise.withResolvers();
  const release = Promise.withResolvers();
  const first = Promise.withResolvers();
  const firstStarted = Promise.withResolvers();
  const requests = [];
  const { start, post, events, snapshot } = await host(t, device => ({
    context: () => ({
      instructions: '按条件查询',
      tools: [{ ...device, async execute(...args) {
        reading.resolve();
        await release.promise;
        return device.execute(...args);
      } }],
    }),
    model({ messages }) {
      requests.push(messages);
      if (requests.length === 1) return call;
      if (requests.length === 3) {
        firstStarted.resolve();
        return first.promise;
      }
      return '完成';
    },
  }));
  const id = await start();
  await reading.promise;
  await command(post, id, { requestId: 's', action: 'steer', text: '仅限白班' });
  const ask = { requestId: 'a', action: 'followUp', text: '上周呢' };
  const a = await command(post, id, ask);
  assert.equal(await command(post, id, ask), a);
  assert.equal((await post('/' + id + '/commands', { ...ask, text: '已修改' })).status, 409);
  const b = await command(post, id, { ...ask, requestId: 'b', text: '本周呢' });
  assert.equal(new Set([id, a, b]).size, 3);
  assert.equal(requests.length, 1);
  release.resolve();
  await firstStarted.promise;
  assert.equal((await snapshot(id)).state, 'Completed');
  assert.equal((await snapshot(a)).state, 'Running');
  assert.equal(requests.length, 3);
  assert.equal(requests[1].at(-2).role, 'result');
  assert.deepEqual(requests[1].at(-1), { role: 'user', text: '仅限白班' });
  first.resolve('完成');
  for (const run of [a, b]) {
    const finished = await Array.fromAsync(frames(await events(run)));
    assert.equal(finished.at(-1).data.state, 'Completed');
  }
  assert.deepEqual(requests.slice(2), [[{ role: 'user', text: '上周呢' }], [{ role: 'user', text: '本周呢' }]]);
});

const cancel = { requestId: 'stop', action: 'cancel' };

for (const delayed of ['模型', '工具']) {
  test('取消传播到' + delayed + '，迟到结果不能发起新调用或改写终态', async t => {
    const active = Promise.withResolvers();
    const late = Promise.withResolvers();
    let models = 0;
    let tools = 0;
    const { start, events, snapshot, post } = await host(t, device => ({
      context: () => ({
        instructions: '读取',
        tools: [{ ...device, async execute(_input, _id, signal) {
          tools++;
          active.resolve(signal);
          await late.promise;
          return '迟到结果';
        } }],
      }),
      async model(_request, signal) {
        if (++models > 1) return '额外模型调用';
        if (delayed === '模型') {
          active.resolve(signal);
          await late.promise;
        }
        return call;
      },
    }));
    const id = await start();
    const signal = await active.promise;
    const live = await events(id);
    const receipt = await command(post, id, cancel);
    assert.equal(signal.aborted, true);
    const before = await snapshot(id);
    assert.equal(before.state, 'Cancelled');
    late.resolve();
    assert.equal(await command(post, id, cancel), receipt);
    const terminal = (await Array.fromAsync(frames(live))).filter(f => f.type === 'terminal');
    assert.deepEqual(terminal.map(f => f.data.state), ['Cancelled']);
    assert.equal((await post('/' + id + '/commands', { requestId: 'x', action: 'followUp', text: '迟到' })).status, 409);
    assert.deepEqual(await snapshot(id), before);
    assert.equal(models, 1);
    assert.equal(tools, delayed === '工具' ? 1 : 0);
  });
}

test('模型先完成时，随后停止被拒绝，保留唯一完成终态', async t => {
  const { start, events, post, snapshot } = await host(t, () => ({
    context: () => ({ instructions: '完成', tools: [] }),
    model: () => '完毕',
  }));
  const id = await start();
  const complete = await Array.fromAsync(frames(await events(id)));
  assert.equal((await post('/' + id + '/commands', cancel)).status, 409);
  assert.deepEqual(complete.filter(f => f.type === 'terminal').map(f => f.data.state), ['Completed']);
  assert.equal((await snapshot(id)).sequence, complete.at(-1).sequence);
});

test('两次并发提交互相隔离，取消传至设备端口且已排队追问继续', async t => {
  const active = Promise.withResolvers();
  const late = Promise.withResolvers();
  const inputs = [];
  const { start, events, post, snapshot } = await host(t, device => ({
    context: () => ({ instructions: '读取', tools: [device] }),
    model({ messages }) {
      const input = messages[0].text;
      inputs.push(input);
      return input === 'E001' ? call : '完成';
    },
  }), {
    async query(input, signal) {
      active.resolve(signal);
      await late.promise;
      return { ...input, limitCelsius: 75 };
    },
  });
  const id = await start();
  const signal = await active.promise;
  const other = await start('other', 'E002');
  const next = await command(post, id, { requestId: 'next', action: 'followUp', text: '合成追问' });
  await command(post, id, cancel);
  assert.equal(signal?.aborted, true);
  for (const run of [other, next]) {
    const history = await Array.fromAsync(frames(await events(run)));
    assert.deepEqual(history.map(f => f.data.state), ['Running', 'Completed']);
  }
  late.resolve();
  assert.equal((await snapshot(id)).state, 'Cancelled');
  assert.deepEqual(inputs, ['E001', 'E002', '合成追问']);
});
