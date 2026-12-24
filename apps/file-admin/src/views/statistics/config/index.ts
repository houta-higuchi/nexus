import type { Column } from '#/hooks/file-grid';
import type { Storage } from '#/api/file/storage';
import { sizeText } from '#/views/explorer/config/display';
import { states } from '#/views/storages/config';

export const columns: Column<Storage>[] = [
  { field: 'name', title: '实例名称', minWidth: 170 },
  { field: 'provider', title: '类型', width: 105 },
  { field: 'status', title: '状态', width: 112, formatter: ({ row }) => states[row.status] },
  { title: '已用容量', minWidth: 125, formatter: ({ row }) => sizeText(row.usedBytes) },
  { field: 'usedBytes', title: '字节数', minWidth: 150, formatter: ({ cellValue }) => cellValue.toLocaleString() },
  { field: 'objectCount', title: '物理文件数', minWidth: 125, formatter: ({ cellValue }) => cellValue.toLocaleString() },
];
