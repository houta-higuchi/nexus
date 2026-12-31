import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import test from 'node:test';
import * as knowledge from '@nexus/knowledge-core';

const root = process.env.NEXUS_PAGE_READER;
test('同版 PDF 可重复定位到第 32 页，图片保留原图区域和识别限制', {
  skip: !root && '需要本地解析进程',
}, async () => {
  const python = root + '/.venv/bin/python';
  const parser = knowledge.createPageParser({ python, script: root + '/reader.py', tessdata: process.env.TESSDATA_PREFIX });
  for (const [format, type, page] of [['pdf','application/pdf',32], ['png','image/png',1], ['jpeg','image/jpeg',1]]) {
    const bytes = execFileSync(python, [root + '/sample.py', format]);
    const input = { fileId: 'file', versionId: 'v3', title: '手册', type, bytes };
    const doc = await parser.parse(input, AbortSignal.timeout(15000));
    const result = knowledge.findPageLimit(doc, 'E001 上限是多少？');
    assert.equal(result.versionId, 'v3');
    assert.equal(result.locator.page, page);
    assert.equal(result.locator.precision, 'region');
    assert.equal(result.locator.method, page === 32 ? 'text' : 'ocr');
    assert.equal(result.excerpt, page === 32 ? 'E001 上限为 75℃。' : 'E001 75.5 kPa');
    assert.equal(result.locator.kind, page === 32 ? 'page' : 'image');
    assert.deepEqual(result.locator.rect.length, 4);
    assert.match(knowledge.pagePreview(doc, page), /^iVBOR/);
    assert.equal(knowledge.findPageLimit(doc, 'E001 事故原因？'), undefined);
    assert.equal(knowledge.findPageLimit(doc, 'E003 上限是多少？'), undefined);
    if (page === 32) {
      const again = await parser.parse(input, AbortSignal.timeout(15000));
      assert.deepEqual(knowledge.findPageLimit(again, 'E001'), result);
      await assert.rejects(parser.parse({ ...input, type: 'image/jpeg' }, AbortSignal.timeout(5000)));
    }
  }
});

test('首批 PDF 解析拒绝没有可靠文字的纯扫描件', { skip: !root && '需要本地解析进程' }, async () => {
  const python = root + '/.venv/bin/python';
  const parser = knowledge.createPageParser({ python, script: root + '/reader.py', tessdata: '' });
  const bytes = execFileSync(python, ['-I', root + '/sample.py', 'scan']);
  await assert.rejects(parser.parse({ fileId: 'file', versionId: 'v3', title: '扫描件',
    type: 'application/pdf', bytes }, AbortSignal.timeout(15000)), knowledge.UnsupportedFormat);
});

test('首批 PDF 只有可定位的文字能成为依据，缺少覆盖信息时拒绝使用', () => {
  const doc = {
    fileId: 'manual', versionId: 'v3', title: '设备手册', kind: 'page', parseId: 'p',
    pages: [{ blocks: [{ text: 'E001 上限为 75℃。', method: 'text', rect: [0, 0, 1, 1] }] }],
  };
  const page = doc.pages[0];
  assert.equal(knowledge.findPageLimit(doc, 'E001'), undefined);
  page.coverage = 'none';
  assert.equal(knowledge.findPageLimit(doc, 'E001').excerpt, 'E001 上限为 75℃。');
  assert.equal(knowledge.findPageLimit(doc, '图纸上 E001 上限开关接线方式？'), undefined);
  assert.equal(knowledge.findPageLimit(doc, '最新 E001 上限？\n仅列出条款')?.excerpt, 'E001 上限为 75℃。');
  assert.equal(knowledge.findPageLimit(doc, '请核实手册中 E001 的上限，简短回答')?.excerpt, 'E001 上限为 75℃。');
  for (const coverage of ['none', 'graphics']) {
    page.coverage = coverage;
    for (const query of ['E001-A 上限是多少？', 'BS-90 E001 的压力上限是多少？', 'BS-90 E001 上限', 'E001 压力上限']) {
      assert.equal(knowledge.findPageLimit(doc, query), undefined);
    }
    assert.equal(knowledge.findPageLimit(doc, '请核实手册中 E001 的上限，简短回答')?.excerpt, 'E001 上限为 75℃。');
  }
  page.blocks[0].rect = [-1, 0, 1, 1];
  assert.equal(knowledge.findPageLimit(doc, 'E001'), undefined);
});

test('指定版 PDF 仅保留可靠文字与位置，不落页图或调用图片解析', { skip: !root }, async () => {
  const python = root + '/.venv/bin/python';
  const parser = knowledge.selectedParser({ python, script: root + '/reader.py' });
  const input = { fileId: 'manual', versionId: 'v3', title: '手册', type: 'application/pdf',
    bytes: execFileSync(python, ['-I', root + '/sample.py', 'partial']) };
  const signal = AbortSignal.timeout(15000);
  const doc = await parser.parse(input, signal);
  assert.match(knowledge.pdfCoverage(doc), /第 33 页的扫描页/);
  assert.equal(doc.pages.some(page => 'preview' in page), false);
  const source = knowledge.findPageLimit(doc, 'E001 上限？');
  assert.equal(source.locator.page, 32);
  assert.equal(source.excerpt, 'E001 上限为 75℃。');
  assert.equal(knowledge.findPageLimit(doc, '扫描页上 E001 上限？'), undefined);
  await assert.rejects(parser.parse({ ...input, type: 'image/png' }, signal), knowledge.UnsupportedFormat);
  await assert.rejects(parser.parse({ ...input, bytes: execFileSync(python, ['-I', root + '/sample.py', 'scan']) }, signal),
    knowledge.UnsupportedFormat);
});
