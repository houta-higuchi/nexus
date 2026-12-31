import assert from 'node:assert/strict';
import test from 'node:test';
import { createApp, createAgentModel } from '@nexus/ai-api';

const base = {
  provider: 'synthetic', model: 'v1', zone: 'dedicated', levels: ['Public', 'Restricted'],
  capabilities: ['text', 'tools'], maxInputBytes: 8192, toolProtocol: 'nexus-v1',
};

for (const compatible of [true, false]) {
  test('Pi 工具追加受限资料后' + (compatible ? '告知并切换到兼容部署' : '无获准部署立即停止'), async t => {
    const events = [];
    const deployments = [
      { ...base, id: 'cloud', zone: 'external' },
      { ...base, id: 'no-tools', capabilities: ['text'] },
      { ...base, id: 'wrong-protocol', toolProtocol: 'other' },
      { ...base, id: 'too-small', maxInputBytes: 32 },
      { ...base, id: 'disabled' },
    ];
    if (compatible) deployments.push({ ...base, id: 'private', model: 'v2' });
    const app = await createApp({
      async query({ code }) {
        return { code, limitCelsius: 731 };
      },
    }, device => ({
      context: () => ({ instructions: '查询温度', tools: [device] }),
      model: createAgentModel({
        revision: 'r1', selection: 'auto', deployments,
        routes: [{ purpose: 'inference', selection: 'auto', deployments: deployments.map(d => d.id) }],
        authorized: id => id !== 'disabled',
        classify: part => part.kind === 'result' ? 'Restricted' : 'Public',
        notify: notice => events.push(notice),
        async send(request) {
          events.push(request);
          if (request.parts.some(p => p.kind === 'result')) return '已取得受控结果';
          const [tool] = JSON.parse(request.parts.find(p => p.kind === 'tools').content);
          return [{ name: tool.name, id: 'a', args: { code: 'E001' } }];
        },
      }),
    }));
    t.after(() => app.close());
    await app.listen(0, '127.0.0.1');
    const response = await fetch(new URL('/probe/agent', await app.getUrl()), {
      method: 'POST', headers: { 'content-type': 'application/json' }, body: '{"code":"E001"}',
    });
    assert.equal(events[0].deployment, 'cloud');
    assert.doesNotMatch(JSON.stringify(events[0]), /731/);
    if (!compatible) {
      assert.equal(events.length, 2);
      assert.equal(events[1].type, 'model-unavailable');
      assert.match(events[1].message, /停止/);
      assert.ok(!response.ok);
      assert.doesNotMatch(await response.text(), /731/);
      return;
    }
    assert.equal(response.status, 200);
    assert.equal(events.length, 3);
    assert.equal(events[1].type, 'model-switched');
    assert.match(events[1].message, /切换/);
    assert.equal(events[2].deployment, 'private');
    assert.equal(events[2].model, 'v2');
    const history = events[2].parts.slice(-2).map(p => JSON.parse(p.content));
    assert.equal(history[0].calls[0].id, 'a');
    assert.equal(history[1].id, 'a');
    assert.equal(JSON.parse(history[1].text).limitCelsius, 731);
  });
}
