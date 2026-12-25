import { isDeepStrictEqual } from 'node:util';

interface Request {
  id: string;
  name: string;
  args: object;
}

const reasons = {
  '工具不可用或调用参数超过限制': 'invalid_call',
  '重复请求无进展，已停止调用': 'duplicate_call',
  '已达到模型轮次上限': 'turn_limit',
  '已达到模型输入上限': 'input_limit',
  '当前没有获准且兼容的模型部署': 'model_unavailable',
  '已达到模型调用限额': 'model_limit',
} as const;

export type StopReason = typeof reasons[keyof typeof reasons];

// 单次执行只接受新的查询，忽略参数键顺序。批量请求也在交给 Pi 调度前检查。
export function queryProgress(recordStop?: (code: StopReason) => void) {
  const calls: Request[] = [];
  const summaries: string[] = [];
  let reason: string | undefined;
  function stop(message: keyof typeof reasons) {
    if (!reason) recordStop?.(reasons[message]);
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
        ...summaries, reason + '。可缩小范围或补充条件后再查。',
      ];
    },
    accept(batch: Request[]) {
      for (const call of batch) {
        if (calls.some(old => old.id === call.id ||
            (old.name === call.name && isDeepStrictEqual(old.args, call.args)))) {
          stop('重复请求无进展，已停止调用');
          return false;
        }
        calls.push(structuredClone(call));
      }
      return true;
    },
  };
}
