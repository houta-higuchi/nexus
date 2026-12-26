import test from 'node:test';
import assert from 'node:assert/strict';
import * as knowledge from '@nexus/knowledge-core';

test('重排仅提交受限问题和候选片段，顺序必须是完整排列', async () => {
  const candidates = [{ excerpt: '阈值 75℃', id: 'original' }, { excerpt: '阈值 85℃', id: 'other' }];
  const model = {
    async invoke(input) {
      assert.deepEqual(input.required, ['rerank']);
      assert.deepEqual(input.parts, [
        { kind: 'user', level: 'Restricted', content: '温度' },
        { kind: 'document', level: 'Restricted', content: '阈值 75℃' },
        { kind: 'document', level: 'Restricted', content: '阈值 85℃' },
      ]);
      return [1, 0];
    },
  };
  assert.deepEqual(await knowledge.rerankCandidates(model, '温度', candidates), [candidates[1], candidates[0]]);
  await assert.rejects(knowledge.rerankCandidates({ invoke: async () => [1, 1] }, '温度', candidates), /重排结果无效/);
});
