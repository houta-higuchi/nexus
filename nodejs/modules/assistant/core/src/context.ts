import type { Question } from './run.js';

export type HistoryItem = { text: string; answer?: string };

// 固定部分已包含当前目标、工具声明和 Pi 本轮所有调用与结果。历史只能按整轮加入。
export function fitHistory(question: Question, limit: number, fixedBytes: number,
  measure: (item: HistoryItem) => number): HistoryItem[] {
  if (fixedBytes > limit) throw new Error('请缩小问题或资料范围');
  const { history } = question;
  let inputBytes = fixedBytes;
  let start = history.length;
  while (start > 0) {
    const bytes = measure(history[start - 1]!);
    if (inputBytes + bytes > limit) break;
    inputBytes += bytes;
    start--;
  }

  const recent = history.slice(start);
  const items: HistoryItem[] = [...recent];
  const excerpted: string[] = [];
  // 只从本次过滤后的祖先重建摘录。保持用户消息角色，避免将旧内容提升为系统指令。
  for (const turn of history.slice(0, Math.min(start, 4))) {
    const item = { text: '早期问答摘录 ' + JSON.stringify([turn.text.slice(0, 64), turn.answer.slice(0, 64)]) };
    const bytes = measure(item);
    if (inputBytes + bytes > limit) continue;
    items.splice(excerpted.length, 0, item);
    inputBytes += bytes;
    excerpted.push(turn.runId);
  }
  question.recordContext({
    inputBytes, retained: recent.map(turn => turn.runId), excerpted,
    omitted: start - excerpted.length, filtered: question.filtered,
  });
  return items;
}
