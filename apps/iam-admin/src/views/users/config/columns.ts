import type { VxeTableGridColumns } from '#/adapter/vxe-table';
import type { User } from '#/api/user';

type UserColumn = NonNullable<VxeTableGridColumns<User>>[number] & { field?: keyof User };

function localTime({ cellValue }: { cellValue: null | string }) {
  return cellValue ? new Date(cellValue).toLocaleString() : '—';
}

export const profileFields = [
  { field: 'userName', title: '用户名' },
  { field: 'name', title: '姓名' },
  { field: 'email', title: '邮箱' },
  { field: 'phoneNumber', title: '手机号' },
] as const;

export function columns(items: User[]): UserColumn[] {
  const contacts = profileFields.slice(2)
    .filter(({ field }) => items.some(row => row.allowedActions && Object.hasOwn(row, field)))
    .map(({ field, title }) => ({
      field, title, minWidth: 150,
      formatter: ({ row }: { row: User }) => row[field] === null ? '空值' : row[field] ?? '',
    }));
  return [
    { field: 'userName', title: '用户名', minWidth: 130 },
    { field: 'name', title: '姓名', minWidth: 110 },
    ...contacts,
    { title: '状态', width: 150, slots: { default: 'status' } },
    { field: 'roles', title: '角色', minWidth: 140, slots: { default: 'roles' } },
    { field: 'creationTime', title: '创建时间', width: 170, formatter: localTime },
    { field: 'lastModificationTime', title: '修改时间', width: 170, formatter: localTime },
    { field: 'lastLoginTime', title: '最后登录时间', width: 170, formatter: localTime },
    { title: '操作', width: 750, slots: { default: 'actions' } },
  ];
}
