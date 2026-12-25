import assert from 'node:assert/strict';
import test from 'node:test';
import { isProbeQuery } from '@nexus/probe-contracts';

test('仅接受单一合成编号，不允许夹带身份或超长输入', () => {
  assert.ok(isProbeQuery({ code: 'E001' }));
  for (const invalid of [null, {}, { code: 1 }, { code: 'E0001' }, { code: 'E001', user: 'fake' }]) {
    assert.equal(isProbeQuery(invalid), false);
  }
});
