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

test('Markdown 只引用正文，邻接标题和原始空行仍有可靠行号，不采纳代码或伪标题', async () => {
  const { textParser } = await import('@nexus/knowledge-core');
  const read = text => textParser.parse({ ...version, title: '手册.md', type: 'text/markdown', bytes: Buffer.from(text) });
  const doc = read('# 旧章节\r\n~~~txt\n# 示例\rE001 上限为 99℃。\n~~~\r\n## 泵组\r\n\r\nE001 上限为 75℃。\n');
  assert.deepEqual(doc.lines.slice(5), ['## 泵组', '', 'E001 上限为 75℃。', '']);
  const result = (await searchSelectedText(doc, 'E001 上限', permit)).source;
  assert.equal(result.line, 8);
  assert.equal(result.first, 6);
  assert.equal(result.excerpt, 'E001 上限为 75℃。');
  assert.equal((await searchSelectedText(read('```\nE001 上限为 99℃。'), 'E001 上限', permit)).source, undefined);
  const distant = read('# 过远的标题\n其他内容\nE001 上限为 75℃。');
  assert.equal((await searchSelectedText(distant, 'E001 上限', permit)).source.first, 3);
});

test('标题到条款超过百行或 64 KiB 时仅标出条款，TXT 中的井号没有标题语义', async () => {
  const { textParser } = await import('@nexus/knowledge-core');
  const excerpt = 'E001 上限为 75℃。';
  async function position(text, type = 'text/markdown') {
    const doc = textParser.parse({ ...version, title: '手册', type, bytes: Buffer.from(text + excerpt) });
    const { first, line } = (await searchSelectedText(doc, 'E001 上限', permit)).source;
    return [first, line];
  }
  assert.deepEqual(await position('# 阈值\n', 'text/plain'), [2, 2]);
  assert.deepEqual(await position('# 阈值' + '\n'.repeat(99)), [1, 100]);
  assert.deepEqual(await position('# 阈值' + '\n'.repeat(100)), [101, 101]);
  const title = '# ' + 'x'.repeat(65536 - 2 - Buffer.byteLength(excerpt));
  assert.deepEqual(await position(title + '\n'), [1, 2]);
  assert.deepEqual(await position(title + '℃\n'), [2, 2]);
});

test('比较条款保留完整编号、部件和指标，定位原始版本中唯一的适用条款', async () => {
  const clause = 'P017 冷却泵 适用于一厂，压力上限为 1.25MPa。';
  const doc = manual('P0170 排水泵压力上限为 9MPa。\n\n' + clause + '\r\nP017 冷却泵温度上限为 60℃。');
  for (const question of ['比较 P017 冷却泵的压力上限和适用范围', '对比冷却泵压力上限', 'p017 压力上限有何差异？']) {
    const { source } = await searchSelectedText(doc, question, permit);
    assert.equal(source?.line, 3, question);
    assert.equal(source.excerpt, clause);
  }
  for (const question of ['P017 冷却泵上限', 'P017 油泵压力上限', '冷却泵压力下限', 'P017 压力上限事故原因']) {
    assert.equal((await searchSelectedText(doc, question, permit)).source, undefined, question);
  }
});

test('两版手册使用旧条款格式，不能把同标题下的温度当成压力或漏掉不明确的范围', async () => {
  const doc = manual('E001 适用于旧机组，上限为 70℃。\nE002 上限为 85℃。');
  const query = '比较两版手册的 E001 上限';
  assert.equal((await searchSelectedText(doc, query, permit)).source?.line, 1);
  const wrong = manual('BS-9 E001 压力泵\nE001 上限为 70℃。');
  assert.equal((await searchSelectedText(wrong, 'BS-9 E001 压力上限', permit)).source, undefined);
});

test('不匹配指标与单位、超长编号、否定或推测性的原文不作为已核验数值', async () => {
  for (const line of ['P017 压力上限为 5℃。', 'P017 保养周期为 5MPa。', 'P017 预计压力上限为 5MPa。',
    'P017 未确认压力上限为 5MPa。', 'P017 压力上限为 5小时。', 'P'.repeat(1024) + '017 压力上限为 5MPa。']) {
    assert.equal((await searchSelectedText(manual(line), '比较上限', permit)).source, undefined, line);
  }
});

test('指定文本按更正后的编号查证，保留输出要求与业务限定', async () => {
  const doc = manual('E002 上限为 85℃。\nE001 上限为 75℃。');
  const original = ' 上限\n更正为 E001\n仅列出条款';
  const result = await searchSelectedText(doc, original, permit);
  assert.equal(result.original, original);
  assert.equal(result.source?.line, 2);
  for (const extra of ['事故原因', '电压', 'BS-9', 'E002', '冷却泵']) {
    assert.equal((await searchSelectedText(doc, original + '\n' + extra, permit)).source, undefined);
  }
});
