import type { RoleChoice } from '#/api/scoped-role';
import type { FormConfig, ModalConfig } from '#/hooks';

export const scopedRoleModal = {
  title: '组织角色',
  confirmText: '确认',
} satisfies ModalConfig;

export function scopedRoleForm(organizations: RoleChoice[], roles: RoleChoice[]): FormConfig {
  function choices(items: RoleChoice[]) {
    return {
      options: items.map(({ id, name }) => ({ label: name, value: id })),
      showSearch: true,
      style: { width: '100%' },
      optionFilterProp: 'label',
    };
  }
  return {
    layout: 'vertical',
    schema: [
      {
        fieldName: 'organizationId',
        component: 'Select',
        label: '授权组织',
        componentProps: choices(organizations),
        rules: 'selectRequired',
      },
      {
        fieldName: 'roleId',
        component: 'Select',
        label: '角色',
        componentProps: choices(roles.filter(role => role.name !== '系统管理员')),
        rules: 'selectRequired',
      },
      {
        fieldName: 'reason',
        component: 'Input',
        label: '分配原因',
        componentProps: { maxlength: 200, placeholder: '分配原因' },
        rules: 'required',
      },
    ],
  };
}
