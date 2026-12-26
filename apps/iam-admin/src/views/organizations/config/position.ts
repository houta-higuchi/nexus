import type { TableColumnsType } from 'ant-design-vue';

import type { Organization } from '#/api/organization';
import type { Position } from '#/api/position';
import type { RoleChoice } from '#/api/scoped-role';
import type { FormConfig, ModalConfig } from '#/hooks';

export const positionColumns: TableColumnsType<Position> = [
  { dataIndex: 'name', title: '岗位名称' },
  { key: 'organization', title: '所属组织' },
  { key: 'roles', title: '关联角色' },
  { key: 'status', title: '状态', width: 100 },
  { key: 'actions', title: '操作', width: 220 },
];

export const positionModal = { title: '新增岗位', confirmText: '保存' } satisfies ModalConfig;

export function positionForm(nodes: Organization[], roles: RoleChoice[], editing: boolean): FormConfig {
  function select(items: RoleChoice[]) {
    return {
      options: items.map(({ id, name }) => ({ label: name, value: id })),
      optionFilterProp: 'label', showSearch: true, style: { width: '100%' },
    };
  }
  return {
    layout: 'vertical',
    schema: [
      {
        component: 'Input', fieldName: 'name', label: '岗位名称', rules: 'required',
        componentProps: { disabled: editing, maxlength: 100, placeholder: '岗位名称' },
      },
      {
        component: 'Select', fieldName: 'organizationId', label: '所属组织', rules: 'selectRequired',
        componentProps: { ...select(nodes.filter(node => node.enabled)), disabled: editing },
      },
      {
        component: 'Select', fieldName: 'roleIds', label: '关联角色', defaultValue: [],
        componentProps: {
          ...select(roles.filter(role => role.name !== '系统管理员')),
          mode: 'multiple', placeholder: '可多选，留空表示不关联角色',
        },
      },
    ],
  };
}
