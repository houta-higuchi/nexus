import assert from 'node:assert/strict';
import test from 'node:test';
import { isModelSelection } from '@nexus/model-contracts';

test('模型选择只接受既定模式或单个模型标识', () => {
  for (const value of ['auto', 'fast', 'deep', { model: 'x' }]) assert.ok(isModelSelection(value));
  for (const value of ['x', null, {}, { model: '' }, { model: 'x', deployment: 'external' }]) {
    assert.equal(isModelSelection(value), false);
  }
});
