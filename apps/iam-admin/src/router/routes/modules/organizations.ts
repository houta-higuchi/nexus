import type { RouteRecordRaw } from 'vue-router';

export default [
  {
    component: () => import('#/views/organizations/index.vue'),
    meta: {
      authority: ['IAM.Organizations'],
      icon: 'lucide:network',
      title: '组织管理',
    },
    name: 'Organizations',
    path: '/organizations',
  },
] satisfies RouteRecordRaw[];
