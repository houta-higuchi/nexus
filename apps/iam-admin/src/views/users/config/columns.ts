import type { VxeTableGridColumns } from '#/adapter/vxe-table';
import type { User } from '#/api/user';

type UserColumn = NonNullable<VxeTableGridColumns<User>>[number] & { field?: keyof User };

function localTime({ cellValue }: { cellValue: null | string }) {
  return cellValue ? new Date(cellValue).toLocaleString() : '—';
}

export const columns = [
  { field: 'userName', title: '用户名', minWidth: 130 },
  { field: 'name', title: '姓名', minWidth: 110 },
  { title: '状态', width: 150, slots: { default: 'status' } },
  { field: 'roles', title: '角色', minWidth: 140, slots: { default: 'roles' } },
  { field: 'creationTime', title: '创建时间', width: 170, formatter: localTime },
  { field: 'lastModificationTime', title: '修改时间', width: 170, formatter: localTime },
  { field: 'lastLoginTime', title: '最后登录时间', width: 170, formatter: localTime },
  { title: '操作', width: 750, slots: { default: 'actions' } },
] satisfies UserColumn[];
