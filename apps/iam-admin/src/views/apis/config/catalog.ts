import type { ApiCatalog, ApiEntry, ModuleKey } from '#/api/api-catalog';
import type { FormConfig, ModalConfig } from '#/hooks';

import { z } from '#/adapter/form';

export interface Search extends ModuleKey {
  group?: string;
  keyword?: string;
}

export interface Changes {
  status: 'disable' | 'enable' | 'keep';
  subjects?: string[];
  association: 'and' | 'default' | 'keep' | 'or';
  features?: string[];
}

const code = z.string().trim().min(1, '请填写编码').refine(
  (value) => !['.', '..'].includes(value) && !value.includes('/'), '请填写有效的编码',
);

export const searchForm = {
  layout: 'vertical',
  wrapperClass: 'grid-cols-1 md:grid-cols-4',
  showCollapseButton: false,
  showDefaultActions: true,
  submitButtonOptions: { content: '查询接口' },
  schema: [
    { fieldName: 'application', label: '应用', component: 'Input', rules: code, componentProps: { placeholder: '应用编码' } },
    { fieldName: 'module', label: '模块', component: 'Input', rules: code, componentProps: { placeholder: '模块编码' } },
    { fieldName: 'group', label: '分组', component: 'Input', componentProps: { placeholder: '分组' } },
    { fieldName: 'keyword', label: '检索', component: 'Input', componentProps: { placeholder: '名称、编码、路径或主体' } },
  ],
} satisfies FormConfig;

export const batchModal = { title: '批量修改 API', confirmText: '确认修改' } satisfies ModalConfig;

export const modes: Record<string, string> = {
  public: '公开', authenticated: '身份认证', application: '应用级', feature: '功能级',
  service: '服务专用', delegated: '委派调用',
};

export function batchForm(catalog: ApiCatalog | undefined, selected: ApiEntry[]): FormConfig {
  const subjects = catalog && selected[0] ? catalog.declaredSubjects[selected[0].code]?.filter(
    value => selected.every(api => catalog.declaredSubjects[api.code]?.includes(value)),
  ) : [];
  const editable = selected.every(api => api.mode === 'feature');
  return {
    layout: 'vertical',
    schema: [
      {
        fieldName: 'status', label: '启停', component: 'RadioGroup', defaultValue: 'keep',
        componentProps: { options: [
          { value: 'keep', label: '保持原状' }, { value: 'disable', label: '停用入口' },
          { value: 'enable', label: '解除停用' },
        ] },
      },
      {
        fieldName: 'subjects', label: '允许主体（留空保留现状）', component: 'CheckboxGroup', defaultValue: [],
        componentProps: { options: (subjects ?? []).map(value => ({ label: value, value })) },
      },
      {
        fieldName: 'association', label: '普通关联', component: 'RadioGroup', defaultValue: 'keep',
        componentProps: { disabled: !editable, options: [
          { value: 'keep', label: '保留' }, { value: 'default', label: '模块默认' },
          { value: 'or', label: '任一' }, { value: 'and', label: '全部' },
        ] },
      },
      {
        fieldName: 'features', label: '替换为以下功能', component: 'CheckboxGroup', defaultValue: [],
        dependencies: { triggerFields: ['association'], show: values => ['or', 'and'].includes(values.association) },
        componentProps: { options: Object.entries(catalog?.features ?? {}).map(([value, name]) => ({
          value, label: `${name}（${value}）`,
        })) },
      },
    ],
  };
}
