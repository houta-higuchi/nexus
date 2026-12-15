import { createApp, watchEffect } from 'vue';

import { registerAccessDirective } from '@vben/access';
import { registerLoadingDirective } from '@vben/common-ui/es/loading';
import { preferences } from '@vben/preferences';
import {
  initStores,
  resetAllStores,
  useAccessStore,
  useUserStore,
} from '@vben/stores';
import '@vben/styles';
import '@vben/styles/antd';

import { useTitle } from '@vueuse/core';

import { getAccessCodesApi, getUserInfoApi } from '#/api';
import { $t, setupI18n } from '#/locales';
import {
  consumeSsoToken,
  createSsoLoginUrl,
  setSsoBootstrapping,
} from '#/utils/sso';

import { initComponentAdapter } from './adapter/component';
import { initSetupVbenForm } from './adapter/form';
import App from './app.vue';
import { router } from './router';

async function bootstrap(namespace: string) {
  // 初始化组件适配器
  await initComponentAdapter();

  // 初始化表单组件
  await initSetupVbenForm();

  // // 设置弹窗的默认配置
  // setDefaultModalProps({
  //   fullscreenButton: false,
  // });
  // // 设置抽屉的默认配置
  // setDefaultDrawerProps({
  //   zIndex: 1020,
  // });

  const app = createApp(App);

  // 注册v-loading指令
  registerLoadingDirective(app, {
    loading: 'loading', // 在这里可以自定义指令名称，也可以明确提供false表示不注册这个指令
    spinning: 'spinning',
  });

  // 国际化 i18n 配置
  await setupI18n(app);

  // 配置 pinia-store
  await initStores(app, { namespace });

  // SSO 回跳：在安装路由前消费 URL 中的 token，并完成登录态初始化
  const ssoToken = consumeSsoToken();
  if (ssoToken) {
    const accessStore = useAccessStore();
    const userStore = useUserStore();
    resetAllStores();
    accessStore.setAccessToken(ssoToken);
    setSsoBootstrapping(true);
    try {
      const [userInfo, accessCodes] = await Promise.all([
        getUserInfoApi(),
        getAccessCodesApi(),
      ]);
      userStore.setUserInfo(userInfo);
      accessStore.setAccessCodes(accessCodes);
      // 成功后才解除抑制；失败时保持到跳转完成，避免并发的 401 再次触发认证流程
      setSsoBootstrapping(false);
    } catch (error) {
      // 不输出 token 本身
      console.error('[sso] 登录态初始化失败，返回 SSO 重新登录', error);
      resetAllStores();
      window.location.replace(
        createSsoLoginUrl(window.location.href, { error: true }),
      );
      return;
    }
  }

  // 安装权限指令
  registerAccessDirective(app);

  // 初始化 tippy
  const { initTippy } = await import('@vben/common-ui/es/tippy');
  initTippy(app);

  // 配置路由及路由守卫
  app.use(router);

  // 配置Motion插件
  const { MotionPlugin } = await import('@vben/plugins/motion');
  app.use(MotionPlugin);

  // 动态更新标题
  watchEffect(() => {
    if (preferences.app.dynamicTitle) {
      const routeTitle = router.currentRoute.value.meta?.title;
      const pageTitle =
        (routeTitle ? `${$t(routeTitle)} - ` : '') + preferences.app.name;
      useTitle(pageTitle);
    }
  });

  app.mount('#app');
}

export { bootstrap };
