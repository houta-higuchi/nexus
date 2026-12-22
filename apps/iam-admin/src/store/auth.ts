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
    async logout(redirect = true) {
      await logoutApi();
      resetAllStores();
      window.location.replace(redirect ? location.href : '/');
    },
  },
});
