import assert from 'node:assert/strict';
import test from 'node:test';
import { createModelSession } from '@nexus/model-core';

function deployment(id, overrides = {}) {
  return {
    id, provider: 'synthetic', model: id, zone: 'private',
    levels: ['Public', 'Internal', 'Confidential'], capabilities: ['text'],
    maxInputBytes: 8192, ...overrides,
  };
}
const question = { kind: 'user', content: 'E001', level: 'Public' };
const options = {
  revision: 'v1', purpose: 'inference', selection: 'auto',
  routes: [
    { purpose: 'summary', selection: 'auto', deployments: ['brief'] },
    { purpose: 'inference', selection: 'auto', deployments: ['quick', 'full'] },
    { purpose: 'inference', selection: 'fast', deployments: ['quick'] },
    { purpose: 'inference', selection: 'deep', deployments: ['full'] },
    { purpose: 'inference', selection: { model: 'brief' }, deployments: ['brief'] },
  ],
  deployments: [deployment('quick'), deployment('full', { capabilities: ['text', 'vision'] }), deployment('brief')],
  authorized: () => true, send: async request => request.deployment, notify() {},
};

test('用途及获准模式决定候选顺序，模型能力和部署授权限制实际调用', async () => {
  const invoke = (changes, required = []) =>
    createModelSession({ ...options, ...changes }).invoke({ parts: [question], required });
  assert.equal(await invoke({ purpose: 'summary' }), 'brief');
  assert.equal(await invoke({ selection: 'fast' }), 'quick');
  assert.equal(await invoke({ selection: 'deep' }), 'full');
  assert.equal(await invoke({ selection: { model: 'brief' } }), 'brief');
  assert.equal(await invoke({}, ['vision']), 'full');
  assert.equal(await invoke({ authorized: id => id !== 'quick' }), 'full');
  await assert.rejects(invoke({ selection: { model: 'quick' } }), { code: 'MODEL_UNAVAILABLE' });
  await assert.rejects(invoke({ authorized: () => false }), { code: 'MODEL_UNAVAILABLE' });
  await assert.rejects(invoke({ selection: 'fast' }, ['vision']), { code: 'MODEL_UNAVAILABLE' });
});

test('混合片段逐一满足目标策略，显式放行仍不能越过等级边界', async () => {
  const levels = ['Public', 'Internal', 'Confidential', 'Restricted', 'Unclassified'];
  const run = (...parts) => createModelSession({
    ...options,
    routes: [{ purpose: 'inference', selection: 'auto', deployments: ['outside', 'inside', 'special'] }],
    deployments: [
      deployment('outside', { zone: 'external', levels, capabilities: ['text', 'vision'] }),
      deployment('inside', { levels, capabilities: ['text', 'vision'] }),
      deployment('special', { zone: 'dedicated', levels: ['Public', 'Restricted'] }),
    ],
  }).invoke({ parts: [question, ...parts] });
  const part = (kind, level) => ({ kind, content: '合成资料', level });
  assert.equal(await run(part('system', 'Internal')), 'outside');
  assert.equal(await run(part('memory', 'Confidential')), 'inside');
  assert.equal(await run(part('document', 'Restricted')), 'special');
  assert.equal(await run(part('media', undefined)), 'inside');
  assert.equal(await run(part('assistant', 'unknown')), 'inside');
  await assert.rejects(run(part('document', 'Restricted'), part('system', 'Internal')), { code: 'MODEL_UNAVAILABLE' });
  await assert.rejects(run(part('document', 'Restricted'), part('memory', undefined)), { code: 'MODEL_UNAVAILABLE' });
});

test('会话固定修订及已切换的部署，授权和输入窗口每轮重查', async () => {
  const deployments = [
    deployment('quick', { zone: 'external', levels: ['Public'] }),
    deployment('full', { maxInputBytes: 100 }),
  ];
  const notices = [];
  let allowed = true;
  const session = createModelSession({
    ...options, deployments, authorized: id => id === 'quick' || allowed,
    notify: notice => notices.push(notice.type),
  });
  const parts = [question, { kind: 'memory', content: '内部', level: 'Internal' }];
  const invoke = () => session.invoke({ parts: [question] });
  assert.equal(await invoke(), 'quick');
  deployments[0].levels.push('Internal');
  assert.equal(await session.invoke({ parts }), 'full');
  assert.equal(await invoke(), 'full');
  allowed = false;
  await assert.rejects(session.invoke({ parts }), { code: 'MODEL_UNAVAILABLE' });
  allowed = true;
  await assert.rejects(session.invoke({ parts: [{ ...parts[1], content: '长'.repeat(50) }] }),
    { code: 'MODEL_UNAVAILABLE' });
  assert.deepEqual(notices, ['model-switched', 'model-unavailable', 'model-unavailable']);
});

test('推理携带媒体时自动要求视觉能力，取消时不向任何目标出站', async () => {
  const sent = [];
  const session = createModelSession({ ...options, send: async request => sent.push(request.deployment) });
  await session.invoke({ parts: [question, { kind: 'media', content: '合成图像', level: 'Public' }] });
  await assert.rejects(session.invoke({ parts: [question] }, AbortSignal.abort()), { name: 'AbortError' });
  assert.deepEqual(sent, ['full']);
});
