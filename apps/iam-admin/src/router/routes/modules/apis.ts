import type { RouteRecordRaw } from 'vue-router';

export default [
  {
    component: () => import('#/views/apis/index.vue'),
    meta: { authority: ['IAM.Applications'], icon: 'lucide:network', title: 'API 管理' },
    name: 'ApiCatalog',
    path: '/apis',
  },
] satisfies RouteRecordRaw[];
