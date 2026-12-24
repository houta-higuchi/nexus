import type { RouteRecordRaw } from 'vue-router';

const pending = () => import('#/views/_core/fallback/coming-soon.vue');
const explorer = () => import('#/views/explorer/index.vue');

const routes: RouteRecordRaw[] = [
  {
    name: 'Files', path: '/files',
    meta: { icon: 'lucide:folder-open', title: '文件管理', order: 1 },
    children: [
      { name: 'Explorer', path: '/explorer', component: explorer,
        meta: { title: '文件资源管理器', icon: 'lucide:folders' } },
      { name: 'Transfers', path: '/transfers', component: () => import('#/views/transfers/index.vue'),
        meta: { title: '传输列表', icon: 'lucide:arrow-up-down' } },
      { name: 'RecycleBin', path: '/recycle-bin', component: () => import('#/views/recycle-bin/index.vue'),
        meta: { title: '回收站', icon: 'lucide:trash-2' } },
      { name: 'Workspace', path: '/workspace', component: () => import('#/views/dashboard/workspace/index.vue'),
        meta: { title: '文件工作台', icon: 'lucide:layout-dashboard', hideInMenu: true } },
    ],
  },
  {
    name: 'Archives', path: '/archives',
    meta: { icon: 'lucide:archive', title: '归档管理', order: 2 },
    children: [
      { name: 'Tags', path: '/tags', component: pending, meta: { title: '标签管理' } },
      { name: 'Rules', path: '/rules', component: pending, meta: { title: '目录配置' } },
      { name: 'Exceptions', path: '/exceptions', component: pending, meta: { title: '归档异常' } },
    ],
  },
  {
    name: 'Storage', path: '/storage',
    meta: { icon: 'lucide:database', title: '存储管理', order: 3 },
    children: [
      { name: 'Storages', path: '/storages', component: pending, meta: { title: '存储配置' } },
      { name: 'Statistics', path: '/statistics', component: pending, meta: { title: '存储统计' } },
    ],
  },
  {
    name: 'System', path: '/system',
    meta: { icon: 'lucide:settings', title: '系统管理', order: 4 },
    children: [
      { name: 'Tasks', path: '/tasks', component: pending, meta: { title: '后台任务' } },
      { name: 'Operations', path: '/operations', component: pending, meta: { title: '文件操作日志' } },
    ],
  },
];

export default routes;
