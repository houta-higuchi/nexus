import type { RouteRecordRaw } from 'vue-router';

export default [
  {
    component: () => import('#/views/my-permissions/index.vue'),
    meta: { icon: 'lucide:shield-check', title: '我的权限' },
    name: 'MyPermissions',
    path: '/my-permissions',
  },
] satisfies RouteRecordRaw[];
