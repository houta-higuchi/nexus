<script lang="ts" setup>
import { BasicLayout, UserDropdown } from '@vben/layouts';
import { preferences } from '@vben/preferences';
import { useUserStore } from '@vben/stores';
import { useAuthStore } from '#/store';

const userStore = useUserStore();
const auth = useAuthStore();
</script>

<template>
  <BasicLayout @clear-preferences-and-logout="auth.logout()">
    <template #user-dropdown>
      <UserDropdown
        :avatar="userStore.userInfo?.avatar ?? preferences.app.defaultAvatar"
        :menus="[]"
        :text="userStore.userInfo?.realName"
        :description="userStore.userInfo?.username"
        @logout="auth.logout()"
        @clear-preferences-and-logout="auth.logout()"
      />
    </template>
  </BasicLayout>
</template>
