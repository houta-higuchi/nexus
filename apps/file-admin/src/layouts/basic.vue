<script lang="ts" setup>
import { BasicLayout, UserDropdown } from '@vben/layouts';
import { preferences } from '@vben/preferences';
import { useUserStore } from '@vben/stores';
import AppSwitcher from './AppSwitcher.vue';
import { useAuthStore } from '#/store';

const userStore = useUserStore();
const auth = useAuthStore();
</script>

<template>
  <BasicLayout @clear-preferences-and-logout="auth.logout()">
    <template #user-dropdown>
      <AppSwitcher />
      <a href="/bff/profile" aria-label="个人中心" title="个人中心">
        <img class="size-8 rounded-full" :src="userStore.userInfo?.avatar || preferences.app.defaultAvatar" alt="" />
      </a>
      <UserDropdown
        avatar="/options.svg"
        :menus="[]"
        :text="userStore.userInfo?.realName"
        :description="userStore.userInfo?.username"
        @logout="auth.logout()"
        @clear-preferences-and-logout="auth.logout()"
      />
    </template>
  </BasicLayout>
</template>
