import type { TableColumnsType } from 'ant-design-vue';

import type { User } from '#/api/user';

export const columns = [
  { dataIndex: 'userName', title: '用户名' },
  { dataIndex: 'name', title: '姓名' },
  { key: 'status', title: '状态' },
  { key: 'roles', title: '角色' },
  { dataIndex: 'creationTime', title: '创建时间' },
  { dataIndex: 'lastModificationTime', title: '修改时间' },
  { dataIndex: 'lastLoginTime', title: '最后登录时间' },
  { key: 'actions', title: '操作', width: 560 },
] satisfies TableColumnsType<User>;
