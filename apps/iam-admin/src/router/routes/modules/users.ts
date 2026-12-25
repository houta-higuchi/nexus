import type { RouteRecordRaw } from 'vue-router';

export default [
  {
    component: () => import('#/views/users/index.vue'),
    meta: {
      authority: ['IAM.User.List'],
      icon: 'lucide:users',
      title: '用户管理',
    },
    name: 'Users',
    path: '/users',
  },
] satisfies RouteRecordRaw[];
