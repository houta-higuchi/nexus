import type { ArchiveException } from '#/api/file/archives';
import type { Column } from '#/hooks/file-grid';

const reasons: Record<string, string> = {
  MultipleCategories: '多个分类同时存在多个值', InvalidSegment: '标签值无法生成有效目录名',
};
export const columns: Column<ArchiveException>[] = [
  { field: 'error', title: '异常原因', minWidth: 205, formatter: ({ cellValue }) => reasons[cellValue] ?? cellValue },
  { title: '文件 ID', minWidth: 200, slots: { default: 'file' } },
  { field: 'ruleId', title: '规则 ID', minWidth: 170 },
  { field: 'revision', title: '规则修订号', width: 114 },
  { field: 'tagRevision', title: '标签修订号', width: 114 },
  { field: 'taskId', title: '任务 ID', minWidth: 170 },
];
