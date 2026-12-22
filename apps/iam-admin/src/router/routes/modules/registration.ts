import type { RouteRecordRaw } from 'vue-router';

export default [
  {
    component: () => import('#/views/registration/index.vue'),
    meta: { authority: ['IAM.Applications'], icon: 'lucide:blocks', title: '业务应用' },
    name: 'BusinessApplications',
    path: '/applications',
    props: { clients: false },
  },
  {
    component: () => import('#/views/registration/index.vue'),
    meta: { authority: ['IAM.Clients'], icon: 'lucide:key-round', title: 'OAuth 客户端' },
    name: 'OAuthClients',
    path: '/clients',
    props: { clients: true },
  },
] satisfies RouteRecordRaw[];
