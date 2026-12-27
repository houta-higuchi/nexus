import test from 'node:test';
import assert from 'node:assert/strict';
import { parseText, findAlarmLimit } from '@nexus/knowledge-core';

test('行定位保留空行和原文，精确查号排除邻近编号和未载明的原因', () => {
  const file = { fileId: 'sample-manual', versionId: 'v3', title: '合成手册' };
  const document = parseText(file, '手册\r\nE002 上限为 85℃。\r\n\r\nE001 上限为 75℃。');
  const source = findAlarmLimit(document, '请问E001的上限是多少');
  assert.equal(source.line, 4);
  assert.equal(source.excerpt, 'E001 上限为 75℃。');
  assert.equal(source.versionId, 'v3');
  assert.equal(findAlarmLimit(document, 'E001').line, 4);
  assert.equal(findAlarmLimit(document, 'E002上限').line, 2);
  for (const question of ['E0010上限', 'BE001上限', 'E001 的事故原因', 'E001 和 E002 上限']) {
    assert.equal(findAlarmLimit(document, question), undefined);
  }
});

test('Markdown 注释不成为证据或扩大摘录额度，可见条款沿用原行', () => {
  const file = { fileId: 'manual', versionId: 'v3', title: '手册' };
  const text = 'E001 上限为 75℃。';
  const document = parseText(file, '<!--\nE002 上限为 85℃。\n' + '旧'.repeat(300) + '\n-->\n' + text, true);
  assert.equal(findAlarmLimit(document, 'E002'), undefined);
  const source = findAlarmLimit(document, 'E001');
  assert.equal(source.line, 5);
  assert.equal(source.excerpt, text);
  assert.equal(document.lines.join(''), text);
});
