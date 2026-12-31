import assert from 'node:assert/strict';
import test from 'node:test';
import { createApp, createAgentModel } from '@nexus/ai-api';
import { createModelLedger, ModelTransientError } from '@nexus/model-core';

test('工具执行后在输入重试阶段限流，展示首段后中断不重放输出或工具', async t => {
  const ledger = createModelLedger();
  const output = [];
  const results = [];
  let queries = 0;
  const app = await createApp({
    async query({ code }) {
      queries++;
      return { code, limitCelsius: 731 };
    },
  }, device => ({
    context: () => ({ instructions: '查询温度', tools: [device] }),
    model: createAgentModel({
      metering: { ledger, runId: 'r', userId: 'u', reserveTokens: 200 },
      revision: 'r1', selection: 'auto',
      routes: [{ purpose: 'inference', selection: 'auto', deployments: ['d'] }],
      deployments: [{
        id: 'd', provider: 'synthetic', model: 'v1', zone: 'private', levels: ['Public'],
        capabilities: ['text', 'tools'], maxInputBytes: 8192, toolProtocol: 'nexus-v1',
      }],
      authorized: () => true, classify: () => 'Public', notify() {},
      async send(request, signal, call) {
        const result = request.parts.find(p => p.kind === 'result');
        if (!result) return [{ name: device.name, id: 'q1', args: { code: 'E001' } }];
        results.push(JSON.parse(result.content).id);
        if (results.length === 1) throw new ModelTransientError('rate-limit');
        call.firstToken();
        output.push('合成片段');
        throw new ModelTransientError('transient');
      },
    }),
  }));
  t.after(() => app.close());
  await app.listen(0, '127.0.0.1');
  const response = await fetch(new URL('/probe/agent', await app.getUrl()), {
    method: 'POST', headers: { 'content-type': 'application/json' }, body: '{"code":"E001"}',
  });
  assert.ok(!response.ok);
  assert.equal(queries, 1);
  assert.deepEqual(output, ['合成片段']);
  assert.deepEqual(results, ['q1', 'q1']);
  assert.deepEqual(ledger.records().map(r => [r.turn, r.attempt, r.outcome]), [
    [1, 1, 'success'], [2, 1, 'rate-limit'], [2, 2, 'interrupted'],
  ]);
});
