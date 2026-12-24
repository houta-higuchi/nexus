import type { FileOperation } from '#/api/file/operations';
import type { Column } from '#/hooks/file-grid';
import type { FormConfig } from '#/hooks';
import { operations, timeText } from '#/views/explorer/config/display';

export const search = {
  layout: 'inline', commonConfig: { labelWidth: 70 }, showCollapseButton: false, submitOnEnter: true, showDefaultActions: true,
  submitButtonOptions: { content: '查询' },
  schema: [
    { fieldName: 'fileId', component: 'Input', label: '文件', componentProps: {
      allowClear: true, placeholder: '按文件 ID 查询', style: { width: '320px' },
    } },
    { fieldName: 'operation', component: 'Select', label: '操作', componentProps: {
      allowClear: true, placeholder: '全部操作', style: { width: '160px' },
      options: Object.entries(operations).map(([value, label]) => ({ value, label })),
    } },
  ],
} satisfies FormConfig;

export const columns: Column<FileOperation>[] = [
  { field: 'occurredAt', title: '操作时间', width: 160, formatter: ({ cellValue }) => timeText(cellValue) },
  { field: 'operation', title: '操作', width: 124, formatter: ({ cellValue }) => operations[cellValue] ?? cellValue },
  { field: 'name', title: '记录名称', minWidth: 130, formatter: ({ cellValue }) => cellValue || '—' },
  { field: 'fileId', title: '文件 ID', minWidth: 210 },
  { field: 'actorId', title: '操作人 ID', minWidth: 152, formatter: ({ cellValue }) => cellValue ?? '系统或匿名上传' },
  { field: 'relatedId', title: '关联 ID', minWidth: 150 },
  { field: 'sourceId', title: '来源 ID', minWidth: 150 },
];
