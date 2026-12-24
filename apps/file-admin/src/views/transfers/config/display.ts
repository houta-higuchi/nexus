import type { Transfer } from '../queue';

export const groups = ['全部传输', '正在上传', '正在处理', '上传完成', '上传失败', '已停止'] as const;

export function group(item: Transfer) {
  switch (item.phase) {
    case '已取消':
    case '已过期':
    case '取消中':
      return '已停止';
    case '上传失败':
    case '正在处理':
    case '上传完成':
      return item.phase;
    default:
      return '正在上传';
  }
}

export function progress(item: Transfer) {
  return item.size > 0 ? Math.floor(item.bytes * 100 / item.size) : item.result ? 100 : 0;
}
