import assert from 'node:assert/strict';
import test from 'node:test';
import { runAgent } from '@nexus/agent-runtime';

test('同一次执行替换上下文和工具，模型可调用新工具并看到成对的历史请求和结果', async () => {
  const requests = [];
  const tool = {
    name: 'device_read', description: '读数',
    parameters: { type: 'object', properties: {}, additionalProperties: false },
    async execute() { return '76'; },
  };
  const next = { ...tool, name: 'device_check', description: '状态', async execute() { return '超限'; } };
  const result = await runAgent('E001', {
    context: () => requests.length === 0
      ? { instructions: '读取测量值', tools: [tool] }
      : { instructions: '复核状态', tools: [next] },
    model(request) {
      requests.push(request);
      if (requests.length === 1) return [{ name: 'device_read', id: 'a', args: {} }];
      if (requests.length === 2) return [{ name: 'device_check', id: 'b', args: {} }];
      return request.messages.at(-1).text;
    },
  });

  assert.deepEqual(requests.map(r => [r.instructions, r.tools.map(t => t.name)]), [
    ['读取测量值', ['device_read']],
    ['复核状态', ['device_check']],
    ['复核状态', ['device_check']],
  ]);
  const history = [
    { role: 'user', text: 'E001' },
    { role: 'assistant', text: '', calls: [{ name: 'device_read', id: 'a', args: {} }] },
    { role: 'result', id: 'a', name: 'device_read', text: '76', failed: false },
  ];
  assert.deepEqual(requests[1].messages, history);
  assert.deepEqual(requests[2].messages, [
    ...history,
    { role: 'assistant', text: '', calls: [{ name: 'device_check', id: 'b', args: {} }] },
    { role: 'result', id: 'b', name: 'device_check', text: '超限', failed: false },
  ]);
  assert.equal(result, '超限');
});
