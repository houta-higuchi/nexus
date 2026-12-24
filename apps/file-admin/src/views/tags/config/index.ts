import type { TagItem, TagValue } from '#/api/file/tags';
import type { FormConfig, ModalConfig } from '#/hooks';
import type { Column } from '#/hooks/file-grid';

export const columns: Column<TagItem>[] = [
  { field: 'name', title: '一级标签', minWidth: 168 },
  { field: 'type', title: '类型', width: 146, formatter: ({ cellValue }) => cellValue === 'Category' ? '分类标签' : '普通标签' },
  { title: '状态', width: 122, slots: { default: 'status' } },
  { title: '操作', minWidth: 268, slots: { default: 'actions' } },
];
export const children: Column<TagValue>[] = [
  { field: 'value', title: '子标签值', minWidth: 168 },
  { title: '状态', width: 122, slots: { default: 'status' } },
  { title: '操作', width: 170, slots: { default: 'actions' } },
];

export function tagForm(editing: boolean): FormConfig {
  return { schema: [
    { fieldName: 'name', label: '标签名称', component: 'Input', rules: 'required' },
    { fieldName: 'type', label: '类型', component: 'RadioGroup', defaultValue: 'Normal',
      componentProps: { disabled: editing, options: [
        { label: '普通标签', value: 'Normal' }, { label: '分类标签', value: 'Category' },
      ] } },
  ] };
}
export const valueForm = {
  schema: [{ fieldName: 'value', label: '子标签值', component: 'Input', rules: 'required' }],
} satisfies FormConfig;
export function mergeForm(tags: TagItem[]): FormConfig {
  return { schema: [{
    fieldName: 'target', component: 'Select', rules: 'selectRequired', label: '合并到',
    componentProps: { showSearch: true, style: { width: '100%' }, optionFilterProp: 'label', placeholder: '选择目标普通标签',
      options: tags.map(tag => ({ value: tag.id, label: tag.name })) },
  }] };
}
export const tagModal = { title: '新增标签', fullscreenButton: false, confirmText: '保存' } satisfies ModalConfig;
export const valueModal = { ...tagModal, title: '新增子标签' } satisfies ModalConfig;
export const mergeModal = { ...tagModal, title: '合并普通标签', confirmText: '确认合并' } satisfies ModalConfig;
