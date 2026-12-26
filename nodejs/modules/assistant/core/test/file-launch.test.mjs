import { test } from 'node:test';
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { isFileLaunch } from '@nexus/assistant-core';

test('可信签发接受同一文件不同版本，拒绝未经去重、缺少版本或超限的选择', () => {
  const version = () => ({ fileId: randomUUID(), versionId: randomUUID() });
  const v2 = version();
  const v3 = { ...v2, versionId: randomUUID() };
  const ten = [v2, v3, ...Array.from({ length: 8 }, version)];
  const valid = items => isFileLaunch({ requestId: randomUUID(), assistantId: 'manual', items });
  assert.equal(valid(ten), true);
  assert.equal(valid([v3]), true);
  for (const invalid of [[], [v2, v3, v2], [v3, { fileId: v2.fileId }], [...ten, version()]]) {
    assert.equal(valid(invalid), false);
  }
});
