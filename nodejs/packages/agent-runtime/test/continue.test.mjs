import assert from 'node:assert/strict';
import test from 'node:test';
import { continueRead } from '@nexus/agent-runtime';

test('恢复后的 Pi 一次送出完整同批结果与最新补充，保留原调用 ID', async () => {
  const requests = [];
  const calls = ['b','a'].map(id => ({ id, name: 'read', args: { id } }));
  const answer = await continueRead({
    prompt: '问题', calls, results: [{ id: 'b', text: '乙' }, { id: 'a', text: '甲' }], additions: ['白班'],
  }, '最新规则', request => { requests.push(request); return '完成'; }, new AbortController().signal);
  assert.equal(answer, '完成');
  assert.equal(requests.length, 1);
  assert.deepEqual(requests[0].messages.map(m => [m.role,m.text]), [
    ['user','问题'],['assistant',''],['result','乙'],['result','甲'],['user','白班'],
  ]);
  assert.deepEqual(requests[0].messages[1].calls, calls);
  assert.equal(requests[0].messages[2].id, 'b');
});
