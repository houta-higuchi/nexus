import type { VxeTableGridColumns } from '#/adapter/vxe-table';
import type { RecycledFile } from '#/api/file';

type Column = NonNullable<VxeTableGridColumns<RecycledFile>>[number] & { field?: keyof RecycledFile };

export const columns = [
  { field: 'name', title: '文件名', align: 'left', minWidth: 220 },
  { field: 'version', title: '版本', width: 80, formatter: ({ cellValue }) => 'V' + cellValue },
  { field: 'deletedAt', title: '删除时间', width: 200, formatter: ({ cellValue }) => new Date(cellValue).toLocaleString() },
  { field: 'deleterId', title: '删除人 ID', minWidth: 140 },
  { title: '操作', width: 200, slots: { default: 'actions' } },
] satisfies Column[];
