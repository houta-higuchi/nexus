import type { FormConfig, ModalConfig } from '#/hooks';
import type { Operation } from '#/api/file/batch';

export interface BatchForm {
  scope: 'selected' | 'page' | 'all';
  operation: Operation | 'Download';
  from?: string;
  target?: string;
  tags?: string;
}

export const batchModal = {
  title: '批量操作', confirmText: '确认执行', fullscreenButton: false,
} satisfies ModalConfig;

export function batchForm(selected: number, page: number, total: number, recycle: boolean): FormConfig {
  return { schema: [
    { fieldName: 'scope', component: 'RadioGroup', label: '操作范围', defaultValue: selected ? 'selected' : 'page',
      componentProps: { options: [
        ...(recycle ? [] : [{ value: 'selected', label: '已选文件 ' + selected, disabled: !selected }]),
        { value: 'page', label: '当前页 ' + page },
        { value: 'all', label: '全部匹配 ' + total },
      ] } },
    ...(recycle ? [] : operations),
  ] };
}

const operations: FormConfig['schema'] = [
  { fieldName: 'operation', component: 'RadioGroup', label: '操作', rules: 'selectRequired',
    componentProps: { options: [
      { value: 'Download', label: '下载文件' },
      { value: 'Link', label: '添加关联' }, { value: 'Move', label: '移动' }, { value: 'Unlink', label: '移除关联' },
      { value: 'AddTags', label: '添加标签' }, { value: 'RemoveTags', label: '移除标签' },
      { value: 'Delete', label: '删除文件' },
    ] } },
  { fieldName: 'from', component: 'Input', label: '手动来源', rules: 'required',
    componentProps: { placeholder: '原目录绝对路径' },
    dependencies: { triggerFields: ['operation'], if: v => ['Move', 'Unlink'].includes(v.operation) } },
  { fieldName: 'target', component: 'Input', label: '添加到', rules: 'required',
    componentProps: { placeholder: '目标目录绝对路径' },
    dependencies: { triggerFields: ['operation'], if: v => ['Move', 'Link'].includes(v.operation) } },
  { fieldName: 'tags', component: 'Textarea', label: '标签', rules: 'required',
    componentProps: { placeholder: '每行一个标签或分类:原值', rows: 4 },
    dependencies: { triggerFields: ['operation'], if: v => ['AddTags', 'RemoveTags'].includes(v.operation) } },
];
