import type { FormConfig, FormSchema } from '#/hooks';
import type { ProductCardPage } from '../api';

export function queryForm(queries: ProductCardPage['costQueries']): FormConfig {
  const schema: FormSchema[] = [];
  if (queries.includes('filter')) {
    schema.push({
      component: 'InputNumber', fieldName: 'minCost', label: '成本下限',
      componentProps: { placeholder: '最低成本' },
    });
  }
  const options = [];
  if (queries.includes('sort')) options.push({ label: '成本升序', value: 'sort' });
  if (queries.includes('aggregate')) {
    options.push({ label: '成本合计', value: 'aggregate' }, { label: '成本分组数', value: 'group' });
  }
  if (options.length) {
    schema.push({
      component: 'CheckboxGroup', fieldName: 'actions', label: '查询方式',
      componentProps: { options }, defaultValue: [],
    });
  }
  return {
    layout: 'inline', schema, showCollapseButton: false, showDefaultActions: true,
    submitButtonOptions: { content: '查询' }, resetButtonOptions: { content: '重置' },
  };
}
