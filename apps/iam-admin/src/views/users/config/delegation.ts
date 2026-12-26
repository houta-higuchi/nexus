import type { DelegationFields, DelegationOptions } from '#/api/delegation';
import type { FormConfig, FormSchema, ModalConfig } from '#/hooks';

export const delegationModal = { title: '管理委派', confirmText: '保存' } satisfies ModalConfig;

export function localInput(value: null | string) {
  if (!value) return '';
  const date = new Date(value);
  return new Date(date.getTime() - date.getTimezoneOffset() * 60_000).toISOString().slice(0, -1);
}

export function delegationForm(data?: DelegationOptions): FormConfig {
  function select(fieldName: keyof DelegationFields, label: string,
    options: { value: string; label: string }[]): FormSchema {
    return {
      fieldName, label, component: 'Select', defaultValue: [],
      componentProps: {
        mode: 'multiple', showSearch: true, optionFilterProp: 'label', style: { width: '100%' },
        placeholder: '未选择时无权限', options, allowClear: true,
      },
    };
  }
  const named = ({ id, name }: { id: string; name: string }) => ({ label: name, value: id });
  return {
    layout: 'vertical',
    schema: [
      select('userIds', '可管理人员', data?.users.map(u => ({ label: u.userName ?? u.name ?? u.id, value: u.id })) ?? []),
      select('organizationIds', '可管理组织', data?.organizations.map(named) ?? []),
      select('roleIds', '可维护角色', data?.roles.map(named) ?? []),
      select('assignableRoleIds', '可代授角色', data?.assignable.map(named) ?? []),
      select('applications', '可管理应用', data?.applications.map(a => ({ label: a.name, value: a.code })) ?? []),
      select('policyIds', '可管理策略', data?.policies.map(p => ({
        label: `${p.application} · ${p.name}`, value: p.id,
      })) ?? []),
      { fieldName: 'startsAt', label: '开始时间（本地）', component: 'Input', componentProps: { type: 'datetime-local' } },
      { fieldName: 'endsAt', label: '结束时间（本地，到点失效）', component: 'Input', componentProps: { type: 'datetime-local' } },
    ],
  };
}
