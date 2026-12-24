import type { FormConfig, ModalConfig } from '#/hooks';
import type { FileFilters } from '#/api/file';

export interface Criteria extends Omit<FileFilters, 'extensions' | 'tag'> {
  extensionText?: string;
  tagText?: string;
}

export const filterModal = {
  title: '高级筛选', confirmText: '应用筛选', fullscreenButton: false, class: 'w-[720px]',
} satisfies ModalConfig;

export const filterForm = {
  wrapperClass: 'grid-cols-1 md:grid-cols-2 gap-x-4',
  schema: [
    { fieldName: 'fileName', label: '文件名', component: 'Input', componentProps: { placeholder: '如检测报告' } },
    { fieldName: 'exactName', label: '精确匹配', component: 'Checkbox' },
    { fieldName: 'contentType', label: '类型', component: 'Input', componentProps: { placeholder: '如 application/pdf' } },
    { fieldName: 'extensionText', label: '扩展名', component: 'Input', componentProps: { placeholder: '如 pdf,txt' } },
    { fieldName: 'minSize', label: '大小下限', component: 'InputNumber', componentProps: { min: 0, precision: 0, placeholder: '最小字节数' } },
    { fieldName: 'maxSize', label: '大小上限', component: 'InputNumber', componentProps: { min: 0, precision: 0, placeholder: '最大字节数' } },
    { fieldName: 'createdFrom', label: '上传起始', component: 'Input', componentProps: { type: 'datetime-local' } },
    { fieldName: 'createdTo', label: '上传截止前', component: 'Input', componentProps: { type: 'datetime-local' } },
    { fieldName: 'modifiedFrom', label: '更新起始', component: 'Input', componentProps: { type: 'datetime-local' } },
    { fieldName: 'modifiedTo', label: '更新截止前', component: 'Input', componentProps: { type: 'datetime-local' } },
    { fieldName: 'creatorId', label: '上传人 ID', component: 'Input' },
    { fieldName: 'source', label: '上传来源', component: 'Input', componentProps: { placeholder: '如产线 A' } },
    { fieldName: 'archive', label: '归档状态', component: 'Select', componentProps: {
      allowClear: true, placeholder: '不限', options: [
        { value: 'filed', label: '已归档' }, { value: 'unfiled', label: '未归档' },
      ],
    } },
    { fieldName: 'tagMode', label: '标签组合', component: 'RadioGroup', defaultValue: 'AND', componentProps: {
      options: [{ value: 'AND', label: '全部满足' }, { value: 'OR', label: '任一满足' }],
    } },
    { fieldName: 'tagText', label: '标签', component: 'Textarea', formItemClass: 'md:col-span-2',
      componentProps: { rows: 3, placeholder: '每行一项，如生产文件或工单:WO/01' } },
  ],
} satisfies FormConfig;
