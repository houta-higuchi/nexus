import type { RouteRecordRaw } from 'vue-router';

import { $t } from '#/locales';

const routes: RouteRecordRaw[] = [
  {
    meta: {
      icon: 'lucide:shield-check',
      order: 10,
      title: $t('page.iam.title'),
    },
    name: 'Iam',
    path: '/iam',
    children: [
      {
        name: 'IamUsers',
        path: '/iam/users',
        component: () => import('#/views/iam/users/index.vue'),
        meta: {
          icon: 'lucide:users',
          title: $t('page.iam.users'),
        },
      },
      {
        name: 'IamApps',
        path: '/iam/apps',
        component: () => import('#/views/iam/apps/index.vue'),
        meta: {
          icon: 'lucide:app-window',
          title: $t('page.iam.apps'),
        },
      },
    ],
  },
];

export default routes;
