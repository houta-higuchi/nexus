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
