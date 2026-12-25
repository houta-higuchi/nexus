import test from 'node:test';
import assert from 'node:assert/strict';
import { zipSync, strToU8 } from 'fflate';
import { tableParser, tableRows, findTableRow } from '@nexus/knowledge-core';

const file = { fileId: 'measurements', versionId: 'v2', title: '测量数据' };
const parse = (bytes, type = 'text/csv') => tableParser.parse({ ...file, bytes, type }, new AbortController().signal);

test('CSV 保存带引号、逗号与跨物理行的字段，过滤后保留原行和原值', async () => {
  const text = '\uFEFF编号,时间,压力(kPa),说明\r\n001,2024-02-29,0,"第一行,\r\n""第二行"""\r\n002,2025-01-01,75.50,=1+2\r\n';
  for (const [encoding, expected] of [['utf8', 'utf-8'], ['utf16le', 'utf-16le']]) {
    const document = await parse(Buffer.from(text, encoding));
    assert.equal(document.encoding, expected);
    const rows = [...tableRows(JSON.parse(JSON.stringify(document)))];
    assert.deepEqual(rows.map(row => [row.line, row.endLine]), [[2,3],[4,4]]);
    assert.equal(rows[0].cells[3].value, '第一行,\r\n"第二行"');
    const row = rows[1];
    assert.equal(row.versionId, 'v2');
    assert.deepEqual(row.cells.map(cell => [cell.column, cell.kind, cell.value]), [
      [1,'text','002'], [2,'date','2025-01-01'], [3,'number',75.5], [4,'text','=1+2'],
    ]);
    assert.equal(row.cells[2].raw, '75.50');
    assert.equal(row.cells[2].unit, 'kPa');
  }
  const gb = await parse(Buffer.from('b1e0bac52cb6c8cac50a453030312c3235','hex'), 'text/csv; charset=gb18030');
  assert.equal([...tableRows(gb)][0].cells[0].header, '编号');
  for (const bytes of [Buffer.from([255]), Buffer.from('x,y\na'), Buffer.from('x\n"a')]) {
    await assert.rejects(async () => parse(bytes));
  }
});

const xlsx = 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet';
function workbook(extraRows = '', extras = {}) {
  const sheet = `<worksheet><cols><col min="3" max="3" hidden="1"/></cols><sheetData>
    <row r="1"><c r="A1" t="inlineStr"><is><t>监测</t></is></c><c r="B1" s="1"/></row>
    <row r="2"><c r="A2" t="s"><v>0</v></c><c r="B2" t="s"><v>1</v></c><c r="C2" t="s"><v>2</v></c></row>
    <row r="4" hidden="1"><c r="A4" t="s"><v>3</v></c><c r="B4" s="1"><v>75.5</v></c><c r="C4" s="2"><v>45292</v></c></row>
    ${extraRows}</sheetData><mergeCells><mergeCell ref="A1:C1"/></mergeCells></worksheet>`;
  const files = {
    'xl/workbook.xml': '<workbook><sheets><sheet name="空表" state="veryHidden" r:id="x"/><sheet name="压力" r:id="y"/></sheets></workbook>',
    'xl/_rels/workbook.xml.rels': '<Relationships><Relationship Id="y" Target="/xl/worksheets/sheet1.xml"/><Relationship Id="x" Target="worksheets/sheet2.xml"/></Relationships>',
    'xl/styles.xml': '<styleSheet><numFmts><numFmt numFmtId="164" formatCode="yyyy-mm-dd"/></numFmts><cellXfs><xf/><xf numFmtId="2"/><xf numFmtId="164"/></cellXfs></styleSheet>',
    'xl/sharedStrings.xml': '<sst><si><t>编号</t></si><si><t>读数（kPa）</t></si><si><t>日期</t></si><si><t>E002</t></si></sst>',
    'xl/worksheets/sheet1.xml': sheet, 'xl/worksheets/sheet2.xml': '<worksheet><sheetData/></worksheet>',
    ...extras,
  };
  return zipSync(Object.fromEntries(Object.entries(files).map(([name, xml]) => [name, strToU8(xml)])));
}

test('XLSX 保留工作表顺序和隐藏状态、合并表头、数字格式、日期与原始单元格', async () => {
  const doc = await parse(workbook(), xlsx);
  assert.deepEqual(doc.sheets.map(s => [s.name, s.hidden]), [['空表',true],['压力',false]]);
  assert.deepEqual(doc.sheets[1].merges, ['A1:C1']);
  const [row] = tableRows(JSON.parse(JSON.stringify(doc)));
  assert.deepEqual([row.sheet, row.line, row.hidden], ['压力',4,true]);
  const [code, reading, date] = row.cells;
  assert.equal(code.value, 'E002');
  assert.deepEqual([reading.header, reading.unit, reading.value, reading.display], ['读数（kPa）','kPa',75.5,'75.50']);
  assert.deepEqual([date.column, date.hidden, date.kind, date.raw, date.value], [3,true,'date','45292','2024-01-01']);
});

test('按同一行复算双倍值，原始缓存留在解析结果，未核验的数值不进入计算或答复', async () => {
  const doc = await parse(workbook([['E001','B5*2','151'], ['E003','B6*2',''], ['E004','B7*2','171'],
    ['E005','[1]外表!B8','17']].map(([code, formula, cache], i) => {
    const n = 5 + i;
    return `<row r="${n}"><c r="A${n}" t="str"><v>${code}</v></c><c r="B${n}"><v>75.5</v></c>
      <c r="D${n}"><f>${formula}</f><v>${cache}</v></c></row>`;
  }).join('')), xlsx);
  const cells = [...tableRows(doc)].slice(1).map(row => row.cells.at(-1));
  assert.deepEqual(cells.map(c => [c.reliability, c.value]), [
    ['verified',151],['missing',null],['stale',null],['unverified',null],
  ]);
  assert.equal(cells[0].formula, '=B5*2');
  assert.equal(doc.sheets[1].rows.at(-2).cells.at(-1).raw, '171');
  assert.doesNotMatch(JSON.stringify(cells), /171/);
  assert.match(cells[1].display, /缓存缺失/);
  assert.match(cells[2].display, /缓存过期/);
});

test('直接按编号过滤大明细，仅输出一条可核验的原行，重复编号拒绝猜测', async () => {
  const body = '编号,读数,单位\n' + 'E002,45.0,kPa\n'.repeat(499_999) + 'E001,75.5,kPa\n';
  const document = await parse(Buffer.from(body));
  const hit = findTableRow(document, 'E001 读数？');
  assert.deepEqual(hit.locator, { kind:'cells', line:500001, range:'A500001:C500001', label:'CSV 第 500001 行 · 第 1–3 列' });
  assert.equal(hit.excerpt, '编号 E001 · 读数 75.5 · 单位 kPa');
  assert.equal(findTableRow(document, 'E002'), undefined);
});

test('拒绝宏、外链工作表、无效地址、文档类型声明与歧义公式', async () => {
  for (const bytes of [
    workbook('', { 'xl/vbaProject.bin': 'macro' }),
    workbook('', { 'xl/_rels/workbook.xml.rels': '<Relationships><Relationship Id="x" TargetMode="External" Target="worksheets/sheet1.xml"/></Relationships>' }),
    workbook('<row r="5"><c r="B7"><v>75</v></c></row>'),
    workbook('', { 'xl/sharedStrings.xml': '<!DOCTYPE sst><sst/>' }),
    workbook('<row r="5"><c r="B5"><x:f>B4*2</x:f><v>171</v></c></row>'),
  ]) await assert.rejects(async () => parse(bytes, xlsx));
});

test('数组公式可能在后续单元格只留下缓存，拒绝当作原始数值', async () => {
  const bytes = workbook(`<row r="5"><c r="D5"><f t="array" ref="D5:D6">B5:B6*2</f><v>151</v></c></row>
    <row r="6"><c r="D6"><v>171</v></c></row>`);
  await assert.rejects(async () => parse(bytes, xlsx));
});
