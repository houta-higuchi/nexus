import type { Router } from 'vue-router';

import { preferences } from '@vben/preferences';
import { useAccessStore } from '@vben/stores';
import { startProgress, stopProgress } from '@vben/utils';

import { accessRoutes, coreRouteNames } from '#/router/routes';
import { menuPermissions } from '#/utils/iam-operations';
import { useAuthStore } from '#/store';
import { generateAccess } from './access';

/**
 * 通用守卫配置
 * @param router
 */
function setupCommonGuard(router: Router) {
  // 记录已经加载的页面
  const loadedPaths = new Set<string>();

  router.beforeEach((to) => {
    to.meta.loaded = loadedPaths.has(to.path);

    // 页面加载进度条
    if (!to.meta.loaded && preferences.transition.progress) {
      startProgress();
    }
    return true;
  });

  router.afterEach((to) => {
    // 记录页面是否加载,如果已经加载，后续的页面切换动画等效果不在重复执行

    loadedPaths.add(to.path);

    // 关闭页面加载进度条
    if (preferences.transition.progress) {
      stopProgress();
    }
  });
}

function setupAccessGuard(router: Router) {
  router.beforeEach(async (to) => {
    const accessStore = useAccessStore();
    const authStore = useAuthStore();
    if (to.path.startsWith('/auth/')) return preferences.app.defaultHomePath;
    if (coreRouteNames.includes(to.name as string)) return true;

    // 是否已经生成过动态路由
    if (accessStore.isAccessChecked) {
      return true;
    }

    const user = await authStore.fetchUserInfo();
    const permissions = user.permissions ?? [];
    accessStore.setAccessCodes(permissions);

    // 生成菜单和路由
    const menus = menuPermissions(permissions);
    const { accessibleMenus, accessibleRoutes } = await generateAccess({
      roles: menus,
      router,
      // 则会在菜单中显示，但是访问会被重定向到403
      routes: accessRoutes.filter(route => route.name !== 'Explanations' ||
        ['IAM.User.List', 'IAM.Role.List', 'IAM.Audit.List'].every(code => menus.includes(code))),
    });

    // 保存菜单信息和路由信息
    accessStore.setAccessMenus(accessibleMenus);
    accessStore.setAccessRoutes(accessibleRoutes);
    accessStore.setIsAccessChecked(true);
    return {
      ...router.resolve(to.fullPath),
      replace: true,
    };
  });
}

/**
 * 项目守卫配置
 * @param router
 */
function createRouterGuard(router: Router) {
  /** 通用 */
  setupCommonGuard(router);
  /** 权限访问 */
  setupAccessGuard(router);
}

export { createRouterGuard };
