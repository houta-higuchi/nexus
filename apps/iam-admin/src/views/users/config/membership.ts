import type { Organization } from '#/api/organization';
import type { Position } from '#/api/position';
import type { FormConfig, ModalConfig, FormSchema } from '#/hooks';

export const membershipModal = {
  title: '组织任职',
  confirmText: '保存',
} satisfies ModalConfig;

export function membershipForm(nodes: Organization[], positions?: Position[]): FormConfig {
  const options = nodes.filter(node => node.enabled)
    .map(node => ({ label: `${node.name} · ${node.kind}`, value: node.id }));
  const posts: FormSchema[] = positions ? [{
    component: 'Select',
    fieldName: 'positionIds',
    label: '任职岗位',
    defaultValue: [],
    componentProps: {
      mode: 'multiple', optionFilterProp: 'label', placeholder: '请选择主组织或兼职组织内的岗位',
      style: { width: '100%' },
      options: positions.map(position => ({
        label: `${nodes.find(node => node.id === position.organizationId)?.name} · ${position.name}`,
        value: position.id,
      })),
    },
  }] : [];
  return {
    layout: 'vertical',
    schema: [
      {
        component: 'Select',
        fieldName: 'primaryId',
        label: '主组织',
        componentProps: {
          style: { width: '100%' }, dropdownMatchSelectWidth: 320,
          allowClear: true, options, placeholder: '无任职', showSearch: true, optionFilterProp: 'label',
        },
      },
      {
        component: 'Select',
        fieldName: 'secondaryIds',
        label: '兼职组织',
        defaultValue: [],
        componentProps: {
          style: { width: '100%' }, dropdownMatchSelectWidth: 320,
          mode: 'multiple', options, placeholder: '可多选', optionFilterProp: 'label',
        },
      },
      ...posts,
    ],
  };
}
