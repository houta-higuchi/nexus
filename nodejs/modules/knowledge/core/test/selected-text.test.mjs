import test from 'node:test';
import assert from 'node:assert/strict';
import { parseText, searchSelectedText } from '@nexus/knowledge-core';

const version = { fileId: 'manual', versionId: 'v3' };
const manual = text => parseText({ ...version, title: '手册' }, text);
const permit = async () => [version];

test('保留原问题，只有完整报警编号可以直接命中，型号和其他编号不得丢失', async () => {
  const doc = manual('E002 上限为 85℃。\r\n\r\nE001 上限为 75℃。');
  const question = '请问 e001 的温度上限是多少？';
  const result = await searchSelectedText(doc, question, permit);
  assert.equal(result.original, question);
  assert.equal(result.source.line, 3);
  assert.equal((await searchSelectedText(doc, 'E002 阈值', permit)).source.line, 1);
  for (const q of ['E0010上限', 'BE001上限', 'E001-A上限', 'BS-90 E001上限', 'E001 E002上限',
    'E001 的事故原因', '图纸上 E001 上限开关接线方式？']) {
    assert.equal((await searchSelectedText(doc, q, permit)).source, undefined, q);
  }
});

test('中文词法按条目匹配，关键词可分开或换序，型号、报警编号必须完整一致', async () => {
  const doc = manual('BS-90 E001 冷却泵轴承\nE001 上限为 90℃。\n' +
    'BS-9 E002 冷却泵轴承\nE002 上限为 85℃。\n' +
    'BS-9 E001 冷却泵轴承\nE001 上限为 75℃。\n' +
    'BS-9 E004 电机绕组\nE004 上限为 70℃。');
  const query = '请核对 bs-9 的 E001 轴承冷却泵温度上限';
  const result = await searchSelectedText(doc, query, permit);
  assert.equal(result.original, query);
  assert.equal(result.source.line, 6);
  assert.equal(result.source.excerpt, 'E001 上限为 75℃。');
  assert.equal(result.source.versionId, 'v3');
  assert.equal((await searchSelectedText(doc, '绕组的温度上限是多少？', permit)).source.line, 8);
  assert.equal((await searchSelectedText(doc, '电机绕组', permit)).source.line, 8);
  for (const q of ['冷却泵上限', 'BS-9 E001 电机上限', 'BS-9 E001 冷却管上限', 'BS-99 E001 上限']) {
    assert.equal((await searchSelectedText(doc, q, permit)).source, undefined, q);
  }
});

test('补全须仍获准同文件同版本，邻段不得跨标题或串用另一报警码', async () => {
  const header = 'BS-9 E001 冷却泵轴承\n';
  const clause = 'E001 上限为 75℃。';
  const query = '冷却泵轴承上限';
  for (const versions of [[], [{ ...version, fileId: 'other' }], [{ ...version, versionId: 'v4' }]]) {
    await assert.rejects(searchSelectedText(manual(header + clause), query, async () => versions), /权限/);
  }
  for (const body of ['', 'E002 上限为 85℃。', '另一条目\n' + clause, '\n' + clause, 'E0010 上限为 55℃。']) {
    assert.equal((await searchSelectedText(manual(header + body), query, permit)).source, undefined);
  }
});

test('报警编号不能被当成型号，禁止从含两个不同报警码的标题补全', async () => {
  const doc = manual('E002 E001 冷却泵\nE001 上限为 75℃。');
  assert.equal((await searchSelectedText(doc, 'E002 冷却泵上限', permit)).source, undefined);
});

test('温度关键词可命中唯一独立条款，额外限定和歧义均不能忽略', async () => {
  const clause = 'E001 上限为 75℃。';
  const doc = manual(clause);
  assert.equal((await searchSelectedText(doc, '温度上限是多少？', permit)).source.line, 1);
  assert.equal((await searchSelectedText(doc, '请核实手册中 E001 的报警阈值', permit)).source.line, 1);
  assert.equal((await searchSelectedText(doc, '电机温度上限', permit)).source, undefined);
  assert.equal((await searchSelectedText(manual(clause + '\nE002 上限为 80℃。'), '温度上限', permit)).source, undefined);
});
