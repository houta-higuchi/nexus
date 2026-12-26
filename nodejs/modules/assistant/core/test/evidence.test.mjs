import test from 'node:test';
import assert from 'node:assert/strict';
import { EvidenceBook } from '@nexus/assistant-core';

const file = { fileId: 'sample-manual', versionId: 'v3' };
const source = {
  ...file, title: '合成手册', line: 3, blockId: 'line-3', parser: 'text-lines-v1', parseId: 'parse3',
  excerpt: 'E001 上限为 75℃。',
};
const inference = '超过上限可能触发报警，实际原因仍需现场记录核实。';

test('逐条查验，拒绝错值、错单位、错号、缺证、未知和跨执行引用，推断保留限制并复用编号', () => {
  const book = new EvidenceBook('r1', [file]);
  const { evidenceId } = book.register('read', source);
  const foreign = new EvidenceBook('r2', [file]).register('read', source);
  const fact = { kind: 'fact', text: source.excerpt, evidenceIds: [evidenceId] };
  const inferenceClaim = { ...fact, kind: 'inference', text: inference };
  const errors = [
    { ...fact, text: 'E001 上限为 85℃。' }, { ...fact, text: 'E001 上限为 75℉。' },
    { ...fact, text: 'E002 上限为 75℃。' }, { ...fact, evidenceIds: [] },
    { ...fact, evidenceIds: ['unknown'] }, { ...fact, evidenceIds: [foreign.evidenceId] },
    { ...inferenceClaim, text: 'E001 的报警原因一定是高温。' },
  ];
  const claims = book.verify(JSON.stringify([fact, ...errors, inferenceClaim]));
  assert.equal(claims[0].kind, 'fact');
  assert.equal(claims[0].text, fact.text);
  assert.deepEqual(claims[0].citations, [{ evidenceId, number: 1 }]);
  assert.equal(claims.length, errors.length + 2);
  for (const rejected of claims.slice(1, -1)) {
    assert.equal(rejected.kind, 'gap');
    assert.deepEqual(rejected.evidenceIds, []);
    assert.match(rejected.text, /证据不足/);
  }
  assert.equal(claims.at(-1).kind, 'inference');
  assert.equal(claims.at(-1).text, inference);
  assert.deepEqual(claims.at(-1).citations, claims[0].citations);
  assert.throws(() => book.register('old', { ...source, versionId: 'v2' }));
});

test('视觉解释不能登记成原文，未经校准的 OCR 只允许附带可复核区域的提示', () => {
  const book = new EvidenceBook('r1', [file]);
  const locator = { kind: 'image', page: 1, line: 3, precision: 'page', label: '原图', parseId: 'parse3' };
  assert.throws(() => book.register('read', { ...source, locator: { ...locator, method: 'visual' } }));
  const ocr = book.register('read', { ...source, locator: { ...locator, method: 'ocr' } });
  assert.doesNotMatch(JSON.stringify(ocr), /75℃/);
  const evidenceIds = [ocr.evidenceId];
  const claims = book.verify(JSON.stringify([
    { kind: 'fact', text: source.excerpt, evidenceIds }, { kind: 'inference', text: inference, evidenceIds },
  ]));
  for (const claim of claims) {
    assert.equal(claim.kind, 'gap');
    assert.match(claim.text, /需复核/);
    assert.deepEqual(claim.evidenceIds, evidenceIds);
  }
});

test('两版上限冲突需要同一故障的两条依据，重复来源只编号一次，任一标识无效或缺失均降级', () => {
  const older = { ...source, versionId: 'v2', excerpt: 'E001 适用于旧机组，上限为 70℃。' };
  const newer = { ...source, excerpt: 'E001 适用于新机组，上限为 75℃。' };
  const book = new EvidenceBook('compare', [file, older]);
  const first = book.register('lookup', older).evidenceId;
  const second = book.register('lookup', newer).evidenceId;
  const repeat = book.register('retry', older).evidenceId;
  const foreign = new EvidenceBook('other', [file]).register('lookup', newer).evidenceId;
  const wrong = book.register('lookup', { ...newer, line: 4, blockId: 'line-4',
    excerpt: 'E002 适用于新机组，上限为 75℃。' }).evidenceId;
  const text = '两版手册的适用范围和温度上限不同，无法确认哪一版更权威。请先核对机组。';
  const compare = evidenceIds => ({ kind: 'inference', text, evidenceIds });
  const [claim, ...invalid] = book.verify(JSON.stringify([
    compare([first, first, second, repeat]), compare([first]), compare([second]), compare([first, repeat]),
    compare([first, second, foreign]), compare([first, 'unknown']), compare([first, wrong]),
  ]));
  assert.equal(claim.text, text);
  assert.deepEqual(claim.evidenceIds, [first, second]);
  assert.deepEqual(claim.citations, [{ evidenceId: first, number: 1 }, { evidenceId: second, number: 2 }]);
  for (const rejected of invalid) {
    assert.equal(rejected.kind, 'gap');
    assert.deepEqual(rejected.citations, []);
    assert.doesNotMatch(rejected.text, /上限不同/);
  }
});

test('同一设备同一测量复用编号，错配、缺失或未超出手册上限均不推断', () => {
  const book = new EvidenceBook('fault', [file]);
  const manual = book.register('lookup', { ...source, excerpt: 'E001 适用于新机组，上限为 75℃。' }).evidenceId;
  const read = (deviceId, celsius, at) => book.registerMeasurements('read', {
    deviceId, records: [{ at, celsius }], from: '2026-01-01T00:00:00Z', to: '2026-01-06T00:00:00Z',
    excerpt: deviceId + ' ' + at + ' ' + celsius + '℃',
  }).evidenceId;
  const at = '2026-01-02T00:00:00Z';
  const reading = read('E001', 76, at);
  const repeated = read('E001', 76, at);
  const mismatch = read('E002', 76, at);
  const equal = read('E001', 75, '2026-01-01T00:00:00Z');
  const draft = ids => ({
    kind: 'inference', evidenceIds: ids,
    text: '有实测值高于该版上限，可能与报警有关。手册是否适用以及故障原因仍需现场核实。',
  });
  const [valid, ...invalid] = book.verify(JSON.stringify([
    draft([manual, reading, repeated]), draft([reading]), draft([manual]), draft([manual, mismatch]), draft([manual, equal]),
  ]));
  assert.deepEqual(valid.evidenceIds, [manual, reading]);
  for (const rejected of invalid) assert.equal(rejected.kind, 'gap');
});

test('Word 引用不登记推测页码或残缺表格位置，幻灯片必须有同页对象编号', () => {
  const section = { kind: 'section', label: '第 3 段', headings: [], paragraph: 3 };
  for (const locator of [
    { ...section, page: 1 }, { ...section, table: 1, column: 2 },
    { kind: 'slide', label: '第 3 张幻灯片', page: 3, objectId: 0, objectName: '' },
    { kind: 'lines', label: '第 1 行', line: 1, headings: [] },
  ]) {
    const book = new EvidenceBook('r1', [file]);
    assert.throws(() => book.register('read', { ...source, locator }));
  }
});

test('连续复用文字依据时保留原覆盖限制', () => {
  let book = new EvidenceBook('first', [file]);
  let { evidenceId } = book.register('read', source);
  const note = '第 33 页扫描内容未分析。';
  book.noteCoverage(note);
  const draft = () => JSON.stringify([{ kind: 'fact', text: source.excerpt, evidenceIds: [evidenceId] }]);
  book.verifyForStorage(draft());
  for (const id of ['second', 'third']) {
    const next = new EvidenceBook(id, [file]);
    [{ evidenceId }] = next.rebind(book, [evidenceId]);
    const result = next.verify(draft());
    assert.deepEqual(result.map(claim => claim.text), [source.excerpt, note]);
    book = next;
  }
});
