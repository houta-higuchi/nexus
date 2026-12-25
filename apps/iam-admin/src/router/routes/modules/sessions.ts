import type { RouteRecordRaw } from 'vue-router';

export default [
  {
    component: () => import('#/views/sessions/index.vue'),
    meta: {
      authority: ['IAM.Session.List'],
      icon: 'lucide:monitor',
      title: '在线会话',
    },
    name: 'Sessions',
    path: '/sessions',
  },
] satisfies RouteRecordRaw[];
