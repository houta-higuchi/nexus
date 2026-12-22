import { resetAllStores, useUserStore } from '@vben/stores';

import { defineStore } from 'pinia';

import { getUserInfoApi, logoutApi } from '#/api';

export const useAuthStore = defineStore('auth', {
  actions: {
    async fetchUserInfo() {
      const user = await getUserInfoApi();
      useUserStore().setUserInfo(user);
      return user;
    },
    async logout() {
      await logoutApi();
      resetAllStores();
      window.location.replace('/bff/portal');
    },
  },
});
