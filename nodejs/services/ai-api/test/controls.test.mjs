import assert from 'node:assert/strict';
import test from 'node:test';
import { createAssistantApp } from '@nexus/ai-api';

const meeting = '先明确会议目标。\n列出待决定的问题，给每项分配时间。\n散会前确认负责人和截止日期。';
const plan = '把目标写成一句可验证的结果。\n按依赖顺序列出步骤，再确定本周可以完成的第一步。';
async function fixture(t, options) {
  const app = await createAssistantApp({
    session: async sub => ({ sub, permissions: ['Assistant.Access'] }), ...options,
  });
  await app.listen(0, '127.0.0.1');
  t.after(() => app.close());
  const url = await app.getUrl();
  const api = (path, data, token = 'alice', headers) => fetch(url + '/api/ai/' + path, {
    method: data ? 'POST' : 'GET',
    headers: { authorization: 'Bearer ' + token, ...data && { 'content-type': 'application/json' }, ...headers },
    body: JSON.stringify(data),
  });
  const { conversationId } = await (await api('conversations', { requestId: 'c', assistantId: 'general' })).json();
  const chat = 'conversations/' + conversationId;
  const { runId } = await (await api(chat + '/messages', {
    requestId: 'q', intent: 'ask', scope: options.scope ?? { mode: 'auto' }, text: options.text ?? '准备会议',
  })).json();
  const run = 'runs/' + runId;
  const command = (action, requestId, text) => api(run + '/commands', { action, requestId, text });
  return { api, chat, run, command };
}

test('补充只在下一轮生效，旧答案失效，重复请求不重复执行', async t => {
  const gate = Promise.withResolvers();
  const calls = [];
  const { api, run, command } = await fixture(t, { async send(request) {
    calls.push(JSON.parse(request.parts.at(-1).content).text);
    await gate.promise;
    return calls.length === 1 ? meeting : plan;
  } });
  t.after(gate.resolve);
  assert.equal((await api(run + '/commands', { action: 'cancel', requestId: 'x' }, 'bob')).status, 404);
  assert.equal((await command('steer', 'x', ' ')).status, 400);
  const first = await command('steer', 's', '改为计划');
  assert.equal(first.status, 202);
  const receipt = await first.json();
  assert.ok(receipt.commandId);
  assert.deepEqual(await (await command('steer', 's', '改为计划')).json(), receipt);
  assert.equal((await command('steer', 's', '改为总结')).status, 409);
  const events = await api(run + '/events', undefined, 'alice', { 'Last-Event-ID': '1' });
  gate.resolve();
  const frames = await events.text();
  assert.match(frames, /Completed/);
  assert.deepEqual(calls, ['准备会议', '改为计划']);
  const view = await (await api(run)).json();
  assert.equal(view.segments.map(s => s.text).join(''), plan);
  assert.equal((await command('cancel', 'too-late')).status, 409);
});

test('仅选中资料时补充作为独立最新输入，保留原问题并继续排队追问', async t => {
  const gate = Promise.withResolvers();
  t.after(gate.resolve);
  const prompts = [];
  const { api, command, chat } = await fixture(t, {
    scope: { mode: 'selectedOnly', files: [{ fileId: 'A', versionId: 'v1' }] },
    text: '等待会议',
    async send({ parts }) {
      const users = parts.filter(p => p.kind === 'user').map(p => JSON.parse(p.content).text);
      prompts.push(users);
      await gate.promise;
      return users.at(-1) === '改为计划' ? plan : meeting;
    },
  });
  await waitFor(() => prompts.length === 1);
  assert.equal((await command('steer', 's', '改为计划')).status, 202);
  assert.equal((await command('followUp', 'f', '第二问')).status, 202);
  gate.resolve();
  const turns = async () => (await (await api(chat)).json()).turns;
  await waitFor(async () => (await turns())[1]?.state === 'Completed');
  assert.deepEqual(prompts.map(messages => messages.at(-1)), ['等待会议', '改为计划', '第二问']);
  assert.deepEqual(prompts[1].slice(-2), ['等待会议', '改为计划']);
  assert.equal((await turns())[0].segments.map(s => s.text).join(''), plan);
});

test('队列按序启动独立执行，启动时复核父消息、输入与当前授权', async t => {
  const calls = [];
  const gates = Array.from({ length: 3 }, () => Promise.withResolvers());
  let allowed = true;
  const { api, command, chat, run } = await fixture(t, {
    session: async token => token === 'queue' && !allowed ? null : { sub: 'alice', permissions: ['Assistant.Access'] },
    async send(request) {
      calls.push(JSON.parse(request.parts.at(-1).content).text);
      await gates[calls.length - 1].promise;
      return plan;
    },
  });
  t.after(() => gates.forEach(g => g.resolve()));
  for (const text of ['追问一', '追问二']) {
    const res = await command('followUp', text === '追问一' ? 'a' : 'b', text);
    assert.equal(res.status, 202);
  }
  assert.equal((await api(run + '/commands', { action: 'followUp', requestId: 'c', text: '过期' }, 'queue')).status, 202);
  const view = async () => (await api(chat)).json();
  assert.equal((await view()).queued, 3);
  assert.equal((await view()).turns.length, 1);
  allowed = false;
  for (const [i, gate] of gates.entries()) {
    await waitFor(() => calls.length >= i + 1);
    assert.deepEqual(calls, ['准备会议', '追问一', '追问二'].slice(0, i + 1));
    const latest = (await view()).turns.at(-1);
    assert.equal(latest.state, 'Running');
    const events = await api('runs/' + latest.runId + '/events');
    gate.resolve();
    await events.text();
    await waitFor(async () => (await view()).queued === Math.max(0, 2 - i));
  }
  const { turns } = await view();
  assert.equal(new Set(turns.map(t => t.runId)).size, 3);
  assert.equal(turns[1].parentMessageId, turns[0].outputMessageId);
  assert.equal(turns[2].parentMessageId, turns[1].outputMessageId);
  assert.deepEqual(calls, ['准备会议', '追问一', '追问二']);
});

async function waitFor(check) {
  const until = Date.now() + 10000;
  while (!await check()) {
    if (Date.now() >= until) assert.fail('等待超时');
    await new Promise(resolve => setTimeout(resolve, 20));
  }
}

for (const stage of ['模型', '工具']) {
  test(`停止传递到${stage}，迟到结果不能再发布或重开，队列独立继续`, async t => {
    const gate = Promise.withResolvers();
    let signal;
    let calls = 0;
    const { api, command, run, chat } = await fixture(t, {
      tools: () => [{
        name: 'sample', description: '合成读取', parameters: { type: 'object', properties: {} },
        async execute(_, id, abort) {
          signal = abort;
          await gate.promise;
          return '合成结果';
        },
      }],
      async send(_, abort) {
        if (++calls > 1) return plan;
        if (stage === '工具') return [{ name: 'sample', id: 'sample-1', args: {} }];
        signal = abort;
        await gate.promise;
        return meeting;
      },
    });
    t.after(gate.resolve);
    await waitFor(() => signal);
    assert.equal((await command('followUp', 'later', '计划')).status, 202);
    const receipt = await (await command('cancel', 'cancel')).json();
    assert.ok(receipt.commandId);
    assert.equal(signal.aborted, true);
    assert.deepEqual(await (await command('cancel', 'cancel')).json(), receipt);
    await waitFor(() => calls === 2);
    gate.resolve();
    await waitFor(async () => (await (await api(chat)).json()).turns.at(-1)?.state === 'Completed');
    const snapshot = await (await api(run)).json();
    assert.equal(snapshot.state, 'Cancelled');
    assert.deepEqual(snapshot.segments, []);
    const events = await (await api(run + '/events')).text();
    assert.equal(events.match(/event: terminal/g)?.length, 1);
    assert.doesNotMatch(events, /answer|Completed/);
    assert.equal(calls, 2);
  });
}

test('断连保留执行，补充使旧窗口过期，以当前快照水位续订', async t => {
  const gate = Promise.withResolvers();
  const { api, command, run } = await fixture(t, { async send() {
    await gate.promise;
    return plan;
  } });
  t.after(gate.resolve);
  const events = cursor => api(run + '/events', undefined, 'alice', { 'Last-Event-ID': cursor });
  const first = await events('0');
  await first.body.cancel();
  await command('steer', 's', '计划');
  const stale = await events('0');
  await stale.body.cancel();
  assert.equal(stale.status, 410);
  assert.equal((await events('9999999')).status, 400);
  const snapshot = await (await api(run)).json();
  assert.equal(snapshot.state, 'Running');
  assert.deepEqual(snapshot.additions, ['计划']);
  const next = await events(snapshot.sequence);
  gate.resolve();
  const frames = await next.text();
  assert.match(frames, /event: terminal/);
  assert.ok([...frames.matchAll(/^id: (\d+)/gm)].every(m => Number(m[1]) > Number(snapshot.sequence)));
});

test('同一轮的多条补充一同生效，后续追问保留这些条件', async t => {
  const gate = Promise.withResolvers();
  const attempts = [];
  const { api, chat, command } = await fixture(t, { async send(request) {
    attempts.push(request.parts.map(part => part.content).join('\n'));
    await gate.promise;
    return plan;
  } });
  t.after(gate.resolve);
  await command('steer', 's1', '要求一');
  await command('steer', 's2', '要求二');
  await command('followUp', 'f', '下一问');
  gate.resolve();
  await waitFor(async () => (await (await api(chat)).json()).turns[1]?.state === 'Completed');
  assert.equal(attempts.length, 3);
  assert.match(attempts[1], /要求一[\s\S]*要求二/);
  assert.match(attempts[2], /要求一[\s\S]*要求二[\s\S]*下一问/);
});

test('工具迟到后按更正的编号重新规划，SSE 与快照不含旧结果', async t => {
  const prompts = [];
  const entered = Promise.withResolvers();
  const gate = Promise.withResolvers();
  const { api, run, command } = await fixture(t, {
    text: 'E001 上限',
    tools: ({ text }, record) => [{
      name: 'query', description: '查上限', parameters: { type: 'object', properties: {} },
      async execute() {
        entered.resolve();
        await gate.promise;
        const answer = text.includes('E002') ? 'E002 85℃' : 'E001 75℃';
        record(answer);
        return answer;
      },
    }],
    async send({ parts }) {
      if (parts.some(part => part.kind === 'result')) return meeting;
      prompts.push(parts.filter(p => p.kind === 'user').map(p => JSON.parse(p.content).text));
      return [{ name: 'query', id: 'lookup', args: {} }];
    },
  });
  await entered.promise;
  await command('steer', 'fix', '改为 E002');
  const events = await api(run + '/events', undefined, 'alice', { 'Last-Event-ID': '1' });
  gate.resolve();
  for (const answer of [await events.text(), JSON.stringify((await (await api(run)).json()).segments)]) {
    assert.match(answer, /E002 85℃/);
    assert.doesNotMatch(answer, /E001|75℃/);
  }
  assert.equal(prompts[1].at(-1), '改为 E002');
  assert.match(prompts[1].join(''), /上限/);
  assert.doesNotMatch(prompts[1].join(''), /E001/);
});
