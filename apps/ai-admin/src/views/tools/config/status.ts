import type { ToolEntry } from '../../../api';

export const status = {
  pending: { text: '待启用，尚未绑定助手', color: 'gold' },
  disabled: { text: '已停用，无有效授权', color: 'default' },
  offline: { text: '实例失联，暂无健康实例', color: 'red' },
  available: { text: '可调用', color: 'green' },
} satisfies Record<ToolEntry['availability'], { text: string; color: string }>;

export const filters = ['已登记', '已开放', '可调用'] as const;
