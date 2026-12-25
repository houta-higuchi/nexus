import { strToU8, zipSync } from 'fflate';
import test from 'node:test';
import assert from 'node:assert/strict';
import { dailyTemperatures, tableParser } from '@nexus/knowledge-core';

const query = { device: 'E001', start: '2026-01-01', endExclusive: '2026-01-04' };
const signal = new AbortController().signal;
const file = { fileId: 'measurements', versionId: 'v7' };
function prepare(text, conditions = query) {
  const source = {
    now: () => 1000,
    allows: async () => true,
    open: async () => ({ id: 'manifest', cutoff: 1000, expiresAt: 2000, total: 1 }),
    page: async (id, offset) => ({ id, offset, items: [{ ...file, matches: 2 }], end: true }),
    read: async () => tableParser.parse({ ...file, title: '日温', type: typeof text === 'string'
      ? 'text/csv' : 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet', bytes: Buffer.from(text) }, signal),
  };
  return dailyTemperatures(source, conditions, signal, async () => true);
}

test('上海自然日按左闭右开取值，按日排序保留物理行，整数百分之一摄氏度避免累计误差', async () => {
  const result = await prepare('设备,日期,温度(℃)\nE002,2026-01-01,99\nE001,2026-01-04,5\n' +
    'E001,2026-01-02,-0.29\n\nE001,2026-01-01,0.10\nE001,2026-01-03,0.20');
  assert.deepEqual(result.conditions, { ...query, offset: '+08:00', dateFormat: 'YYYY-MM-DD', unit: '℃' });
  assert.deepEqual(result.days.map(d => [d.date, d.hundredths, d.source.line, d.source.range]), [
    ['2026-01-01', 10, 6, 'A6:C6'], ['2026-01-02', -29, 4, 'A4:C4'], ['2026-01-03', 20, 7, 'A7:C7'],
  ]);
  assert.equal(result.days[0].source.versionId, 'v7');
  assert.equal(result.days[0].source.fileId, 'measurements');
  assert.equal(result.days[0].source.parseId.length, 64);
  assert.equal(result.manifest.coverage.duplicates, 1);
});

test('复算 Excel B 列乘二，只使用缓存一致值，过期和缺行均不填零', async () => {
  const sheet = `<worksheet><sheetData>
    <row r="1"><c r="A1" t="str"><v>设备</v></c><c r="B1" t="str"><v>原值</v></c>
      <c r="C1" t="str"><v>温度(℃)</v></c><c r="D1" t="str"><v>日期</v></c></row>
    <row r="4"><c r="A4" t="str"><v>E001</v></c><c r="B4"><v>10.21</v></c>
      <c r="C4"><f>B4*2</f><v>20.42</v></c><c r="D4" t="d"><v>2026-01-01</v></c></row>
    <row r="6"><c r="A6" t="str"><v>E001</v></c><c r="B6"><v>11</v></c>
      <c r="C6"><f>B6*2</f><v>27</v></c><c r="D6" t="d"><v>2026-01-03</v></c></row>
  </sheetData></worksheet>`;
  const book = zipSync({
    'xl/workbook.xml': strToU8('<workbook><sheets><sheet name="温度表" r:id="x"/></sheets></workbook>'),
    'xl/_rels/workbook.xml.rels': strToU8('<Relationships><Relationship Id="x" Target="worksheets/sheet.xml"/></Relationships>'),
    'xl/worksheets/sheet.xml': strToU8(sheet),
  });
  const result = await prepare(book);
  assert.deepEqual(result.days.map(d => [d.hundredths, d.source?.reliability]), [
    [2042, 'verified'], [null, undefined], [null, 'stale'],
  ]);
  assert.equal(result.days[0].source.sheet, '温度表');
  assert.equal(result.days[2].source.range, 'A6:D6');
});

test('重复日、单位不明、过高精度或非法日期不能推断口径', async () => {
  const header = '设备,日期,温度(℃)\n';
  for (const row of ['E001,2026-02-29,2', 'E001,01/01/2026,2', 'E001,2026-01-01,1.001',
    'E001,2026-01-01,1\nE001,2026-01-01,2']) assert.equal(await prepare(header + row), null);
  assert.equal(await prepare(header), null);
  assert.equal(await prepare('设备,日期,温度(℉)\nE001,2026-01-01,2'), null);
  await assert.rejects(prepare(header, { ...query, start: '2026-01-04' }), RangeError);
});
