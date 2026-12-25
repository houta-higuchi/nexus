import type { Organization } from '#/api/organization';
import type { FormConfig, ModalConfig } from '#/hooks';

export const membershipModal = {
  title: '组织任职',
  confirmText: '保存',
} satisfies ModalConfig;

export function membershipForm(nodes: Organization[]): FormConfig {
  const options = nodes.filter(node => node.enabled)
    .map(node => ({ label: `${node.name} · ${node.kind}`, value: node.id }));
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
    ],
  };
}
