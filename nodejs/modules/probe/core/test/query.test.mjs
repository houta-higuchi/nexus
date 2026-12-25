import assert from 'node:assert/strict';
import test from 'node:test';
import { syntheticProbe } from '@nexus/probe-core';

test('合成查询只返回样本内的上限', async () => {
  assert.deepEqual(await syntheticProbe.query({ code: 'E001' }), { code: 'E001', limitCelsius: 75 });
  assert.deepEqual(await syntheticProbe.query({ code: 'E002' }), { code: 'E002', limitCelsius: null });
});
