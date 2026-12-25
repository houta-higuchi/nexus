import { fileFailure } from '#/api/file/errors';
import type { FileTask } from '#/api/file/tasks';
import type { Failure } from '#/api/file/batch';
import type { Column } from '#/hooks/file-grid';
import type { FormConfig, ModalConfig } from '#/hooks';
import { timeText } from '#/views/explorer/config/display';

export const types: Record<string, string> = {
  Archive: '单文件归档', Recalculate: '规则重算', MergeTags: '标签合并', Thumbnail: '生成缩略图',
  BatchFiles: '批量文件操作', Cleanup: '清理与检查', UploadMerge: '上传合并',
};
export const actions: Record<string, string> = {
  AddTags: '批量添加标签', RemoveTags: '批量移除标签', Link: '批量添加关联', Unlink: '批量移除关联',
  Delete: '批量删除', Restore: '批量恢复', Move: '批量移动', DeleteDirectory: '删除目录树',
};
export const statuses: Record<string, string> = {
  Running: '正在执行', Pending: '等待执行', Failed: '执行失败', Completed: '已完成', Paused: '已暂停', Cancelled: '已取消',
};
export const colors: Record<string, string> = {
  Running: 'processing', Failed: 'error', Completed: 'success', Paused: 'warning',
};
const options = (values: Record<string, string>) => Object.entries(values).map(([value, label]) => ({ value, label }));
export const search = {
  layout: 'inline', commonConfig: { labelWidth: 58 }, showCollapseButton: false, submitOnEnter: true, showDefaultActions: true,
  submitButtonOptions: { content: '查询' },
  schema: [
    { fieldName: 'type', component: 'Select', label: '类型', componentProps: {
      allowClear: true, placeholder: '全部类型', options: options(types), style: { width: '144px' },
    } },
    { fieldName: 'status', component: 'Select', label: '状态', componentProps: {
      allowClear: true, placeholder: '全部状态', options: options(statuses), style: { width: '116px' },
    } },
    { fieldName: 'from', component: 'Input', label: '创建起始', componentProps: { type: 'datetime-local' } },
    { fieldName: 'to', component: 'Input', label: '截止前', componentProps: { type: 'datetime-local' } },
  ],
} satisfies FormConfig;
export const columns: Column<FileTask>[] = [
  { title: '任务类型', minWidth: 154, slots: { default: 'type' } },
  { title: '状态', width: 108, slots: { default: 'status' } },
  { title: '进度 · 已处理', minWidth: 162, slots: { default: 'progress' } },
  { field: 'failed', title: '失败数', width: 80 },
  { field: 'retryCount', title: '重试次数', width: 90 },
  { field: 'startedAt', title: '开始时间', minWidth: 158, formatter: ({ cellValue }) => cellValue ? timeText(cellValue) : '—' },
  { title: '操作', width: 190, slots: { default: 'actions' } },
];
export const failures: Column<Failure>[] = [
  { field: 'fileId', title: '文件 ID', minWidth: 290 },
  { field: 'error', title: '错误', minWidth: 180, formatter: ({ cellValue }) => fileFailure(cellValue) },
  { field: 'ruleId', title: '规则 ID', minWidth: 110 },
];
export const detailModal = {
  title: '任务详情', showConfirmButton: false, cancelText: '关闭详情', class: 'w-[790px]',
} satisfies ModalConfig;
