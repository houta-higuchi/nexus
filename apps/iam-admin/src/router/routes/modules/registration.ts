import type { RouteRecordRaw } from 'vue-router';

export default [
  {
    component: () => import('#/views/registration/index.vue'),
    meta: { authority: ['IAM.Application.List'], icon: 'lucide:blocks', title: '业务应用' },
    name: 'BusinessApplications',
    path: '/applications',
    props: { clients: false },
  },
  {
    component: () => import('#/views/registration/index.vue'),
    meta: { authority: ['IAM.Client.List'], icon: 'lucide:key-round', title: 'OAuth 客户端' },
    name: 'OAuthClients',
    path: '/clients',
    props: { clients: true },
  },
  {
    component: () => import('#/views/machines/index.vue'),
    meta: { authority: ['IAM.Clients'], icon: 'lucide:workflow', title: '机器身份' },
    name: 'Machines',
    path: '/machines',
  },
] satisfies RouteRecordRaw[];
