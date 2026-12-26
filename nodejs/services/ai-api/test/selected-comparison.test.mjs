import test from 'node:test';
import assert from 'node:assert/strict';
import { EvidenceBook, verifyFileAnswer, rebindFileAnswer } from '@nexus/assistant-core';
import { readSelectedClause } from '@nexus/knowledge-core';

const files = [{ fileId: 'm', versionId: 'v2' }, { fileId: 'm', versionId: 'v3' },
  { fileId: 'r', versionId: 'v1' }];

function verify(clauses, draft = facts => facts) {
  const book = new EvidenceBook('run', files);
  const facts = clauses.map((excerpt, i) => {
    const { evidenceId } = book.register('call' + i, { ...files[i], title: '手册', line: i + 1,
      blockId: 'b', parseId: 'p', parser: 'txt', excerpt });
    return { kind: 'fact', text: excerpt, evidenceIds: [evidenceId] };
  });
  return { runId: 'run', ...verifyFileAnswer(book, JSON.stringify(draft(facts)), { files, readSelectedClause }) };
}

test('按选择顺序列出各自条款与适用范围，冲突只关联已核验事实，派生时每个证据只重绑一次', () => {
  const original = verify(['P017 冷却泵 适用于一厂，压力上限为 1.25MPa。',
    'P017 冷却泵 适用于二厂，压力上限为 1.5MPa。', 'P017 冷却泵压力上限为 1.3MPa。'],
    ([first, second, third]) => [third, first, second, first]);
  const { segments, sources } = original;
  assert.deepEqual(segments.map(x => x.kind), ['fact', 'fact', 'fact', 'inference']);
  assert.match(segments[0].text, /压力上限.*1\.25MPa.*一厂/);
  assert.match(segments[1].text, /压力上限.*1\.5MPa.*二厂/);
  assert.match(segments[2].text, /1\.3MPa.*适用范围未明确/);
  assert.match(segments[3].text, /数值不同.*无法确定/);
  assert.deepEqual(segments[3].citations, segments.slice(0, 3).flatMap(s => s.citations));
  assert.deepEqual(segments[3].evidenceIds, sources.map(([id]) => id));
  const rebound = rebindFileAnswer(new EvidenceBook('new', files), files, original);
  assert.deepEqual(rebound.map(x => x.versionId), ['v2', 'v3', 'v1']);
});

test('遗漏或篡改一项只列已核验事实，标明缺证位置，不以剩余依据代表整组', () => {
  const { segments, sources } = verify(['E014 适用于旧机组，上限为 70℃。',
    'E014 上限为 75℃。', 'E014 上限为 70℃。'],
    ([first, second, third]) => [first, { ...second, text: 'E014 上限为 85℃。' }, third]);
  assert.deepEqual(segments.map(s => s.kind), ['fact', 'fact', 'gap']);
  assert.match(segments[0].text, /旧机组/);
  assert.match(segments[2].text, /第 2 项.*证据不足/);
  assert.doesNotMatch(JSON.stringify(segments), /85℃|一致/);
  assert.equal(sources.length, 2);
});

test('不同单位、部件或指标不能凭数字相同推导一致性', () => {
  for (const line of ['冷却泵保养周期为 30小时。', '水泵保养周期为 30天。', '冷却泵检修周期为 30天。']) {
    const { segments } = verify(['冷却泵保养周期为 30天。', line, '冷却泵保养周期为 30天。']);
    assert.deepEqual(segments.map(s => s.kind), ['fact', 'fact', 'fact', 'gap']);
    assert.match(segments[3].text, /无法直接比较/);
  }
});
