import type { RoleChoice, ScopedRole } from '#/api/scoped-role';
import type { FormConfig, ModalConfig } from '#/hooks';

export const scopedRoleModal = {
  title: '组织角色',
  confirmText: '确认',
} satisfies ModalConfig;

export function localTime(value: string) {
  return new Date(value).toLocaleString();
}

export function grantState(grant: ScopedRole) {
  if (grant.revokedAt) return '已撤销';
  if (grant.endsAt && Date.parse(grant.endsAt) <= Date.now()) return '已到期';
  if (grant.startsAt && Date.parse(grant.startsAt) > Date.now()) return '待生效';
  return '生效中';
}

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
        fieldName: 'temporary',
        component: 'Switch',
        label: '临时代理',
        defaultValue: false,
      },
      {
        fieldName: 'startsAt',
        component: 'Input',
        label: '开始时间（本地）',
        componentProps: { type: 'datetime-local' },
        dependencies: { triggerFields: ['temporary'], if: values => values.temporary === true },
        rules: 'required',
      },
      {
        fieldName: 'endsAt',
        component: 'Input',
        label: '结束时间（本地，到点失效）',
        componentProps: { type: 'datetime-local' },
        dependencies: { triggerFields: ['temporary'], if: values => values.temporary === true },
        rules: 'required',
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
