import type { UserInfo } from '@vben/types';

import { resetAllStores, useAccessStore, useUserStore } from '@vben/stores';

import { defineStore } from 'pinia';

import { getUserInfoApi } from '#/api';
import {
  clearAuthorizationState,
  getCurrentInternalPath,
  redirectToSsoLogin,
} from '#/utils/oauth';

export const useAuthStore = defineStore('auth', () => {
  const accessStore = useAccessStore();
  const userStore = useUserStore();

  async function logout(_redirect: boolean = true) {
    const accessToken = accessStore.accessToken;
    try {
      const headers: Record<string, string> = {
        'Content-Type': 'application/json',
      };
      if (accessToken) {
        headers.Authorization = `Bearer ${accessToken}`;
      }
      await fetch('/api/auth/logout', {
        credentials: 'include',
        headers,
        method: 'POST',
      });
    } catch (error) {
      // 登出请求失败不阻塞本地状态清理与跳转
      console.warn('[oauth] logout request failed', error);
    }

    const returnTo = getCurrentInternalPath();
    resetAllStores();
    accessStore.setLoginExpired(false);
    userStore.setUserInfo(null);
    clearAuthorizationState();

    await redirectToSsoLogin({ returnTo });
  }

  async function fetchUserInfo() {
    const userInfo: UserInfo = await getUserInfoApi();
    userStore.setUserInfo(userInfo);
    return userInfo;
  }

  function $reset() {
    // 无额外的本地状态
  }

  return {
    $reset,
    fetchUserInfo,
    logout,
  };
});
