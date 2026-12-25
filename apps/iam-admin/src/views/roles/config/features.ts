import type { FeatureRule } from '#/api/role-features';
import type { FormConfig, ModalConfig } from '#/hooks';

export const featureModal = {
  title: '业务功能',
  confirmText: '保存',
} satisfies ModalConfig;

export function featureForm(available: Record<string, string>): FormConfig {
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
    }],
  };
}

export function describeRule(rule: FeatureRule): string {
  if (typeof rule === 'string') return rule;
  const joiner = rule.operator === 'and' ? ' 且 ' : ' 或 ';
  return `（${rule.children.map(describeRule).join(joiner)}）`;
}
