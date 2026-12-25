import test from 'node:test';
import assert from 'node:assert/strict';
import { EvidenceBook } from '@nexus/assistant-core';

const file = { fileId: 'sample-manual', versionId: 'v3' };
const source = {
  ...file, title: '合成手册', line: 3, blockId: 'line-3', parser: 'text-lines-v1', parseId: 'parse3',
  excerpt: 'E001 上限为 75℃。',
};
const inference = '超过上限可能触发报警，实际原因仍需现场记录核实。';

test('逐条查验，拒绝错值、错单位、错号、缺证、未知和跨执行引用，推断保留限制并复用编号', () => {
  const book = new EvidenceBook('r1', [file]);
  const { evidenceId } = book.register('read', source);
  const foreign = new EvidenceBook('r2', [file]).register('read', source);
  const fact = { kind: 'fact', text: source.excerpt, evidenceIds: [evidenceId] };
  const inferenceClaim = { ...fact, kind: 'inference', text: inference };
  const errors = [
    { ...fact, text: 'E001 上限为 85℃。' }, { ...fact, text: 'E001 上限为 75℉。' },
    { ...fact, text: 'E002 上限为 75℃。' }, { ...fact, evidenceIds: [] },
    { ...fact, evidenceIds: ['unknown'] }, { ...fact, evidenceIds: [foreign.evidenceId] },
    { ...inferenceClaim, text: 'E001 的报警原因一定是高温。' },
  ];
  const claims = book.verify(JSON.stringify([fact, ...errors, inferenceClaim]));
  assert.equal(claims[0].kind, 'fact');
  assert.equal(claims[0].text, fact.text);
  assert.deepEqual(claims[0].citations, [{ evidenceId, number: 1 }]);
  assert.equal(claims.length, errors.length + 2);
  for (const rejected of claims.slice(1, -1)) {
    assert.equal(rejected.kind, 'gap');
    assert.deepEqual(rejected.evidenceIds, []);
    assert.match(rejected.text, /证据不足/);
  }
  assert.equal(claims.at(-1).kind, 'inference');
  assert.equal(claims.at(-1).text, inference);
  assert.deepEqual(claims.at(-1).citations, claims[0].citations);
  assert.throws(() => book.register('old', { ...source, versionId: 'v2' }));
});
