import type { TableColumnsType } from 'ant-design-vue';

import type { Organization } from '#/api/organization';
import type { FormConfig, ModalConfig } from '#/hooks';

export interface TreeRow extends Organization {
  children?: TreeRow[];
}

export const columns: TableColumnsType<TreeRow> = [
  { dataIndex: 'name', title: '组织名称' },
  { dataIndex: 'kind', title: '组织类型' },
  { key: 'status', title: '状态', width: 100 },
  { key: 'actions', title: '操作', width: 230 },
];

export const organizationModal = {
  title: '新增组织',
  confirmText: '保存',
} satisfies ModalConfig;

export function organizationForm(nodes: Organization[], moving?: Organization): FormConfig {
  const options = nodes.filter(node => node.enabled && node.id !== moving?.id)
    .map(node => ({ label: `${node.name} · ${node.kind}`, value: node.id }));
  return {
    layout: 'vertical',
    schema: [
      {
        component: 'Input',
        fieldName: 'name',
        label: '组织名称',
        componentProps: { disabled: !!moving, maxlength: 100, placeholder: '组织名称' },
        rules: 'required',
      },
      {
        component: 'Input',
        fieldName: 'kind',
        label: '组织类型',
        componentProps: { disabled: !!moving, maxlength: 32, placeholder: '例如工厂、部门或班组' },
        rules: 'required',
      },
      {
        component: 'Select',
        fieldName: 'parentId',
        label: '上级组织',
        componentProps: {
          style: { width: '100%' }, dropdownMatchSelectWidth: 320,
          allowClear: true, showSearch: true, optionFilterProp: 'label',
          options, placeholder: '无上级，作为顶级组织',
        },
      },
    ],
  };
}
