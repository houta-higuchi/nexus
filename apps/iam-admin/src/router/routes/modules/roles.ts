import type { RouteRecordRaw } from 'vue-router';

export default [
  {
    component: () => import('#/views/roles/index.vue'),
    meta: {
      authority: ['IAM.Role.List'],
      icon: 'lucide:shield-check',
      title: '角色管理',
    },
    name: 'Roles',
    path: '/roles',
  },
] satisfies RouteRecordRaw[];
