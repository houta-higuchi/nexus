import assert from 'node:assert/strict';
import test from 'node:test';
import { createApp } from '@nexus/ai-api';

async function queryAgent(t, probe, setup) {
  const app = await createApp(probe, setup);
  t.after(() => app.close());
  await app.listen(0, '127.0.0.1');
  const response = await fetch(new URL('/probe/agent', await app.getUrl()), {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify({ code: 'E001' }),
  });
  assert.equal(response.status, 200);
  return response.json();
}

test('受控模型选择登记的设备工具，Pi 先调用业务再流式回答', async t => {
  const requests = [];
  const steps = [];
  const answer = await queryAgent(t, {
    async query(input) {
      steps.push(input);
      return { ...input, limitCelsius: 85 };
    },
  }, device => ({
    context: () => ({ instructions: '查询设备上限', tools: [device] }),
    model(request) {
      requests.push(request);
      if (requests.length === 1) {
        return [{ id: 'read', name: request.tools[0].name, args: { code: request.messages[0].text } }];
      }
      const result = JSON.parse(request.messages.at(-1).text);
      return '设备温度上限为' + result.limitCelsius + '℃';
    },
    onEvent: event => steps.push(event),
  }));

  assert.equal(requests.length, 2);
  assert.equal(requests[0].tools[0].name, 'device_limit');
  assert.deepEqual(requests[0].tools[0].parameters, {
    type: 'object', properties: { code: { type: 'string', pattern: '^E[0-9]{3}$' } },
    required: ['code'], additionalProperties: false,
  });
  assert.deepEqual(steps.slice(0, 3), [
    { type: 'tool-start', id: 'read', name: 'device_limit' },
    { code: 'E001' },
    { type: 'tool-end', id: 'read', name: 'device_limit', failed: false },
  ]);
  const chunks = steps.slice(3);
  assert.ok(chunks.length > 1 && chunks.every(event => event.type === 'text'));
  assert.equal(chunks.map(chunk => chunk.text).join(''), '设备温度上限为85℃');
  assert.deepEqual(answer, { answer: '设备温度上限为85℃' });
});

for (const mode of ['参数非法', '模型决策后停用']) {
  test(mode + '时不调用设备，模型收到对应调用的受控失败结果', async t => {
    let calls = 0;
    let enabled = true;
    const requests = [];
    await queryAgent(t, {
      async query(input) {
        calls++;
        return { ...input, limitCelsius: 75 };
      },
    }, device => ({
      context: () => ({ instructions: '查询设备上限', tools: [{ ...device, enabled: () => enabled }] }),
      model(request) {
        requests.push(request);
        if (requests.length > 1) return '查询失败';
        if (mode === '模型决策后停用') enabled = false;
        return [{ id: 'blocked', name: 'device_limit', args: { code: enabled ? 'invalid' : 'E001' } }];
      },
    }));
    assert.equal(calls, 0);
    assert.equal(requests[0].tools.length, 1);
    assert.equal(requests[1].tools.length, enabled ? 1 : 0);
    assert.deepEqual(requests[1].messages.at(-1), {
      role: 'result', id: 'blocked', name: 'device_limit', failed: true, text: '工具调用失败',
    });
  });
}
