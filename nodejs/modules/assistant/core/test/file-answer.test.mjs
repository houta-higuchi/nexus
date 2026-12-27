import test from 'node:test';
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { verifyFileAnswer, EvidenceBook } from '@nexus/assistant-core';

test('指定版事实仅交付核验后的编号、数值和单位，保留原始行与实际调用', () => {
  const file = { fileId: randomUUID(), versionId: randomUUID() };
  const runId = randomUUID();
  const book = new EvidenceBook(runId, [file]);
  const item = book.register('call-1', { ...file, title: '内部手册', parser: 'txt', parseId: 'parse-1', line: 4,
    blockId: 'line-4', excerpt: 'E001 上限为 75℃。' });
  const { segments, sources } = verifyFileAnswer(book, JSON.stringify([
    { kind: 'fact', text: item.excerpt, evidenceIds: [item.evidenceId] },
  ]));
  assert.equal(segments[0].text, 'E001 的温度上限是 75℃。');
  assert.equal(sources[0][1].toolCallId, 'call-1');
  assert.equal(sources[0][1].source.line, 4);
  assert.equal(sources[0][1].runId, runId);
});

test('提交与编辑只能使用完整原版，拒绝跨会话父节点、版本替换和附加授权', async () => {
  const { acceptsFileQuestion } = await import('@nexus/assistant-core');
  const files = [{ fileId: randomUUID(), versionId: randomUUID() }];
  const inputMessageId = randomUUID();
  const request = { requestId: randomUUID(), intent: 'ask', text: 'E001 上限', scope: { mode: 'selectedOnly', files } };
  const view = { launchFiles: files, turns: [{ inputMessageId, outputMessageId: randomUUID() }] };
  assert.equal(acceptsFileQuestion(request, view), true);
  assert.equal(acceptsFileQuestion({ ...request, editMessageId: inputMessageId }, view), true);
  for (const override of [{ editMessageId: randomUUID() }, { parentMessageId: randomUUID() }, { memory: true },
      { tools: ['read'] }, { scope: { mode: 'selectedOnly', files: [{ ...files[0], versionId: randomUUID() }] } }]) {
    assert.equal(acceptsFileQuestion({ ...request, ...override }, view), false);
  }
});

test('未知、跨执行、改写数值或单位的草稿不得产生事实或可见证据', () => {
  const file = { fileId: randomUUID(), versionId: randomUUID() };
  const book = new EvidenceBook(randomUUID(), [file]);
  const register = b => b.register('call', { ...file, title: '手册', parser: 'txt', parseId: 'p', line: 4,
    blockId: 'l4', excerpt: 'E001 上限为 75℃。' });
  const { excerpt, evidenceId } = register(book);
  const other = register(new EvidenceBook(randomUUID(), [file]));
  for (const [id, text] of [[other.evidenceId, excerpt], ['unknown', excerpt],
      [evidenceId, 'E001 上限为 85℃。'], [evidenceId, 'E001 上限为 75℉。']]) {
    const result = verifyFileAnswer(book, JSON.stringify([{ kind: 'fact', evidenceIds: [id], text }]));
    assert.deepEqual(result.sources, []);
    assert.deepEqual(result.segments.map(c => c.kind), ['gap']);
    assert.doesNotMatch(result.segments[0].text, /℃|℉/);
  }
});

test('重生成只给新执行重绑本轮采纳的原版依据，拒绝错版、错执行、内容变化和缺证', async () => {
  const { rebindFileAnswer } = await import('@nexus/assistant-core');
  const file = { fileId: randomUUID(), versionId: randomUUID() };
  const runId = randomUUID();
  const book = new EvidenceBook(runId, [file]);
  const item = book.register('call', { ...file, title: '手册', parser: 'txt', parseId: 'p', line: 4,
    blockId: 'l4', excerpt: 'E001 上限为 75℃。' });
  const original = { runId, ...verifyFileAnswer(book, JSON.stringify([
    { kind: 'fact', text: item.excerpt, evidenceIds: [item.evidenceId] },
  ])) };
  const fresh = new EvidenceBook(randomUUID(), [file]);
  const [entry] = rebindFileAnswer(fresh, [file], original);
  assert.notEqual(entry.evidenceId, item.evidenceId);
  assert.deepEqual(entry, { ...file, excerpt: item.excerpt, evidenceId: entry.evidenceId });
  assert.deepEqual(fresh.save([entry.evidenceId])[0][1].origin, { runId, evidenceId: item.evidenceId });
  const changed = structuredClone(original);
  changed.sources[0][1].source.excerpt = 'E001 上限为 85℃。';
  for (const invalid of [changed, { ...original, sources: [] }, { ...original, runId: randomUUID() },
    { ...original, segments: [] }]) {
    assert.throws(() => rebindFileAnswer(new EvidenceBook(randomUUID(), [file]), [file], invalid));
  }
  const other = [{ ...file, versionId: randomUUID() }];
  assert.throws(() => rebindFileAnswer(new EvidenceBook(randomUUID(), other), other, original));
});

test('派生只能指定当前会话已完成的回答，沿用原提问和父节点建立兄弟分支', async () => {
  const { deriveFileQuestion } = await import('@nexus/assistant-core');
  const files = [{ fileId: randomUUID(), versionId: randomUUID() }];
  const scope = { mode: 'selectedOnly', files };
  const previous = { outputMessageId: randomUUID(), inputMessageId: randomUUID(), state: 'Completed', text: '上一问', scope };
  const turn = { ...previous, parentMessageId: previous.outputMessageId, runId: randomUUID(), text: 'E001 上限',
    outputMessageId: randomUUID(), inputMessageId: randomUUID() };
  const view = { launchFiles: files, turns: [previous, turn] };
  for (const intent of ['regenerate', 'reanalyze']) {
    const request = { requestId: randomUUID(), intent, parentMessageId: turn.outputMessageId };
    assert.deepEqual(deriveFileQuestion(request, view), {
      requestId: request.requestId, intent, derivedFrom: turn.runId, inputMessageId: turn.inputMessageId, text: 'E001 上限',
      scope, parentMessageId: previous.outputMessageId,
    });
    for (const extra of [{ parentMessageId: randomUUID() }, { scope }, { evidenceId: 'ev_1' }, { text: 'E002' }])
      assert.equal(deriveFileQuestion({ ...request, ...extra }, view), null);
    assert.equal(deriveFileQuestion(request, { ...view, turns: [{ ...turn, state: 'Running' }] }), null);
    assert.equal(deriveFileQuestion(request, { ...view, launchFiles: [{ ...files[0], versionId: randomUUID() }] }), null);
  }
});

test('指定 PDF 的覆盖限制与已核验事实一同交付，重生成保留原限制', () => {
  const file = { fileId: randomUUID(), versionId: randomUUID() };
  const book = new EvidenceBook(randomUUID(), [file]);
  const coverage = '第 33 页的扫描页或纯图片未分析。';
  book.noteCoverage(coverage);
  const item = book.register('call', { ...file, title: '手册', parser: 'pdf', parseId: 'p', line: 3,
    blockId: 'p32-3', excerpt: 'E001 上限为 75℃。' });
  const result = verifyFileAnswer(book, JSON.stringify([{ kind: 'fact', text: item.excerpt, evidenceIds: [item.evidenceId] }]));
  assert.deepEqual(result.segments.map(s => s.text), ['E001 的温度上限是 75℃。', coverage]);
  assert.deepEqual(result.sources[0][1].coverage, [coverage]);
});

test('确认重新分析后，解析结果已回收时只安排一次原版等待，保留原提问归属', async () => {
  const { submitFileQuestion } = await import('@nexus/assistant-core');
  const file = { fileId: crypto.randomUUID(), versionId: crypto.randomUUID() };
  const scope = { mode: 'selectedOnly', files: [file] };
  const original = { text: 'E001 上限', scope, state: 'Completed', runId: 'r1', inputMessageId: 'i1', outputMessageId: 'o1' };
  const body = { intent: 'reanalyze', parentMessageId: 'o1', requestId: 'q2' };
  const waits = [];
  const receipt = await submitFileQuestion(body, { launchFiles: [file], turns: [original] }, {
    check: async () => {}, ready: async () => false, supported: () => true,
    wait: async question => { waits.push(question); return { runId: 'r2', inputMessageId: question.inputMessageId }; },
    answer: assert.fail, original: assert.fail,
  });
  assert.deepEqual(receipt, { runId: 'r2', inputMessageId: 'i1' });
  assert.deepEqual(waits, [{ requestId: 'q2', text: 'E001 上限', scope, intent: 'reanalyze', derivedFrom: 'r1', inputMessageId: 'i1' }]);
});

test('共享查证用例在模型出站前重核范围，缺少发布许可不返回结论', async () => {
  const { answerSelectedFiles } = await import('@nexus/assistant-core');
  const item = { fileId: randomUUID(), versionId: randomUUID() };
  const question = { text: 'E001 上限', scope: { mode: 'selectedOnly', files: [item] } };
  const source = { ...item, title: '手册', line: 3, blockId: 'line-3', parser: 'text-lines-v1',
    parseId: 'p', excerpt: 'E001 上限为 75℃。' };
  let denied;
  let sent = 0;
  const run = () => answerSelectedFiles(randomUUID(), question, {
    required: async use => { if (use === denied) throw Error('拒绝'); },
    check: async files => { assert.deepEqual(files, [item]); return [{ callId: 'file-call' }]; },
    find: async () => ({ source }),
    readSelectedClause: () => ({ subject: 'E001', metric: '温度上限', value: '75', unit: '℃' }),
    async model(text, candidates, authorize) {
      await authorize();
      sent++;
      return JSON.stringify([{ kind: 'fact', text: source.excerpt, evidenceIds: [candidates[0].evidenceId] }]);
    },
  });
  assert.match((await run()).segments[0].text, /75℃/);
  denied = 'Model';
  await assert.rejects(run(), /拒绝/);
  assert.equal(sent, 1);
  denied = 'Publish';
  await assert.rejects(run(), /拒绝/);
  assert.equal(sent, 2);
});
