import assert from 'node:assert/strict';
import test from 'node:test';
import { computeMembership } from '@nexus/knowledge-core';

const base = {
  id: 'factory', name: '设备资料', policy: 'current',
  rules: [
    { id: 'docs', revision: 1, directory: { id: 'production', subtree: true },
      tags: { match: 'all', ids: ['north', 'guide'] }, types: ['pdf', 'txt'] },
    { id: 'forms', revision: 2, tags: { match: 'any', ids: ['record', 'form'] } },
  ],
  include: ['extra', 'duplicate', 'except'], exclude: ['except', 'retired'],
};
const sample = {
  origin: 'file', type: 'pdf', directories: [['production', 'line']], tags: ['north', 'guide'],
  current: 'v3', formal: 'v2', versions: ['v1', 'v2', 'v3'],
};
function file(fileId, override = {}) {
  return { ...sample, fileId, ...override };
}

test('受控配置按目录子树、标签和类型取交集，跨规则并集，加显式文件后应用排除', () => {
  const files = [
    file('guide'), file('only-one-tag', { tags: ['guide'] }), file('wrong-type', { type: 'jpg' }),
    file('other-tree', { directories: [['assembly', 'line']] }), file('record', { tags: ['form'] }),
    file('extra', { tags: [] }), file('duplicate'), file('except'), file('retired'),
  ];
  assert.deepEqual(computeMembership(base, files).map(m => m.fileId), ['guide', 'record', 'extra', 'duplicate']);
  assert.deepEqual(computeMembership({ ...base, rules: [], include: [] }, files), []);
});

test('同一文件移除目录和标签，最后一个关联消失才退出。正式、固定与当前版本不隐式回退', () => {
  const rule = (id) => ({ id, revision: 2, directory: { id, subtree: false } });
  const config = { ...base, rules: [rule('line'), rule('backup'), base.rules[1]] };
  const doc = file('manual', { directories: [['production', 'line'], ['backup']], tags: ['form'] });
  const members = (policy = 'current') => computeMembership({ ...config, policy }, [doc]);
  const current = members();
  assert.equal(current.length, 1);
  assert.deepEqual(current[0].sources, [
    { ruleId: 'line', revision: 2 }, { ruleId: 'backup', revision: 2 }, { ruleId: 'forms', revision: 2 },
  ]);
  assert.equal(current[0].versionId, 'v3');
  assert.equal(members('formal')[0].versionId, 'v2');
  assert.equal(members({ fixed: { manual: 'v1' } })[0].versionId, 'v1');
  assert.deepEqual(members({ fixed: { manual: 'missing' } }), []);
  doc.formal = undefined;
  assert.deepEqual(members('formal'), []);
  doc.directories.pop();
  assert.deepEqual(members()[0].sources.map(s => s.ruleId), ['line', 'forms']);
  doc.tags = [];
  assert.deepEqual(members()[0].sources.map(s => s.ruleId), ['line']);
  doc.directories = [['line', 'child']];
  assert.deepEqual(members(), []);
});

test('同一文件 ID 重复出现也只形成一个成员。规则与显式加入都保留', () => {
  const result = computeMembership(base, [file('duplicate'), file('duplicate')]);
  assert.deepEqual(result, [{
    fileId: 'duplicate', versionId: 'v3',
    sources: [{ ruleId: 'docs', revision: 1 }, { explicit: true }],
  }]);
});
