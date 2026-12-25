import assert from 'node:assert/strict';
import test from 'node:test';
import { zipSync, strToU8 } from 'fflate';
import * as knowledge from '@nexus/knowledge-core';

function parse(type, bytes) {
  return knowledge.structuredParser.parse({
    fileId: 'limits', versionId: 'v5', title: '阈值', type, bytes,
  }, AbortSignal.timeout(5000));
}

test('Markdown 保留标题路径、围栏代码和物理行号，长行分块跨界仍可定位，TXT 不解释标记', () => {
  const bytes = Buffer.from(['# 机组', '', '## 温控', '```', '# 示例', 'E001 上限为 99℃。', '```',
    '资料。'.repeat(255) + 'E001 上限为 75℃。'].join('\r\n'));
  const md = parse('text/markdown', bytes);
  assert.equal(md.blocks.find(b => b.text === '# 示例').kind, 'code');
  assert.ok(md.blocks.filter(b => b.position.line === 8).length > 1);
  const found = knowledge.findStructuredLimit(md, 'E001 上限？');
  assert.equal(found.excerpt, 'E001 上限为 75℃。');
  assert.deepEqual(found.locator, { kind: 'lines', line: 8, headings: ['机组', '温控'],
    label: '机组 / 温控 · 第 8 行' });
  const txt = parse('text/plain', Buffer.from('# 手册\r\rE001 上限为 78℃。'));
  assert.deepEqual(knowledge.findStructuredLimit(txt, 'E001 上限？').locator,
    { kind: 'lines', line: 3, headings: [], label: '第 3 行' });
});

const office = 'application/vnd.openxmlformats-officedocument.';
const docx = office + 'wordprocessingml.document';
const pptx = office + 'presentationml.presentation';

test('Word 保留章节、原段落序号、列表层级和表格内坐标，不从分页标记推测页码', () => {
  const paragraph = (text, style = '') => '<w:p><w:pPr>' + style + '</w:pPr><w:r><w:t>' + text + '</w:t></w:r></w:p>';
  const bytes = zipSync({ 'word/document.xml': strToU8('<w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body>' +
    paragraph('机房', '<w:pStyle w:val="Heading1"/>') + paragraph('阈值', '<w:outlineLvl w:val="1"/>') +
    '<w:p/>' + paragraph('高温', '<w:numPr><w:ilvl w:val="1"/><w:numId w:val="8"/></w:numPr>') +
    paragraph('E001</w:t><w:lastRenderedPageBreak/><w:t> 上限为 75℃。') +
    '<w:tbl><w:tr><w:tc>' + paragraph('冷却') + '</w:tc><w:tc>' + paragraph('E002 上限为 68℃。') +
    '</w:tc></w:tr></w:tbl></w:body></w:document>') });
  const doc = parse(docx, bytes);
  assert.deepEqual(doc.blocks.map(b => b.kind), ['heading', 'heading', 'list', 'text', 'cell', 'cell']);
  assert.deepEqual(doc.blocks[2].list, { id: '8', level: 1 });
  assert.deepEqual(knowledge.findStructuredLimit(doc, 'E001 上限？').locator,
    { kind: 'section', headings: ['机房', '阈值'], paragraph: 5, label: '机房 / 阈值 · 第 5 段' });
  assert.deepEqual(knowledge.findStructuredLimit(doc, 'E002 上限？').locator,
    { kind: 'section', headings: ['机房', '阈值'], paragraph: 1, table: 1, row: 1, column: 2,
      label: '机房 / 阈值 · 表 1 第 1 行第 2 列 · 第 1 段' });
});

test('PPTX 按演示关系获取乱序页面，保留组内对象标识和名称', () => {
  const slide = text => strToU8('<p:sld><p:cSld><p:spTree><p:grpSp><p:sp><p:nvSpPr><p:cNvPr id="9" name="阈值框"/></p:nvSpPr>' +
    '<p:txBody><a:p><a:r><a:t>' + text + '</a:t></a:r></a:p></p:txBody></p:sp></p:grpSp></p:spTree></p:cSld></p:sld>');
  const bytes = zipSync({
    'ppt/presentation.xml': strToU8('<p:presentation><p:sldIdLst><p:sldId r:id="b"/><p:sldId r:id="a"/></p:sldIdLst></p:presentation>'),
    'ppt/_rels/presentation.xml.rels': strToU8('<Relationships><Relationship Id="a" Target="slides/slide1.xml"/>' +
      '<Relationship Id="b" Target="slides/slide2.xml"/></Relationships>'),
    'ppt/slides/slide1.xml': slide('E003 上限为 80℃。'),
    'ppt/slides/slide2.xml': slide('封面'),
  });
  const doc = parse(pptx, bytes);
  assert.deepEqual(doc.blocks.map(b => b.text), ['封面', 'E003 上限为 80℃。']);
  assert.deepEqual(knowledge.findStructuredLimit(doc, 'E003 上限？').locator,
    { kind: 'slide', page: 2, objectId: 9, objectName: '阈值框', label: '第 2 张幻灯片 · 对象 9 阈值框' });
});

test('拒绝重复阈值和无效格式，异常包、外部关系、宏和非法编码不能产生原文', () => {
  const doc = parse('text/plain', Buffer.from('E001 上限为 75℃。E001 上限为 79℃。'));
  assert.equal(knowledge.findStructuredLimit(doc, 'E001 上限？'), undefined);
  assert.throws(() => parse('text/markdown', Buffer.from([255])));
  assert.throws(() => parse(docx, Buffer.from('PK')));
  const document = strToU8('<w:document><w:body><w:p><w:r><w:t>手册</w:t></w:r></w:p></w:body></w:document>');
  assert.throws(() => parse(docx, zipSync({ 'word/document.xml': document, 'word/vbaProject.bin': strToU8('') })));
  assert.throws(() => parse(pptx, zipSync({
    'ppt/presentation.xml': strToU8('<p:presentation><p:sldIdLst><p:sldId r:id="a"/></p:sldIdLst></p:presentation>'),
    'ppt/_rels/presentation.xml.rels': strToU8('<Relationships><Relationship Id="a" Target="slides/slide1.xml" TargetMode="External"/></Relationships>'),
    'ppt/slides/slide1.xml': strToU8('<p:sld/>'),
  })));
});
