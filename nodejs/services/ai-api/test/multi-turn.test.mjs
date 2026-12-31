import assert from 'node:assert/strict';
import test from 'node:test';
import { createAssistantApp, syntheticChatTools } from '@nexus/ai-api';
import { createModelLedger } from '@nexus/model-core';
import { syntheticDevices, syntheticManual } from '@nexus/tool-core';

async function fixture(t, options = {}) {
  const reads = [];
  const ledger = options.ledger ?? createModelLedger();
  const app = await createAssistantApp({
    session: async sub => ({ sub, permissions: ['Assistant.Access'] }),
    tools: syntheticChatTools(['alice'], {
      async devices(input, invocation) {
        reads.push([invocation.runId, 'device']);
        return syntheticDevices(input, invocation);
      },
      async manual(invocation) {
        reads.push([invocation.runId, 'manual']);
        return syntheticManual(invocation);
      },
    }),
    ledger, ...options,
  });
  t.after(() => app.close());
  await app.listen(0, '127.0.0.1');
  const base = await app.getUrl();
  async function request(path, body) {
    const response = await fetch(base + '/api/ai/' + path, {
      method: body ? 'POST' : 'GET',
      headers: { authorization: 'Bearer alice', ...body && { 'content-type': 'application/json' } },
      body: JSON.stringify(body),
    });
    assert.ok(response.ok, String(response.status));
    return response;
  }
  const { conversationId } = await (await request('conversations', { requestId: 'create', assistantId: 'general' })).json();
  async function ask(text, parentMessageId, scope = { mode: 'auto' }) {
    const { runId } = await (await request('conversations/' + conversationId + '/messages', {
      text, requestId: crypto.randomUUID(), intent: 'ask', scope, parentMessageId,
    })).json();
    const path = 'runs/' + runId;
    const stream = await (await request(path + '/events')).text();
    assert.match(stream, /event: terminal/);
    const snapshot = await (await request(path)).json();
    assert.equal(snapshot.state, 'Completed');
    return { ...snapshot, answer: snapshot.segments.map(s => s.text).join('') };
  }
  return { ask, reads, ledger, request, conversationId };
}

test('个人会话只查设备，追问再对照手册，各轮共用受控计量且范围收窄后隔离', async t => {
  const { ask, reads, ledger } = await fixture(t);
  const first = await ask('E001 近期上报的数据有异常吗？');
  assert.deepEqual(reads, [[first.runId, 'device']]);
  assert.match(first.answer, /实测[\s\S]*76℃（超限）/);
  assert.match(first.answer, /设备固定规则.*大于 75℃/);
  assert.match(first.answer, /缺失 2 条/);
  assert.doesNotMatch(first.answer, /手册/);
  const next = await ask('再对照手册', first.outputMessageId);
  assert.deepEqual(reads.slice(1), [[next.runId, 'device'], [next.runId, 'manual']]);
  assert.match(next.answer, /76℃（超限）[\s\S]*手册 V3 第 32 页.*75℃.*建议/);
  const records = ledger.records();
  assert.deepEqual(records.map(r => [r.runId, r.turn]), [
    [first.runId, 1], [first.runId, 2], [next.runId, 1], [next.runId, 2], [next.runId, 3],
  ]);
  assert.ok(records.every(r => r.userId === 'alice' && r.usage.inputTokens > 0 &&
    r.usage.outputTokens > 0 && r.outcome === 'success'));
  const narrow = await ask('E001 近期数据对照手册', first.outputMessageId,
    { mode: 'selectedOnly', files: [{ fileId: 'A', versionId: 'v1' }] });
  assert.doesNotMatch(narrow.answer, /实测|75℃/);
  assert.equal(reads.length, 3);
});

const query = { code: 'E001', from: '2026-01-01T00:00:00Z', to: '2026-01-06T00:00:00Z' };

test('模型改用新 ID 并交换参数顺序重复请求时保留部分结果，停止后续调用', async t => {
  let sends = 0;
  const { ask, reads, ledger } = await fixture(t, {
    async send() {
      sends++;
      const args = sends === 1 ? query : { to: query.to, from: query.from, code: query.code };
      return [{ name: 'device_query', id: 'repeat-' + sends, args }];
    },
  });
  const turn = await ask('E001 近期数据');
  assert.deepEqual(reads, [[turn.runId, 'device']]);
  assert.equal(sends, 2);
  assert.equal(ledger.records().length, 2);
  assert.match(turn.answer, /已完成[\s\S]*成功 3 条[\s\S]*无进展[\s\S]*缩小范围/);
});

test('设备工具已完成但模型额度用尽时保留测量，不再发送或读取手册', async t => {
  const { ask, reads, ledger } = await fixture(t, {
    ledger: createModelLedger({ perRun: { requestsPerMinute: 1 } }),
  });
  const turn = await ask('E001 数据对照手册');
  assert.deepEqual(reads, [[turn.runId, 'device']]);
  assert.equal(ledger.records().length, 1);
  assert.match(turn.answer, /已完成[\s\S]*76℃[\s\S]*模型调用限额[\s\S]*缩小范围/);
  assert.doesNotMatch(turn.answer, /手册 V3/);
});

test('同问设备与手册时不采信模型编造的全量结论', async t => {
  let calls = 0;
  const { ask, reads } = await fixture(t, {
    async send() {
      calls++;
      if (calls === 1) return [{ name: 'device_query', id: 'data', args: query }];
      if (calls === 2) return [{ name: 'manual_query', id: 'manual', args: {} }];
      return '五天全部正常，内部标识 SECRET';
    },
  });
  const turn = await ask('E001 近期记录与手册对照');
  assert.deepEqual(reads, [[turn.runId, 'device'], [turn.runId, 'manual']]);
  assert.equal(calls, 3);
  assert.match(turn.answer, /缺失 2 条[\s\S]*手册 V3/);
  assert.doesNotMatch(turn.answer, /全部正常|SECRET/);
});

test('自动范围重新分析只公布明确只读的工具，旧回答不再送入模型', async t => {
  const sent = [];
  const { ask, request, conversationId } = await fixture(t, {
    tools: () => () => ['write', 'read'].map(name => ({
      name, readOnly: name === 'read', description: name,
      parameters: { type: 'object', properties: {} },
      async execute() { throw Error('不应执行'); },
    })),
    send: async ({ parts }) => {
      sent.push(parts);
      return '先明确会议目标。\n列出待决定的问题，给每项分配时间。\n散会前确认负责人和截止日期。';
    },
  });
  const first = await ask('会议');
  const { runId } = await (await request('conversations/' + conversationId + '/messages', {
    requestId: 'repeat', intent: 'reanalyze', parentMessageId: first.outputMessageId,
  })).json();
  await (await request('runs/' + runId + '/events')).text();
  assert.equal((await (await request('runs/' + runId)).json()).state, 'Completed');
  const tools = parts => JSON.parse(parts.find(part => part.kind === 'tools').content).map(tool => tool.name);
  assert.deepEqual(tools(sent[0]), ['write', 'read']);
  assert.deepEqual(tools(sent[1]), ['read']);
  assert.doesNotMatch(JSON.stringify(sent[1]), /散会前确认/);
});
