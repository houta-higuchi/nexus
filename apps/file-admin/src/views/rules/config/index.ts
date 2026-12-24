import type { RuleRow } from '#/api/file/archives';
import type { TagItem } from '#/api/file/tags';
import type { Column } from '#/hooks/file-grid';
import type { FormConfig, ModalConfig } from '#/hooks';

export const columns: Column<RuleRow>[] = [
  { field: 'name', title: '规则名称', minWidth: 148 },
  { field: 'rootPath', title: '根目录', minWidth: 152 },
  { field: 'order', title: '标签顺序', minWidth: 200 },
  { field: 'revision', title: '修订号', width: 86 },
  { title: '状态', width: 110, slots: { default: 'status' } },
  { title: '操作', width: 196, slots: { default: 'actions' } },
];
export const ruleModal = { title: '新增规则', confirmText: '保存', fullscreenButton: false } satisfies ModalConfig;
export function ruleForm(tags: TagItem[]): FormConfig {
  return { schema: [
    { fieldName: 'name', label: '规则名称', component: 'Input', rules: 'required' },
    { fieldName: 'rootPath', label: '根目录', component: 'Input', rules: 'required', componentProps: { placeholder: '/企业A/文件' } },
    { fieldName: 'tagIds', label: '一级标签', component: 'Select', rules: 'required', componentProps: {
      mode: 'multiple', style: { width: '100%' }, optionFilterProp: 'label', placeholder: '按路径顺序选择标签',
      options: tags.map(t => ({ value: t.id, label: t.name + (t.isEnabled ? '' : '（停用）') })),
    } },
    { fieldName: 'isEnabled', label: '启用规则', component: 'Switch', defaultValue: true },
  ] };
}
