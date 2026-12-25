import type { RouteRecordRaw } from 'vue-router';

export default [
  {
    component: () => import('#/views/Audit.vue'),
    meta: {
      authority: ['IAM.Audit.List'],
      icon: 'lucide:history',
      title: '安全审计',
    },
    name: 'Audit',
    path: '/audit',
  },
] satisfies RouteRecordRaw[];
