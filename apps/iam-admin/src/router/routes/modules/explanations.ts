import type { RouteRecordRaw } from 'vue-router';

export default [
  {
    component: () => import('#/views/explanations/index.vue'),
    meta: { authority: ['IAM.Audit'], icon: 'lucide:scan-search', title: '有效权限解释' },
    name: 'Explanations',
    path: '/explanations',
  },
] satisfies RouteRecordRaw[];
