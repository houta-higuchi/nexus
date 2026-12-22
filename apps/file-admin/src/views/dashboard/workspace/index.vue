<script lang="ts" setup>
import { ref } from 'vue';
import { useAccessStore, useUserStore } from '@vben/stores';
import { Button, Card, Space } from 'ant-design-vue';
import { useAuthStore } from '#/store';
import { createSsoLoginUrl } from '#/utils/sso';

const access = useAccessStore();
const user = useUserStore();
const auth = useAuthStore();
const status = ref('');

async function showDetails() {
  status.value = '';
  try {
    const response = await fetch('/bff/user/workbench', { cache: 'no-store' });
    if (response.status === 401) return location.replace(createSsoLoginUrl());
    if (response.status === 403) {
      access.setAccessCodes([]);
      status.value = '403 无权查看工作台详情';
      return;
    }
    if (!response.ok) throw new Error();
    const details = await response.json();
    status.value = '当前账号：' + details.username;
  } catch {
    status.value = '工作台暂不可用，请重试';
  }
}
</script>

<template>
  <Card class="m-5">
    <h1 class="mb-2 text-xl font-semibold">文件工作台</h1>
    <p class="mb-5">欢迎，{{ user.userInfo?.realName }}</p>
    <Space wrap>
      <Button v-if="access.accessCodes.includes('File.Workbench')" type="primary" @click="showDetails">
        查看工作台详情
      </Button>
      <Button href="/bff/portal">切换应用</Button>
      <Button @click="auth.logout()">退出所有应用</Button>
    </Space>
    <p class="mt-4" role="status">{{ status }}</p>
  </Card>
</template>
