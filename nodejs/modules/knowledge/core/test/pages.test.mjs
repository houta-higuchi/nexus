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
