import type { VxeTableGridColumns } from '#/adapter/vxe-table';
import type { Product } from '../api';

export const fields = [
  { field: 'name', title: '商品名称' },
  { field: 'costAmount', title: '成本金额' },
  { field: 'customerPhone', title: '联系手机' },
] as const;

export function display(value: null | number | string | undefined) {
  return value === null ? '空值' : value ?? '';
}

export function columns(items: Product[]): VxeTableGridColumns<Product> {
  return [
    ...fields.filter(({ field }) => items.some(item => Object.hasOwn(item, field)))
      .map(({ field, title }) => ({
        field, title, minWidth: 150,
        formatter: ({ row }: { row: Product }) => String(display(row[field])),
      })),
    { title: '操作', width: 200, slots: { default: 'actions' } },
  ];
}
