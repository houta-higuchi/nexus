import { isDeepStrictEqual } from 'node:util';

interface Request {
  id: string;
  name: string;
  args: object;
}

const reasons = {
  invalid_call: '工具不可用或调用参数超过限制',
  duplicate_call: '重复请求无进展，已停止调用',
  turn_limit: '已达到模型轮次上限',
  input_limit: '已达到模型输入上限',
  model_unavailable: '当前没有获准且兼容的模型部署',
  model_limit: '已达到模型调用限额',
} as const;

export type StopReason = keyof typeof reasons;

// 单次执行只接受新的查询，忽略参数键顺序。批量请求也在交给 Pi 调度前检查。
export function queryProgress(recordStop?: (code: StopReason) => void) {
  const calls: Request[] = [];
  const summaries: string[] = [];
  let reason: StopReason | undefined;
  function stop(message: StopReason) {
    if (!reason) recordStop?.(message);
    reason ??= message;
    return '查询已停止。';
  }
  return {
    stop,
    record(summary: string) {
      summaries.push(summary);
    },
    get projected() { return !!reason || !!summaries.length; },
    get stopped() { return !!reason; },
    segments() {
      if (!reason) return summaries;
      return [
        summaries.length ? '已完成的查询结果如下。' : '尚未取得查询结果。',
        ...summaries, reasons[reason] + '。可缩小范围或补充条件后再查。',
      ];
    },
    accept(batch: Request[]) {
      for (const call of batch) {
        if (calls.some(old => old.id === call.id ||
            (old.name === call.name && isDeepStrictEqual(old.args, call.args)))) {
          stop('duplicate_call');
          return false;
        }
        calls.push(structuredClone(call));
      }
      return true;
    },
  };
}

export function allowedTools<T extends { readOnly?: boolean }>(tools: T[], reanalyze?: boolean) {
  return reanalyze ? tools.filter(tool => tool.readOnly === true) : tools;
}

export const turnLimit = 32;

export function preferenceContext(preferences: { key: string; value: string }[]) {
  return '个人显示偏好，仅在本轮未指定时采用，不授予权限或提供证据。' +
    JSON.stringify(Object.fromEntries(preferences.map(p => [p.key, p.value])));
}
