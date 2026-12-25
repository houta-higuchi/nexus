import type { RouteRecordRaw } from 'vue-router';

export default [
  {
    component: () => import('#/views/mandatory-policies/index.vue'),
    meta: { authority: ['IAM.MandatoryPolicies'], icon: 'lucide:shield-check', title: '强制策略' },
    name: 'MandatoryPolicies',
    path: '/mandatory-policies',
  },
] satisfies RouteRecordRaw[];
