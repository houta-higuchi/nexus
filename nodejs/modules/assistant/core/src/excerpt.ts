import { createHash } from 'node:crypto';

export type ExcerptLimits = { single: number; answer: number; cumulative: number; percent: number };
const defaults: ExcerptLimits = { single: 80, answer: 200, cumulative: 1000, percent: 10 };

type Part = { kind: 'heading' | 'header' | 'cell' | 'sentence'; start: number; text: string }
  | { kind: 'fact' | 'calculation' | 'statistic' | 'page' | 'line' | 'address' };

// 只接收受信解析端标注的可定位文字。换行与不可见控制字符不扩充分母。
export function visibleCount(parts: Iterable<{
  kind: 'visible' | 'hidden' | 'duplicate' | 'unverifiedOcr'; text: string;
}>) {
  let size = 0;
  for (const part of parts) {
    if (part.kind === 'visible') size += Array.from(part.text.replace(/[\p{Cc}\p{Cf}\p{Default_Ignorable_Code_Point}]/gu, '')).length;
  }
  return size;
}

// 仅对一个回答的同一版本规划。返回首次交付的位置，空数组表示全部已交付。
export function planDisclosure(parts: Part[], visible: number, history: number[], limits = defaults) {
  const { single, answer, cumulative, percent } = limits;
  if (![single, answer, cumulative, percent, visible].every(n => Number.isSafeInteger(n) && n >= 0) ||
      single > 80 || percent > 100 || !Array.isArray(history) ||
      history.some(n => !Number.isSafeInteger(n) || n < 0 || n >= visible)) return null;
  const positions = new Set<number>();
  for (const part of parts) {
    if (!('start' in part)) {
      if (!['fact', 'calculation', 'statistic', 'page', 'line', 'address'].includes(part.kind) || 'text' in part) return null;
      continue;
    }
    const { start, text } = part;
    const size = Array.from(text).length;
    if (!size || size > single || !Number.isSafeInteger(start) || start < 0 || start + size > visible) return null;
    for (let i = 0; i < size; i++) positions.add(start + i);
  }
  if (positions.size > answer) return null;
  const known = new Set(history);
  const fresh = [...positions].filter(i => !known.has(i));
  return fresh.length && known.size + fresh.length > Math.min(cumulative, Math.floor(visible * percent / 100))
    ? null : fresh;
}

// Zero-based offsets in canonical visible text, independent of parser revision and line endings.
export function textPosition(lines: readonly string[], line: number, excerpt: string) {
  if (lines[line - 1] !== excerpt || !excerpt ||
      visibleCount([{ kind: 'visible', text: excerpt }]) !== Array.from(excerpt).length) return;
  const text = lines.join('\n');
  return {
    mapping: createHash('sha256').update('txt-visible-v1\0').update(text).digest('hex'),
    visible: visibleCount([{ kind: 'visible', text }]),
    start: visibleCount([{ kind: 'visible', text: lines.slice(0, line - 1).join('') }]),
  };
}
