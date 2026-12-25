import type { RouteRecordRaw } from 'vue-router';

export default [
  {
    component: () => import('#/views/manifests/index.vue'),
    meta: { authority: ['IAM.Applications'], icon: 'lucide:git-compare', title: '权限清单' },
    name: 'ManifestComparison',
    path: '/manifests',
  },
] satisfies RouteRecordRaw[];
