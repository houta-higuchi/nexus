import type { FeatureRule } from '#/api/role-features';
import type { FormConfig, FormSchema, ModalConfig } from '#/hooks';

export const featureModal = {
  title: '业务功能',
  confirmText: '保存',
} satisfies ModalConfig;

export function featureForm(available: Record<string, string>, keys: string[]): FormConfig {
  const ranges = keys.map((key, index): FormSchema => ({
    component: 'Select',
    componentProps: {
      allowClear: true,
      options: [
        { label: '本人', value: 'self' },
        { label: '授权组织', value: 'organization' },
        { label: '授权组织及子树', value: 'subtree' },
        { label: '全部（受分配边界限制）', value: 'all' },
      ],
      placeholder: '未授权数据范围',
    },
    fieldName: `scope${index}`,
    label: key.split('/').map(decodeURIComponent).join(' · '),
  }));
  return {
    layout: 'vertical',
    schema: [{
      component: 'CheckboxGroup',
      componentProps: {
        options: Object.entries(available).map(([value, name]) => ({
          label: `${name}（${value}）`, value,
        })),
      },
      defaultValue: [],
      fieldName: 'features',
      label: '授予功能',
    }, {
      component: 'CheckboxGroup',
      fieldName: 'machineSubjects',
      label: '同时适用的机器种类',
      defaultValue: [],
      componentProps: { options: [
        { label: '内部服务', value: 'service' },
        { label: '外部应用', value: 'external' },
        { label: '工厂网关', value: 'factoryGateway' },
        { label: '独立设备', value: 'device' },
      ] },
    }, ...ranges],
  };
}

export function describeRule(rule: FeatureRule): string {
  if (typeof rule === 'string') return rule;
  const joiner = rule.operator === 'and' ? ' 且 ' : ' 或 ';
  return `（${rule.children.map(describeRule).join(joiner)}）`;
}
