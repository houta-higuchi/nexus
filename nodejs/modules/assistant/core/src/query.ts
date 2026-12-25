import { isDeepStrictEqual } from 'node:util';

interface Request {
  id: string;
  name: string;
  args: object;
}

// 单次执行只接受新的查询，忽略参数键顺序。批量请求也在交给 Pi 调度前检查。
export function queryProgress() {
  const calls: Request[] = [];
  const summaries: string[] = [];
  let reason: string | undefined;
  function stop(message: string) {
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
