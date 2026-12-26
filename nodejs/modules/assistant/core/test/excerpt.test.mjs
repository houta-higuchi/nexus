import assert from 'node:assert/strict';
import test from 'node:test';
import { planDisclosure } from '@nexus/assistant-core';

const span = (start, length, kind = 'sentence') => ({ kind, start, text: '𠮷'.repeat(length) });
const prior = size => Array.from({ length: size }, (_, i) => i);
test('单条、同版单答和同人同版累计按可见字符同时限制，含可配置边界', () => {
  const plan = (parts, size = 0, visible = 20000, limits) =>
    planDisclosure(parts, visible, prior(size), limits)?.length;
  assert.equal(plan([span(0, 80)]), 80);
  assert.equal(plan([span(0, 81)]), undefined);
  const parts = [span(0, 80), span(80, 80), span(160, 40)];
  assert.equal(plan(parts), 200);
  assert.equal(plan([...parts, span(200, 1)]), undefined);
  assert.equal(plan([span(999, 1)], 999), 1);
  assert.equal(plan([span(999, 2)], 999), undefined);
  assert.equal(plan([span(99, 1)], 99, 1009), 1);
  assert.equal(plan([span(99, 2)], 99, 1009), undefined);
  const limits = { single: 4, answer: 5, cumulative: 6, percent: 5 };
  const configured = (parts, size = 0, visible = 120) => plan(parts, size, visible, limits);
  assert.equal(configured([span(1, 4), span(5, 1)], 1), 5);
  assert.equal(configured([span(0, 5)]), undefined);
  assert.equal(configured([span(0, 4), span(4, 2)]), undefined);
  assert.equal(configured([span(6, 1)], 6, 800), undefined);
  assert.equal(configured([span(5, 1)], 5, 119), undefined);
});

test('可定位原文计入，纯定位及独立核验结果免计。隐藏、重复和未核验文字不能扩大分母', async () => {
  const { visibleCount } = await import('@nexus/assistant-core');
  const visible = visibleCount([
    { kind: 'visible', text: '𠮷'.repeat(100) },
    { kind: 'hidden', text: '隐藏'.repeat(50) },
    { kind: 'duplicate', text: '𠮷'.repeat(100) },
    { kind: 'unverifiedOcr', text: '识别'.repeat(50) },
  ]);
  assert.equal(visible, 100);
  const parts = [span(0, 2, 'heading'), span(2, 2, 'header'), span(4, 2, 'cell'), span(6, 4),
    span(6, 4), ...['fact', 'calculation', 'statistic', 'page', 'line', 'address'].map(kind => ({ kind }))];
  assert.deepEqual(planDisclosure(parts, visible, []), [0,1,2,3,4,5,6,7,8,9]);
  assert.equal(planDisclosure([...parts, span(10, 1)], visible, []), null);
  assert.equal(planDisclosure([span(0, 1)], visible, null), null);
  assert.equal(planDisclosure([span(0, 1)], visible, [100]), null);
});

test('仅定位与原始行一致的条款，空行和不可见字符不扩大可见正文', async () => {
  const { textPosition } = await import('@nexus/assistant-core');
  const lines = ['𠮷\u200b', '', 'E001 上限为 75℃。'];
  const result = textPosition(lines, 3, lines[2]);
  assert.equal(result.visible, 14);
  assert.equal(result.start, 1);
  assert.equal(textPosition(lines, 2, lines[2]), undefined);
  assert.equal(textPosition(lines, 3, '改写'), undefined);
  assert.notEqual(textPosition(['一', lines[2]], 2, lines[2]).mapping, result.mapping);
});
